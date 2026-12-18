/***************************************************************************
 *
 * $Author: Turley
 *
 * "THE BEER-WARE LICENSE"
 * As long as you retain this notice you can do whatever you want with
 * this stuff. If we meet some day, and you think this stuff is worth it,
 * you can buy me a beer in return.
 *
 ***************************************************************************/

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using Ultima;
using Ultima.Gdi;
using Ultima.TileData;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Controls.Forms;
using UoFiddler.Controls.Helpers;

namespace UoFiddler.Controls.UserControls
{
    public partial class TileDataControl : UserControl, ITabCommands
    {
        private readonly UltimaClient _client;
        private readonly AppSettings _appSettings;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly AppEvents _events;
        private readonly TabNavigator _navigator;
        private readonly TabStatusLine _status;
        private readonly SaveButtonState.Binding _saveButtonState;

        /// <summary>
        /// The client this control reads from.
        /// </summary>
        public UltimaClient Client => _client;

        public TabCommandTable Commands { get; }

        public bool SavesFiles => true;

        public TileDataControl(UltimaClient client, AppSettings appSettings, ProfileSettings settings, FileChangeTracker changes,
            AppEvents events,
            TabNavigator navigator)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);
            ArgumentNullException.ThrowIfNull(navigator);

            _client = client;
            _appSettings = appSettings;
            _settings = settings;
            _changes = changes;
            _events = events;
            _navigator = navigator;
            InitializeComponent();
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            AssignToolTipsToLabels();

            saveDirectlyOnChangesToolStripMenuItem.Checked = _settings.TileDataDirectlySaveOnChange;
            saveDirectlyOnChangesToolStripMenuItem.CheckedChanged += SaveDirectlyOnChangesToolStripMenuItemOnCheckedChanged;

            _events.FilePathChanged += OnFilePathChangeEvent;
            _events.TileDataChanged += OnTileDataChangeEvent;
            _events.PreviewBackgroundColorChanged += OnPreviewBackgroundColorChanged;

            pictureBoxItem.BackColor = _settings.PreviewBackgroundColor;

            _nameSearchDebouncer = new InputDebouncer(this, OnNameSearchDebounced);
            searchByNameToolStripTextBox.TextChanged += SearchByNameToolStripTextBox_TextChanged;

            _tileDataChangedDebouncer = new InputDebouncer(this, RaisePendingTileDataChanged);
            VisibleChanged += OnVisibleChangedFlushTileDataChanged;

            _reload = new DeferredReload(this, Reload);

            _status = new TabStatusLine(tileDataStatusStrip, MessageLabel);
            _saveButtonState = SaveButtonState.Bind(saveToolStripButton, _changes, FileChangeTracker.TileData);
            Disposed += (_, _) => _saveButtonState.Dispose();

            // The entry list is whichever of the two lists has focus; the handlers act on that one.
            Commands = new TabCommandTable(() => FocusedEntryList() != null);
            Commands.Add(StandardCommands.Save, () => OnClickSave(this, EventArgs.Empty), () => IsLoaded, saveToolStripButton);
            Commands.Add(StandardCommands.FindName, () => FocusSearchBox(searchByNameToolStripTextBox), null, searchByNameToolStripTextBox);
            Commands.Add(StandardCommands.GoToIndex, () => FocusSearchBox(searchByIdToolStripTextBox), null, searchByIdToolStripTextBox);
            Commands.Add(StandardCommands.FindNext, () => FindNextName(true), HasNameSearchText, searchByNameToolStripButton);
            Commands.Add(StandardCommands.FindPrevious, () => FindNextName(false), HasNameSearchText);
            Commands.Add(StandardCommands.Copy, CopyFocusedEntry, () => CanCopy(FocusedEntryList()),
                copyItemTileDataToolStripMenuItem, copyLandTileDataToolStripMenuItem);
            Commands.Add(StandardCommands.Paste, PasteOntoFocusedList, () => HasSelection(FocusedEntryList()),
                pasteSpecialItemToolStripMenuItem, pasteSpecialLandToolStripMenuItem);
        }

        private void InitLandTilesFlagsCheckBoxes()
        {
            checkedListBox2.BeginUpdate();
            try
            {
                checkedListBox2.Items.Clear();

                string[] enumNames = Enum.GetNames(typeof(TileFlag));
                int maxLength = Client.Art.IsUOAHS() ? enumNames.Length : (enumNames.Length / 2) + 1;
                for (int i = 1; i < maxLength; ++i)
                {
                    checkedListBox2.Items.Add(enumNames[i], false);
                }

                // TODO: for now we present all flags. Needs research if landtiles have only selected flags or all of them?
                // TODO: looks like only small subset is used but it is still different then these 5 below
                //checkedListBox2.Items.Add(Enum.GetName(typeof(TileFlag), TileFlag.Damaging), false);
                //checkedListBox2.Items.Add(Enum.GetName(typeof(TileFlag), TileFlag.Wet), false);
                //checkedListBox2.Items.Add(Enum.GetName(typeof(TileFlag), TileFlag.Impassable), false);
                //checkedListBox2.Items.Add(Enum.GetName(typeof(TileFlag), TileFlag.Wall), false);
                //checkedListBox2.Items.Add(Enum.GetName(typeof(TileFlag), TileFlag.NoDiagonal), false);
            }
            finally
            {
                checkedListBox2.EndUpdate();
            }
        }

        private void InitItemsFlagsCheckBoxes()
        {
            checkedListBox1.BeginUpdate();
            try
            {
                checkedListBox1.Items.Clear();

                string[] enumNames = Enum.GetNames(typeof(TileFlag));
                int maxLength = Client.Art.IsUOAHS() ? enumNames.Length : (enumNames.Length / 2) + 1;
                for (int i = 1; i < maxLength; ++i)
                {
                    checkedListBox1.Items.Add(enumNames[i], false);
                }
            }
            finally
            {
                checkedListBox1.EndUpdate();
            }
        }

        private bool _changingIndex;

        // Virtual ListView backing state. _itemIndices/_landIndices map each
        // visible row position to the real graphic id; default identity, narrowed
        // by ApplyFilterItem/ApplyFilterLand. _modifiedItems/_modifiedLand hold
        // graphic ids the user has edited in this session and should render in
        // the modified color (formerly SelectedNode.ForeColor = Red).
        private int[] _itemIndices = Array.Empty<int>();
        private int[] _landIndices = Array.Empty<int>();
        private ItemData? _itemFormFilter;
        private LandData? _landFormFilter;
        private string _nameFilter = string.Empty;
        private bool _suppressNameFilterEvent;
        private readonly InputDebouncer _nameSearchDebouncer;

        // "Apply Edits Immediately" writes every keystroke at once but tells the other tabs once typing pauses:
        // the id whose change event is waiting, or -1. Flushed when the selection changes, the tab is left or a
        // save is asked for; dropped when the client files are reloaded.
        private readonly InputDebouncer _tileDataChangedDebouncer;
        private int _pendingTileDataChangedId = -1;

        // A reload after the client files changed, held while the tab is hidden.
        private readonly DeferredReload _reload;
        private readonly HashSet<int> _modifiedItems = new HashSet<int>();
        private readonly HashSet<int> _modifiedLand = new HashSet<int>();

        private Color ModifiedColor => _appSettings.DarkMode ? Color.OrangeRed : Color.Red;

        // Snapshot of the entries the last bulk apply overwrote, so one misplaced
        // "apply to everything selected" can be taken back. Only one level is kept.
        private TileDataBulkUndo _lastBulkUndo;

        private int GetSelectedItemGraphic()
        {
            return GetPrimaryGraphic(listViewItem, _itemIndices);
        }

        private int GetSelectedLandGraphic()
        {
            return GetPrimaryGraphic(listViewLand, _landIndices);
        }

        /// <summary>
        /// The entry the editor pane shows - the focused row while it is part of the
        /// selection, which is the one the user picked last, otherwise the first
        /// selected row.
        /// </summary>
        private static int GetPrimaryGraphic(ListView listView, int[] indices)
        {
            if (listView.SelectedIndices.Count == 0)
            {
                return -1;
            }

            int row = listView.FocusedItem?.Index ?? -1;
            if (row < 0 || !listView.SelectedIndices.Contains(row))
            {
                row = listView.SelectedIndices[0];
            }

            return (uint)row < (uint)indices.Length ? indices[row] : -1;
        }

        /// <summary>
        /// Every selected graphic id in ascending order. Rows are mapped through the
        /// filter projection, so this is ids, not row positions.
        /// </summary>
        private static int[] GetSelectedGraphics(ListView listView, int[] indices)
        {
            ListView.SelectedIndexCollection selected = listView.SelectedIndices;
            var graphics = new List<int>(selected.Count);
            foreach (int row in selected)
            {
                if ((uint)row < (uint)indices.Length)
                {
                    graphics.Add(indices[row]);
                }
            }

            graphics.Sort();
            return graphics.ToArray();
        }

        private int[] GetSelectedItemGraphics()
        {
            return GetSelectedGraphics(listViewItem, _itemIndices);
        }

        private int[] GetSelectedLandGraphics()
        {
            return GetSelectedGraphics(listViewLand, _landIndices);
        }

        private static string FormatItemRow(int graphic, string name)
        {
            return string.Create(null, stackalloc char[64], $"0x{graphic:X4} ({graphic}) {name}");
        }

        private static string FormatLandRow(int graphic, string name)
        {
            return string.Create(null, stackalloc char[64], $"0x{graphic:X4} ({graphic}) {name}");
        }

        private void OnRetrieveItemVirtualItem(object sender, RetrieveVirtualItemEventArgs e)
        {
            if ((uint)e.ItemIndex >= (uint)_itemIndices.Length)
            {
                e.Item = new ListViewItem(string.Empty);
                return;
            }

            int graphic = _itemIndices[e.ItemIndex];
            string name = Client.TileData.ItemTable[graphic].Name ?? string.Empty;
            var item = new ListViewItem(FormatItemRow(graphic, name)) { Tag = graphic };
            if (_modifiedItems.Contains(graphic))
            {
                item.ForeColor = ModifiedColor;
            }
            e.Item = item;
        }

        private void OnRetrieveLandVirtualItem(object sender, RetrieveVirtualItemEventArgs e)
        {
            if ((uint)e.ItemIndex >= (uint)_landIndices.Length)
            {
                e.Item = new ListViewItem(string.Empty);
                return;
            }

            int graphic = _landIndices[e.ItemIndex];
            string name = Client.TileData.LandTable[graphic].Name ?? string.Empty;
            var item = new ListViewItem(FormatLandRow(graphic, name)) { Tag = graphic };
            if (_modifiedLand.Contains(graphic))
            {
                item.ForeColor = ModifiedColor;
            }
            e.Item = item;
        }

        private void RedrawItemRow(int graphic)
        {
            int pos = Array.IndexOf(_itemIndices, graphic);
            if (pos >= 0)
            {
                listViewItem.RedrawItems(pos, pos, false);
            }
        }

        private void RedrawLandRow(int graphic)
        {
            int pos = Array.IndexOf(_landIndices, graphic);
            if (pos >= 0)
            {
                listViewLand.RedrawItems(pos, pos, false);
            }
        }

        private void MarkItemModified(int graphic)
        {
            _modifiedItems.Add(graphic);
            RedrawItemRow(graphic);
        }

        private void MarkLandModified(int graphic)
        {
            _modifiedLand.Add(graphic);
            RedrawLandRow(graphic);
        }

        private void SelectItemRow(int rowPos)
        {
            listViewItem.SelectedIndices.Clear();
            if ((uint)rowPos < (uint)_itemIndices.Length)
            {
                listViewItem.SelectedIndices.Add(rowPos);
                listViewItem.EnsureVisible(rowPos);
                listViewItem.FocusedItem = listViewItem.Items[rowPos];
            }
        }

        private void SelectLandRow(int rowPos)
        {
            listViewLand.SelectedIndices.Clear();
            if ((uint)rowPos < (uint)_landIndices.Length)
            {
                listViewLand.SelectedIndices.Add(rowPos);
                listViewLand.EnsureVisible(rowPos);
                listViewLand.FocusedItem = listViewLand.Items[rowPos];
            }
        }

        /// <summary>
        /// Selects several rows at once, focusing the last one so the editor pane
        /// shows it. Batched - a virtual ListView raises a selection event per row.
        /// </summary>
        private static void SelectRows(ListView listView, IReadOnlyList<int> rowPositions, int rowCount)
        {
            listView.BeginUpdate();
            try
            {
                listView.SelectedIndices.Clear();
                foreach (int rowPos in rowPositions)
                {
                    if ((uint)rowPos < (uint)rowCount)
                    {
                        listView.SelectedIndices.Add(rowPos);
                    }
                }
            }
            finally
            {
                listView.EndUpdate();
            }

            if (rowPositions.Count == 0)
            {
                return;
            }

            int last = rowPositions[rowPositions.Count - 1];
            if ((uint)last < (uint)rowCount)
            {
                listView.EnsureVisible(last);
                listView.FocusedItem = listView.Items[last];
            }
        }

        private void SelectItemRows(IReadOnlyList<int> rowPositions)
        {
            SelectRows(listViewItem, rowPositions, _itemIndices.Length);
        }

        private void SelectLandRows(IReadOnlyList<int> rowPositions)
        {
            SelectRows(listViewLand, rowPositions, _landIndices.Length);
        }

        private static int[] BuildIdentity(int length)
        {
            var array = new int[length];
            for (int i = 0; i < length; ++i)
            {
                array[i] = i;
            }
            return array;
        }

        public bool IsLoaded { get; private set; }

        internal void SelectGraphic(int graphic, bool land)
        {
            // Activate the outer TileData TabPage so the virtual ListView is on
            // a visible tab before we set selection — assigning SelectedIndices
            // on a VirtualMode ListView whose parent TabPage hasn't been shown
            // does not stick across the later tab activation.
            TabPageNavigator.ActivateOwningTabPage(this);
            _reload.Flush();

            if (IsHandleCreated)
            {
                BeginInvoke(new Action(() => SearchGraphic(graphic, land)));
            }
            else
            {
                SearchGraphic(graphic, land);
            }
        }

        private bool SearchGraphic(int graphic, bool land)
        {
            if (land)
            {
                int pos = Array.IndexOf(_landIndices, graphic);
                if (pos < 0)
                {
                    // Filter may have excluded the target — reset and retry so
                    // cross-tab "Select in TileData" navigation always lands.
                    ShowAllLand();
                    pos = Array.IndexOf(_landIndices, graphic);
                }

                if (pos < 0)
                {
                    return false;
                }

                tabcontrol.SelectTab(1);
                SelectLandRow(pos);
                return true;
            }
            else
            {
                int pos = Array.IndexOf(_itemIndices, graphic);
                if (pos < 0)
                {
                    ShowAllItems();
                    pos = Array.IndexOf(_itemIndices, graphic);
                }

                if (pos < 0)
                {
                    return false;
                }

                tabcontrol.SelectTab(0);
                SelectItemRow(pos);
                return true;
            }
        }

        /// <summary>
        /// Cross-tab entry point carrying a whole selection over, e.g. from the Items
        /// tab's "Select in TileData tab". See <see cref="SelectGraphic(int, bool)"/> for why
        /// the tab has to be activated before the selection is set.
        /// </summary>
        internal void SelectGraphics(IReadOnlyList<int> graphics, bool land)
        {
            if (graphics == null || graphics.Count == 0)
            {
                return;
            }

            if (graphics.Count == 1)
            {
                SelectGraphic(graphics[0], land);
                return;
            }

            TabPageNavigator.ActivateOwningTabPage(this);
            _reload.Flush();

            if (IsHandleCreated)
            {
                BeginInvoke(new Action(() => SearchGraphics(graphics, land)));
            }
            else
            {
                SearchGraphics(graphics, land);
            }
        }

        /// <summary>
        /// Selects every given graphic. Returns false only when none of them exist at
        /// all; ids the current filter hides are reached by resetting the view once,
        /// the same way <see cref="SearchGraphic"/> does for a single id.
        /// </summary>
        private bool SearchGraphics(IReadOnlyList<int> graphics, bool land)
        {
            if (graphics == null || graphics.Count == 0)
            {
                return false;
            }

            int[] indices = land ? _landIndices : _itemIndices;
            List<int> rows = MapGraphicsToRows(graphics, indices);

            if (rows.Count < graphics.Count)
            {
                // At least one target is filtered out of the view - drop the filter so
                // the navigation always lands on the full selection.
                if (land)
                {
                    ShowAllLand();
                    indices = _landIndices;
                }
                else
                {
                    ShowAllItems();
                    indices = _itemIndices;
                }

                rows = MapGraphicsToRows(graphics, indices);
            }

            if (rows.Count == 0)
            {
                return false;
            }

            if (land)
            {
                tabcontrol.SelectTab(1);
                SelectLandRows(rows);
            }
            else
            {
                tabcontrol.SelectTab(0);
                SelectItemRows(rows);
            }

            return true;
        }

        /// <summary>
        /// Row lookup for a batch of ids. The projection arrays are always ascending -
        /// identity, or filter matches appended in order - so this can binary search
        /// instead of scanning the array once per id.
        /// </summary>
        private static List<int> MapGraphicsToRows(IReadOnlyList<int> graphics, int[] indices)
        {
            var rows = new List<int>(graphics.Count);
            foreach (int graphic in graphics)
            {
                int pos = Array.BinarySearch(indices, graphic);
                if (pos >= 0)
                {
                    rows.Add(pos);
                }
            }

            rows.Sort();
            return rows;
        }

        /// <summary>
        /// Drops the filter form's item filter; the quick name filter stays.
        /// </summary>
        private void ResetItemView()
        {
            _itemFormFilter = null;
            RebuildItemIndices();
        }

        /// <summary>
        /// Drops the filter form's land filter; the quick name filter stays.
        /// </summary>
        private void ResetLandView()
        {
            _landFormFilter = null;
            RebuildLandIndices();
        }

        /// <summary>
        /// Drops every item filter, including the quick name filter, so navigation always lands.
        /// </summary>
        private void ShowAllItems()
        {
            _itemFormFilter = null;
            if (ClearNameFilter())
            {
                RebuildLandIndices();
            }

            RebuildItemIndices();
        }

        /// <summary>
        /// Drops every land filter, including the quick name filter, so navigation always lands.
        /// </summary>
        private void ShowAllLand()
        {
            _landFormFilter = null;
            if (ClearNameFilter())
            {
                RebuildItemIndices();
            }

            RebuildLandIndices();
        }

        /// <summary>
        /// Unchecks the Filter button without letting its CheckedChanged rebuild the lists, so the
        /// caller rebuilds each list once. Returns true when the name filter was active.
        /// </summary>
        private bool ClearNameFilter()
        {
            // A pending tick would otherwise run a plain search once the button is unchecked
            _nameSearchDebouncer.Cancel();

            if (filterByNameToolStripButton.Checked)
            {
                _suppressNameFilterEvent = true;
                try
                {
                    filterByNameToolStripButton.Checked = false;
                }
                finally
                {
                    _suppressNameFilterEvent = false;
                }
            }

            if (_nameFilter.Length == 0)
            {
                return false;
            }

            _nameFilter = string.Empty;
            return true;
        }

        // Keys are routed here rather than set as menu ShortcutKeys: a shortcut on a ContextMenuStrip is
        // processed for the whole form, which would swallow Ctrl+C/Ctrl+V in every text box on every tab.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            return Commands.TryRun(keyData) || base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>
        /// The Items or Land list while it has focus, otherwise null (focus is in the edit pane or the strip).
        /// </summary>
        private ListView FocusedEntryList()
        {
            if (listViewItem.Focused)
            {
                return listViewItem;
            }

            return listViewLand.Focused ? listViewLand : null;
        }

        private static bool HasSelection(ListView listView)
        {
            return listView != null && listView.SelectedIndices.Count > 0;
        }

        /// <summary>
        /// Copy needs a selection; with several selected it copies the entry the edit pane shows.
        /// </summary>
        private static bool CanCopy(ListView listView)
        {
            return HasSelection(listView);
        }

        private void CopyFocusedEntry()
        {
            if (FocusedEntryList() == listViewLand)
            {
                OnClickCopyLandTileData(this, EventArgs.Empty);
            }
            else
            {
                OnClickCopyItemTileData(this, EventArgs.Empty);
            }
        }

        private void PasteOntoFocusedList()
        {
            if (FocusedEntryList() == listViewLand)
            {
                OnClickPasteSpecialLand(this, EventArgs.Empty);
            }
            else
            {
                OnClickPasteSpecialItem(this, EventArgs.Empty);
            }
        }

        private static void FocusSearchBox(ToolStripTextBox box)
        {
            box.Focus();
            box.SelectAll();
        }

        private bool HasNameSearchText()
        {
            return !string.IsNullOrEmpty(searchByNameToolStripTextBox.Text);
        }

        /// <summary>
        /// F3 / Shift+F3 and the Find next button: the next or previous entry of the showing list whose name
        /// matches the name box.
        /// </summary>
        private void FindNextName(bool forward)
        {
            SettleNameSearch();
            bool land = tabcontrol.SelectedIndex != 0;
            if (forward)
            {
                SearchName(searchByNameToolStripTextBox.Text, true, land);
            }
            else
            {
                SearchNamePrevious(searchByNameToolStripTextBox.Text, land);
            }
        }

        private bool SearchName(string name, bool next, bool land)
        {
            var searchMethod = SearchHelper.GetSearchMethod();
            var indices = land ? _landIndices : _itemIndices;
            var listView = land ? listViewLand : listViewItem;

            // Find next starts after the selection and wraps; a typed search starts at the first row.
            int start = next && listView.SelectedIndices.Count > 0 ? listView.SelectedIndices[0] : -1;

            for (int step = 0; step < indices.Length; ++step)
            {
                int i = SearchHelper.WrapPosition(start, step, indices.Length, true);
                int graphic = indices[i];
                string candidate = land
                    ? Client.TileData.LandTable[graphic].Name
                    : Client.TileData.ItemTable[graphic].Name;
                if (!searchMethod(name, candidate).EntryFound)
                {
                    continue;
                }

                tabcontrol.SelectTab(land ? 1 : 0);
                if (land)
                {
                    SelectLandRow(i);
                }
                else
                {
                    SelectItemRow(i);
                }
                return true;
            }

            return false;
        }

        private bool SearchNamePrevious(string name, bool land)
        {
            var searchMethod = SearchHelper.GetSearchMethod();
            var indices = land ? _landIndices : _itemIndices;
            var listView = land ? listViewLand : listViewItem;

            // Starts before the selection and wraps to the last row.
            int start = listView.SelectedIndices.Count > 0 ? listView.SelectedIndices[0] : -1;

            for (int step = 0; step < indices.Length; ++step)
            {
                int i = SearchHelper.WrapPosition(start, step, indices.Length, false);
                int graphic = indices[i];
                string candidate = land
                    ? Client.TileData.LandTable[graphic].Name
                    : Client.TileData.ItemTable[graphic].Name;
                if (!searchMethod(name, candidate).EntryFound)
                {
                    continue;
                }

                tabcontrol.SelectTab(land ? 1 : 0);
                if (land)
                {
                    SelectLandRow(i);
                }
                else
                {
                    SelectItemRow(i);
                }
                return true;
            }

            return false;
        }

        public void ApplyFilterItem(ItemData item)
        {
            _itemFormFilter = item;
            RebuildItemIndices();

            if (_itemIndices.Length > 0)
            {
                SelectItemRow(0);
            }
        }

        public void ApplyFilterLand(LandData land)
        {
            _landFormFilter = land;
            RebuildLandIndices();

            if (_landIndices.Length > 0)
            {
                SelectLandRow(0);
            }
        }

        /// <summary>
        /// Rebuilds the item rows from the filter form's filter AND the quick name filter.
        /// </summary>
        private void RebuildItemIndices()
        {
            int[] selected = GetSelectedItemGraphics();
            int primary = GetSelectedItemGraphic();

            int total = Client.TileData.ItemTable?.Length ?? 0;
            if (_itemFormFilter == null && _nameFilter.Length == 0)
            {
                _itemIndices = BuildIdentity(total);
            }
            else
            {
                var matches = new List<int>(total);
                for (int i = 0; i < total; ++i)
                {
                    ref readonly ItemData row = ref Client.TileData.ItemTable[i];

                    if (_nameFilter.Length > 0 && !SearchHelper.NameMatches(row.Name, _nameFilter))
                    {
                        continue;
                    }

                    if (_itemFormFilter is { } filter && !MatchesItemFilter(in row, in filter))
                    {
                        continue;
                    }

                    matches.Add(i);
                }

                _itemIndices = matches.ToArray();
            }

            listViewItem.VirtualListSize = _itemIndices.Length;
            RestoreSelection(listViewItem, _itemIndices, selected, primary);
            listViewItem.Invalidate();
        }

        /// <summary>
        /// Rebuilds the land rows from the filter form's filter AND the quick name filter.
        /// </summary>
        private void RebuildLandIndices()
        {
            int[] selected = GetSelectedLandGraphics();
            int primary = GetSelectedLandGraphic();

            int total = Client.TileData.LandTable?.Length ?? 0;
            if (_landFormFilter == null && _nameFilter.Length == 0)
            {
                _landIndices = BuildIdentity(total);
            }
            else
            {
                var matches = new List<int>(total);
                for (int i = 0; i < total; ++i)
                {
                    ref readonly LandData row = ref Client.TileData.LandTable[i];

                    if (_nameFilter.Length > 0 && !SearchHelper.NameMatches(row.Name, _nameFilter))
                    {
                        continue;
                    }

                    if (_landFormFilter is { } filter && !MatchesLandFilter(in row, in filter))
                    {
                        continue;
                    }

                    matches.Add(i);
                }

                _landIndices = matches.ToArray();
            }

            listViewLand.VirtualListSize = _landIndices.Length;
            RestoreSelection(listViewLand, _landIndices, selected, primary);
            listViewLand.Invalidate();
        }

        /// <summary>
        /// Reselects, by graphic id, every previously selected entry still in <paramref name="indices"/>,
        /// focusing the primary one when it survived. Rows that were filtered out are dropped; a list
        /// with nothing selected (before, or nothing surviving) is left without a selection.
        /// </summary>
        private static void RestoreSelection(ListView listView, int[] indices, int[] selectedGraphics, int primaryGraphic)
        {
            if (selectedGraphics.Length == 0)
            {
                if (listView.SelectedIndices.Count > 0)
                {
                    listView.SelectedIndices.Clear();
                }

                return;
            }

            HashSet<int> wanted = new HashSet<int>(selectedGraphics);
            List<int> rows = new List<int>(selectedGraphics.Length);
            int primaryRow = -1;
            for (int row = 0; row < indices.Length; ++row)
            {
                int graphic = indices[row];
                if (!wanted.Contains(graphic))
                {
                    continue;
                }

                if (graphic == primaryGraphic)
                {
                    primaryRow = row;
                }
                else
                {
                    rows.Add(row);
                }
            }

            // SelectRows focuses the last row it is given, so the primary goes last.
            if (primaryRow >= 0)
            {
                rows.Add(primaryRow);
            }

            SelectRows(listView, rows, indices.Length);
        }

        private static bool MatchesItemFilter(in ItemData row, in ItemData item)
        {
            if (!string.IsNullOrEmpty(item.Name) && row.Name.IndexOf(item.Name, StringComparison.OrdinalIgnoreCase) < 0)
            {
                return false;
            }
            if (item.Animation != 0 && row.Animation != item.Animation)
            {
                return false;
            }
            if (item.Weight != 0 && row.Weight != item.Weight)
            {
                return false;
            }
            if (item.Quality != 0 && row.Quality != item.Quality)
            {
                return false;
            }
            if (item.Quantity != 0 && row.Quantity != item.Quantity)
            {
                return false;
            }
            if (item.Hue != 0 && row.Hue != item.Hue)
            {
                return false;
            }
            if (item.StackingOffset != 0 && row.StackingOffset != item.StackingOffset)
            {
                return false;
            }
            if (item.Value != 0 && row.Value != item.Value)
            {
                return false;
            }
            if (item.Height != 0 && row.Height != item.Height)
            {
                return false;
            }
            if (item.MiscData != 0 && row.MiscData != item.MiscData)
            {
                return false;
            }
            if (item.Unk2 != 0 && row.Unk2 != item.Unk2)
            {
                return false;
            }
            if (item.Unk3 != 0 && row.Unk3 != item.Unk3)
            {
                return false;
            }
            if (item.Flags != 0 && (row.Flags & item.Flags) == 0)
            {
                return false;
            }

            return true;
        }

        private static bool MatchesLandFilter(in LandData row, in LandData land)
        {
            if (!string.IsNullOrEmpty(land.Name) && row.Name.IndexOf(land.Name, StringComparison.OrdinalIgnoreCase) < 0)
            {
                return false;
            }
            if (land.TextureId != 0 && row.TextureId != land.TextureId)
            {
                return false;
            }
            if (land.Flags != 0 && (row.Flags & land.Flags) == 0)
            {
                return false;
            }

            return true;
        }

        /// <summary>
        /// Applies the name box text as a filter on both lists when the Filter button is checked,
        /// keeping each list's selection when it is still visible.
        /// </summary>
        private void ApplyNameFilter()
        {
            string filter = filterByNameToolStripButton.Checked ? searchByNameToolStripTextBox.Text : string.Empty;
            if (filter == _nameFilter)
            {
                return;
            }

            // The rebuilds keep every selected entry that is still visible.
            _nameFilter = filter;
            if (!IsLoaded)
            {
                // OnLoad builds both lists with the filter
                return;
            }

            RebuildItemIndices();
            RebuildLandIndices();
        }

        private void FilterByNameToolStripButton_CheckedChanged(object sender, EventArgs e)
        {
            if (_suppressNameFilterEvent)
            {
                return;
            }

            _nameSearchDebouncer.Cancel();
            ApplyNameFilter();
        }

        private void SearchByNameToolStripTextBox_TextChanged(object sender, EventArgs e)
        {
            _nameSearchDebouncer.Restart();
        }

        /// <summary>
        /// Runs once typing in the name box pauses: filters both lists when the Filter button is checked,
        /// otherwise selects the first match in the shown list.
        /// </summary>
        private void OnNameSearchDebounced()
        {
            if (filterByNameToolStripButton.Checked)
            {
                ApplyNameFilter();
                return;
            }

            if (!IsLoaded)
            {
                return;
            }

            SearchName(searchByNameToolStripTextBox.Text, false, tabcontrol.SelectedIndex != 0);
        }

        /// <summary>
        /// Before a find next/previous: a pending filter is applied so the lists match the text,
        /// a pending plain search is dropped so it doesn't move the selection afterwards.
        /// </summary>
        private void SettleNameSearch()
        {
            if (filterByNameToolStripButton.Checked)
            {
                _nameSearchDebouncer.Flush();
            }
            else
            {
                _nameSearchDebouncer.Cancel();
            }
        }

        private void Reload()
        {
            if (IsLoaded)
            {
                OnLoad(this, new MyEventArgs(MyEventArgs.Types.ForceReload));
            }
        }

        public void OnLoad(object sender, EventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            if (IsLoaded && (!(e is MyEventArgs args) || args.Type != MyEventArgs.Types.ForceReload))
            {
                return;
            }

            InitItemsFlagsCheckBoxes();
            InitLandTilesFlagsCheckBoxes();

            _changes.SetLoaded(FileChangeTracker.TileData, true);
            _changes.SetLoaded(FileChangeTracker.Art, true);

            // Reset modification markers on full (re)load — the data is fresh
            // from disk, so nothing is dirty until the user edits it again.
            _modifiedItems.Clear();
            _modifiedLand.Clear();

            // The snapshot refers to entries that have just been replaced wholesale.
            _lastBulkUndo = null;

            ResetItemView();
            ResetLandView();

            _status.ClearMessage();
            UpdateStatusLabels();

            IsLoaded = true;
        }

        private void OnFilePathChangeEvent()
        {
            // The files were read again, so the edit a waiting change event was about is gone with them.
            _tileDataChangedDebouncer.Cancel();
            _pendingTileDataChangedId = -1;

            _reload.Request();
        }

        /// <summary>
        /// Tells the other tabs about a direct-save edit of <paramref name="id"/> (items at 0x4000 and up) once
        /// typing pauses. The data itself has already been written; a pending event for another id goes out first.
        /// </summary>
        private void QueueTileDataChanged(int id)
        {
            if (_pendingTileDataChangedId >= 0 && _pendingTileDataChangedId != id)
            {
                FlushTileDataChanged();
            }

            _pendingTileDataChangedId = id;
            _tileDataChangedDebouncer.Restart();
        }

        /// <summary>
        /// Raises a change event still waiting for typing to pause.
        /// </summary>
        private void FlushTileDataChanged()
        {
            if (_tileDataChangedDebouncer.IsPending)
            {
                _tileDataChangedDebouncer.Flush();
                return;
            }

            RaisePendingTileDataChanged();
        }

        private void RaisePendingTileDataChanged()
        {
            int id = _pendingTileDataChangedId;
            _pendingTileDataChangedId = -1;

            if (id >= 0)
            {
                _events.RaiseTileDataChanged(this, id);
            }
        }

        private void OnVisibleChangedFlushTileDataChanged(object sender, EventArgs e)
        {
            if (!Visible)
            {
                FlushTileDataChanged();
            }
        }

        private void ChangeBackgroundColorToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (colorDialog.ShowDialog() != DialogResult.OK)
            {
                return;
            }

            _settings.PreviewBackgroundColor = colorDialog.Color;
            _events.RaisePreviewBackgroundColorChanged();
        }

        private void OnPreviewBackgroundColorChanged()
        {
            pictureBoxItem.BackColor = _settings.PreviewBackgroundColor;
            pictureBoxLand.BackColor = _settings.PreviewBackgroundColor;

            RefreshItemEditor();
            RefreshLandEditor();
        }

        private void OnTileDataChangeEvent(object sender, int index)
        {
            if (!IsLoaded)
            {
                return;
            }

            if (ReferenceEquals(sender, this))
            {
                return;
            }

            if (index > 0x3FFF) // items
            {
                int graphic = index - 0x4000;
                MarkItemModified(graphic);
                if (GetSelectedItemGraphic() == graphic)
                {
                    QueueItemEditorRefresh();
                }
            }
            else
            {
                MarkLandModified(index);
                if (GetSelectedLandGraphic() == index)
                {
                    QueueLandEditorRefresh();
                }
            }
        }

        private void OnItemSelectedIndexChanged(object sender, EventArgs e)
        {
            FlushTileDataChanged();
            _status.ClearMessage();
            QueueItemEditorRefresh();
        }

        private void OnLandSelectedIndexChanged(object sender, EventArgs e)
        {
            FlushTileDataChanged();
            _status.ClearMessage();
            QueueLandEditorRefresh();
        }

        private void OnItemSelectionRangeChanged(object sender, ListViewVirtualItemsSelectionRangeChangedEventArgs e)
        {
            FlushTileDataChanged();
            _status.ClearMessage();
            QueueItemEditorRefresh();
        }

        private void OnLandSelectionRangeChanged(object sender, ListViewVirtualItemsSelectionRangeChangedEventArgs e)
        {
            FlushTileDataChanged();
            _status.ClearMessage();
            QueueLandEditorRefresh();
        }

        private void OnTabPageChanged(object sender, EventArgs e)
        {
            _status.ClearMessage();
            UpdateStatusLabels();
        }

        /// <summary>
        /// Index and name of the selected entry of the showing list (Items or Land).
        /// </summary>
        private void UpdateStatusLabels()
        {
            bool land = tabcontrol.SelectedIndex != 0;
            int graphic = land ? GetSelectedLandGraphic() : GetSelectedItemGraphic();
            if (graphic < 0)
            {
                IndexStatusLabel.Text = "Index:";
                NameStatusLabel.Text = "Name:";
                return;
            }

            string name = land ? Client.TileData.LandTable[graphic].Name : Client.TileData.ItemTable[graphic].Name;
            IndexStatusLabel.Text = $"Index: {TabStatusLine.FormatId(graphic)}";
            NameStatusLabel.Text = $"Name: {name}";
        }

        // SelectedIndexChanged fires once per row, so rubber-banding a few thousand
        // rows would otherwise repopulate the whole editor pane - art decode included -
        // once per row. Coalesce everything raised in one message-loop turn.
        private bool _itemRefreshPending;
        private bool _landRefreshPending;

        private void QueueItemEditorRefresh()
        {
            if (_itemRefreshPending || !IsHandleCreated || IsDisposed)
            {
                return;
            }

            _itemRefreshPending = true;
            BeginInvoke(new Action(() =>
            {
                _itemRefreshPending = false;
                if (!IsDisposed)
                {
                    RefreshItemEditor();
                }
            }));
        }

        private void QueueLandEditorRefresh()
        {
            if (_landRefreshPending || !IsHandleCreated || IsDisposed)
            {
                return;
            }

            _landRefreshPending = true;
            BeginInvoke(new Action(() =>
            {
                _landRefreshPending = false;
                if (!IsDisposed)
                {
                    RefreshLandEditor();
                }
            }));
        }

        private void RefreshItemEditor()
        {
            UpdateStatusLabels();
            int[] selection = GetSelectedItemGraphics();
            UpdateMultiSelectInfoLabel(multiSelectItemInfoLabel, selection.Length);

            int primary = GetSelectedItemGraphic();
            if (primary < 0)
            {
                return;
            }

            UpdateSelectedItemPreview(primary);

            if (selection.Length > 1)
            {
                ApplyItemMixedState(selection);
                _itemMultiBaseline = BuildItemEditFromEditor();
            }
            else
            {
                _itemMultiBaseline = null;
            }
        }

        private void RefreshLandEditor()
        {
            UpdateStatusLabels();
            int[] selection = GetSelectedLandGraphics();
            UpdateMultiSelectInfoLabel(multiSelectLandInfoLabel, selection.Length);

            int primary = GetSelectedLandGraphic();
            if (primary < 0)
            {
                return;
            }

            UpdateSelectedLandPreview(primary);

            if (selection.Length > 1)
            {
                ApplyLandMixedState(selection);
                _landMultiBaseline = BuildLandEditFromEditor();
            }
            else
            {
                _landMultiBaseline = null;
            }
        }

        private static void UpdateMultiSelectInfoLabel(Label label, int selectionCount)
        {
            if (selectionCount > 1)
            {
                label.Text =
                    $"{selectionCount} entries selected - 'Apply' writes what you edit to all of them."
                    + " Empty boxes and greyed flags are left unchanged.";
                label.Visible = true;
            }
            else
            {
                label.Visible = false;
            }
        }

        /// <summary>
        /// With more than one entry selected the pane shows the primary entry's values,
        /// then this blanks every box the selection disagrees on and greys every flag
        /// that is not uniformly set or clear. Blank and grey both read as "leave
        /// alone" when the edit is applied.
        /// </summary>
        private void ApplyItemMixedState(int[] selection)
        {
            ref readonly ItemData first = ref Client.TileData.ItemTable[selection[0]];

            bool sameName = true;
            bool sameAnim = true;
            bool sameWeight = true;
            bool sameQuality = true;
            bool sameQuantity = true;
            bool sameHue = true;
            bool sameStackOff = true;
            bool sameValue = true;
            bool sameHeight = true;
            bool sameMisc = true;
            bool sameUnk2 = true;
            bool sameUnk3 = true;

            TileFlag inAll = first.Flags;
            TileFlag inAny = first.Flags;

            for (int i = 1; i < selection.Length; ++i)
            {
                ref readonly ItemData row = ref Client.TileData.ItemTable[selection[i]];

                sameName &= string.Equals(row.Name, first.Name, StringComparison.Ordinal);
                sameAnim &= row.Animation == first.Animation;
                sameWeight &= row.Weight == first.Weight;
                sameQuality &= row.Quality == first.Quality;
                sameQuantity &= row.Quantity == first.Quantity;
                sameHue &= row.Hue == first.Hue;
                sameStackOff &= row.StackingOffset == first.StackingOffset;
                sameValue &= row.Value == first.Value;
                sameHeight &= row.Height == first.Height;
                sameMisc &= row.MiscData == first.MiscData;
                sameUnk2 &= row.Unk2 == first.Unk2;
                sameUnk3 &= row.Unk3 == first.Unk3;

                inAll &= row.Flags;
                inAny |= row.Flags;
            }

            _changingIndex = true;
            try
            {
                BlankIfMixed(textBoxName, sameName);
                BlankIfMixed(textBoxAnim, sameAnim);
                BlankIfMixed(textBoxWeight, sameWeight);
                BlankIfMixed(textBoxQuality, sameQuality);
                BlankIfMixed(textBoxQuantity, sameQuantity);
                BlankIfMixed(textBoxHue, sameHue);
                BlankIfMixed(textBoxStackOff, sameStackOff);
                BlankIfMixed(textBoxValue, sameValue);
                BlankIfMixed(textBoxHeigth, sameHeight);
                BlankIfMixed(textBoxUnk1, sameMisc);
                BlankIfMixed(textBoxUnk2, sameUnk2);
                BlankIfMixed(textBoxUnk3, sameUnk3);

                // Set somewhere but not everywhere.
                MarkMixedFlags(checkedListBox1, inAny & ~inAll);
            }
            finally
            {
                _changingIndex = false;
            }
        }

        private void ApplyLandMixedState(int[] selection)
        {
            ref readonly LandData first = ref Client.TileData.LandTable[selection[0]];

            bool sameName = true;
            bool sameTexture = true;

            TileFlag inAll = first.Flags;
            TileFlag inAny = first.Flags;

            for (int i = 1; i < selection.Length; ++i)
            {
                ref readonly LandData row = ref Client.TileData.LandTable[selection[i]];

                sameName &= string.Equals(row.Name, first.Name, StringComparison.Ordinal);
                sameTexture &= row.TextureId == first.TextureId;

                inAll &= row.Flags;
                inAny |= row.Flags;
            }

            _changingIndex = true;
            try
            {
                BlankIfMixed(textBoxNameLand, sameName);
                BlankIfMixed(textBoxTexID, sameTexture);

                MarkMixedFlags(checkedListBox2, inAny & ~inAll);
            }
            finally
            {
                _changingIndex = false;
            }
        }

        private static void BlankIfMixed(TextBox textBox, bool allAgree)
        {
            if (!allAgree)
            {
                textBox.Text = string.Empty;
            }
        }

        private static void MarkMixedFlags(CheckedListBox checkedListBox, TileFlag mixed)
        {
            if (mixed == TileFlag.None)
            {
                return;
            }

            Array enumValues = Enum.GetValues(typeof(TileFlag));
            for (int i = 0; i < checkedListBox.Items.Count; ++i)
            {
                if ((mixed & (TileFlag)enumValues.GetValue(i + 1)) != 0)
                {
                    checkedListBox.SetItemCheckState(i, CheckState.Indeterminate);
                }
            }
        }

        /// <summary>
        /// Multi-selection flag cycling, which CheckedListBox will not do on its own.
        /// A flag the selection disagreed on cycles leave alone -> set on all -> clear
        /// on all, so the "don't touch it" state stays reachable. A flag they all
        /// already agreed on just toggles: leaving it at the value it came up with is
        /// already a no-op, so it has no need of a third state.
        /// </summary>
        private static CheckState NextMultiSelectFlagState(CheckState current, bool wasMixed)
        {
            if (!wasMixed)
            {
                return current == CheckState.Checked ? CheckState.Unchecked : CheckState.Checked;
            }

            switch (current)
            {
                case CheckState.Indeterminate:
                    return CheckState.Checked;

                case CheckState.Checked:
                    return CheckState.Unchecked;

                default:
                    return CheckState.Indeterminate;
            }
        }

        /// <summary>
        /// True when the selection disagreed on this flag at the time the pane was
        /// populated - i.e. the baseline left it out of both masks.
        /// </summary>
        private static bool FlagWasMixed(TileFlag baselineSet, TileFlag baselineClear, int flagIndex)
        {
            Array enumValues = Enum.GetValues(typeof(TileFlag));
            if ((uint)(flagIndex + 1) >= (uint)enumValues.Length)
            {
                return false;
            }

            var flag = (TileFlag)enumValues.GetValue(flagIndex + 1);
            return (baselineSet & flag) == 0 && (baselineClear & flag) == 0;
        }

        private void UpdateSelectedItemPreview(int index)
        {
            Bitmap bit = Client.Art.GetStatic(index).ToSharedBitmap();
            if (bit != null)
            {
                Bitmap newBit = new Bitmap(pictureBoxItem.Size.Width, pictureBoxItem.Size.Height);
                using (Graphics newGraph = Graphics.FromImage(newBit))
                {
                    newGraph.Clear(_settings.PreviewBackgroundColor);
                    newGraph.DrawImage(bit, (pictureBoxItem.Size.Width - bit.Width) / 2, 1);
                }

                pictureBoxItem.Image?.Dispose();
                pictureBoxItem.Image = newBit;
            }
            else
            {
                pictureBoxItem.Image = null;
            }

            ItemData data = Client.TileData.ItemTable[index];
            _changingIndex = true;
            textBoxName.Text = data.Name;
            textBoxAnim.Text = data.Animation.ToString();
            textBoxWeight.Text = data.Weight.ToString();
            textBoxQuality.Text = data.Quality.ToString();
            textBoxQuantity.Text = data.Quantity.ToString();
            textBoxHue.Text = data.Hue.ToString();
            textBoxStackOff.Text = data.StackingOffset.ToString();
            textBoxValue.Text = data.Value.ToString();
            textBoxHeigth.Text = data.Height.ToString();
            textBoxUnk1.Text = data.MiscData.ToString();
            textBoxUnk2.Text = data.Unk2.ToString();
            textBoxUnk3.Text = data.Unk3.ToString();

            Array enumValues = Enum.GetValues(typeof(TileFlag));
            int maxLength = Client.Art.IsUOAHS() ? enumValues.Length : (enumValues.Length / 2) + 1;
            for (int i = 1; i < maxLength; ++i)
            {
                checkedListBox1.SetItemChecked(i - 1, (data.Flags & (TileFlag)enumValues.GetValue(i)) != 0);
            }
            _changingIndex = false;
        }

        private void UpdateSelectedLandPreview(int index)
        {
            Bitmap bit = Client.Art.GetLand(index).ToSharedBitmap();
            if (bit != null)
            {
                Bitmap newBit = new Bitmap(pictureBoxLand.Size.Width, pictureBoxLand.Size.Height);
                using (Graphics newGraph = Graphics.FromImage(newBit))
                {
                    newGraph.Clear(_settings.PreviewBackgroundColor);
                    newGraph.DrawImage(bit, (pictureBoxLand.Size.Width - bit.Width) / 2, 1);
                }

                pictureBoxLand.Image?.Dispose();
                pictureBoxLand.Image = newBit;
            }
            else
            {
                pictureBoxLand.Image = null;
            }

            LandData data = Client.TileData.LandTable[index];
            _changingIndex = true;
            textBoxNameLand.Text = data.Name;
            textBoxTexID.Text = data.TextureId.ToString();

            Array enumValues = Enum.GetValues(typeof(TileFlag));
            int maxLength = Client.Art.IsUOAHS() ? enumValues.Length : (enumValues.Length / 2) + 1;
            for (int i = 1; i < maxLength; ++i)
            {
                checkedListBox2.SetItemChecked(i - 1, (data.Flags & (TileFlag)enumValues.GetValue(i)) != 0);
            }

            _changingIndex = false;
        }

        // Writes the file only; field edits not yet applied stay in the edit pane.
        private void OnClickSave(object sender, EventArgs e)
        {
            FlushTileDataChanged();

            // Nothing unsaved: nothing is written.
            if (_saveButtonState.SkipUnchanged(_status))
            {
                return;
            }

            string fileName = Path.Combine(_settings.OutputPath, "tiledata.mul");
            Client.TileData.SaveTileData(fileName);
            _changes.SetChanged(FileChangeTracker.TileData, false);
            SaveFeedback.Saved(FindForm(), fileName);
        }

        private void OnClickApply(object sender, EventArgs e)
        {
            FlushTileDataChanged();
            if (tabcontrol.SelectedIndex == 0) // items
            {
                if (listViewItem.SelectedIndices.Count > 1)
                {
                    ApplyItemEditToSelection(GetSelectedItemGraphics(), BuildItemEditForSelection());
                    return;
                }

                int index = GetSelectedItemGraphic();
                if (index < 0)
                {
                    return;
                }

                ItemData item = Client.TileData.ItemTable[index];
                string name = textBoxName.Text;
                if (name.Length > 20)
                {
                    name = name.Substring(0, 20);
                }

                item.Name = name;
                if (short.TryParse(textBoxAnim.Text, out short shortRes))
                {
                    item.Animation = shortRes;
                }

                if (byte.TryParse(textBoxWeight.Text, out byte byteRes))
                {
                    item.Weight = byteRes;
                }

                if (byte.TryParse(textBoxQuality.Text, out byteRes))
                {
                    item.Quality = byteRes;
                }

                if (byte.TryParse(textBoxQuantity.Text, out byteRes))
                {
                    item.Quantity = byteRes;
                }

                if (byte.TryParse(textBoxHue.Text, out byteRes))
                {
                    item.Hue = byteRes;
                }

                if (byte.TryParse(textBoxStackOff.Text, out byteRes))
                {
                    item.StackingOffset = byteRes;
                }

                if (byte.TryParse(textBoxValue.Text, out byteRes))
                {
                    item.Value = byteRes;
                }

                if (byte.TryParse(textBoxHeigth.Text, out byteRes))
                {
                    item.Height = byteRes;
                }

                if (short.TryParse(textBoxUnk1.Text, out shortRes))
                {
                    item.MiscData = shortRes;
                }

                if (byte.TryParse(textBoxUnk2.Text, out byteRes))
                {
                    item.Unk2 = byteRes;
                }

                if (byte.TryParse(textBoxUnk3.Text, out byteRes))
                {
                    item.Unk3 = byteRes;
                }

                item.Flags = ApplyCheckedFlags(item.Flags, checkedListBox1);

                Client.TileData.ItemTable[index] = item;
                MarkItemModified(index);
                _changes.SetChanged(FileChangeTracker.TileData, true);
                _events.RaiseTileDataChanged(this, index + 0x4000);
                UpdateStatusLabels();
                if (memorySaveWarningToolStripMenuItem.Checked)
                {
                    MessageBox.Show(
                        string.Format(
                            "Edits of 0x{0:X4} ({0}) applied in memory. Click 'Save' to write to file.", index),
                        "Applied", MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1);
                }
            }
            else // land
            {
                if (listViewLand.SelectedIndices.Count > 1)
                {
                    ApplyLandEditToSelection(GetSelectedLandGraphics(), BuildLandEditForSelection());
                    return;
                }

                int index = GetSelectedLandGraphic();
                if (index < 0)
                {
                    return;
                }

                LandData land = Client.TileData.LandTable[index];
                string name = textBoxNameLand.Text;
                if (name.Length > 20)
                {
                    name = name.Substring(0, 20);
                }

                land.Name = name;
                if (ushort.TryParse(textBoxTexID.Text, out ushort shortRes))
                {
                    land.TextureId = shortRes;
                }

                land.Flags = ApplyCheckedFlags(land.Flags, checkedListBox2);

                Client.TileData.LandTable[index] = land;
                _changes.SetChanged(FileChangeTracker.TileData, true);
                _events.RaiseTileDataChanged(this, index);
                MarkLandModified(index);
                UpdateStatusLabels();
                if (memorySaveWarningToolStripMenuItem.Checked)
                {
                    MessageBox.Show(
                        string.Format(
                            "Edits of 0x{0:X4} ({0}) applied in memory. Click 'Save' to write to file.", index),
                        "Applied", MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1);
                }
            }
        }

        /// <summary>
        /// Reads the editor pane into a sparse edit. An empty or unparseable box and an
        /// indeterminate flag are both left out, so applying it across a selection only
        /// touches what the user actually filled in.
        /// </summary>
        private ItemDataEdit BuildItemEditFromEditor()
        {
            var edit = new ItemDataEdit
            {
                Name = string.IsNullOrEmpty(textBoxName.Text) ? null : TileDataBulkEdit.TruncateName(textBoxName.Text),
                Animation = ParseShort(textBoxAnim.Text),
                Weight = ParseByte(textBoxWeight.Text),
                Quality = ParseByte(textBoxQuality.Text),
                Quantity = ParseByte(textBoxQuantity.Text),
                Hue = ParseByte(textBoxHue.Text),
                StackingOffset = ParseByte(textBoxStackOff.Text),
                Value = ParseByte(textBoxValue.Text),
                Height = ParseByte(textBoxHeigth.Text),
                MiscData = ParseShort(textBoxUnk1.Text),
                Unk2 = ParseByte(textBoxUnk2.Text),
                Unk3 = ParseByte(textBoxUnk3.Text)
            };

            ReadFlagMasks(checkedListBox1, out TileFlag setFlags, out TileFlag clearFlags);
            edit.SetFlags = setFlags;
            edit.ClearFlags = clearFlags;

            return edit;
        }

        private LandDataEdit BuildLandEditFromEditor()
        {
            var edit = new LandDataEdit
            {
                Name = string.IsNullOrEmpty(textBoxNameLand.Text)
                    ? null
                    : TileDataBulkEdit.TruncateName(textBoxNameLand.Text),
                TextureId = ushort.TryParse(textBoxTexID.Text, out ushort textureId) ? textureId : (ushort?)null
            };

            ReadFlagMasks(checkedListBox2, out TileFlag setFlags, out TileFlag clearFlags);
            edit.SetFlags = setFlags;
            edit.ClearFlags = clearFlags;

            return edit;
        }

        /// <summary>
        /// The flags a single-tile save writes: what the list shows, as checked, and every bit the list
        /// doesn't show (high bits on pre-HS clients, unnamed bits) as it was.
        /// </summary>
        private static TileFlag ApplyCheckedFlags(TileFlag current, CheckedListBox checkedListBox)
        {
            ReadFlagMasks(checkedListBox, out TileFlag setFlags, out TileFlag clearFlags);
            return (current & ~(setFlags | clearFlags)) | setFlags;
        }

        private static void ReadFlagMasks(CheckedListBox checkedListBox, out TileFlag setFlags, out TileFlag clearFlags)
        {
            setFlags = TileFlag.None;
            clearFlags = TileFlag.None;

            Array enumValues = Enum.GetValues(typeof(TileFlag));
            for (int i = 0; i < checkedListBox.Items.Count; ++i)
            {
                CheckState state = checkedListBox.GetItemCheckState(i);
                if (state == CheckState.Indeterminate)
                {
                    continue;
                }

                var flag = (TileFlag)enumValues.GetValue(i + 1);
                if (state == CheckState.Checked)
                {
                    setFlags |= flag;
                }
                else
                {
                    clearFlags |= flag;
                }
            }
        }

        private static byte? ParseByte(string text)
        {
            return byte.TryParse(text, out byte value) ? value : (byte?)null;
        }

        private static short? ParseShort(string text)
        {
            return short.TryParse(text, out short value) ? value : (short?)null;
        }

        // The pane as it stood when it was populated for the current multi-selection.
        // A bulk apply writes the difference against this, so boxes and flags the user
        // left alone are neither listed in the confirmation nor written back over
        // entries that already agree.
        private ItemDataEdit _itemMultiBaseline;
        private LandDataEdit _landMultiBaseline;

        /// <summary>
        /// What the user actually changed in the pane since it was populated for this
        /// selection.
        /// </summary>
        private ItemDataEdit BuildItemEditForSelection()
        {
            ItemDataEdit current = BuildItemEditFromEditor();
            ItemDataEdit baseline = _itemMultiBaseline;
            if (baseline == null)
            {
                return current;
            }

            return new ItemDataEdit
            {
                Name = OnlyIfChanged(current.Name, baseline.Name),
                Animation = OnlyIfChanged(current.Animation, baseline.Animation),
                Weight = OnlyIfChanged(current.Weight, baseline.Weight),
                Quality = OnlyIfChanged(current.Quality, baseline.Quality),
                Quantity = OnlyIfChanged(current.Quantity, baseline.Quantity),
                Hue = OnlyIfChanged(current.Hue, baseline.Hue),
                StackingOffset = OnlyIfChanged(current.StackingOffset, baseline.StackingOffset),
                Value = OnlyIfChanged(current.Value, baseline.Value),
                Height = OnlyIfChanged(current.Height, baseline.Height),
                MiscData = OnlyIfChanged(current.MiscData, baseline.MiscData),
                Unk2 = OnlyIfChanged(current.Unk2, baseline.Unk2),
                Unk3 = OnlyIfChanged(current.Unk3, baseline.Unk3),

                // Only flags the user moved to checked / unchecked from something else.
                SetFlags = current.SetFlags & ~baseline.SetFlags,
                ClearFlags = current.ClearFlags & ~baseline.ClearFlags
            };
        }

        private LandDataEdit BuildLandEditForSelection()
        {
            LandDataEdit current = BuildLandEditFromEditor();
            LandDataEdit baseline = _landMultiBaseline;
            if (baseline == null)
            {
                return current;
            }

            return new LandDataEdit
            {
                Name = OnlyIfChanged(current.Name, baseline.Name),
                TextureId = OnlyIfChanged(current.TextureId, baseline.TextureId),
                SetFlags = current.SetFlags & ~baseline.SetFlags,
                ClearFlags = current.ClearFlags & ~baseline.ClearFlags
            };
        }

        private static T? OnlyIfChanged<T>(T? current, T? baseline) where T : struct
        {
            return current.HasValue && !EqualityComparer<T?>.Default.Equals(current, baseline)
                ? current
                : null;
        }

        private static string OnlyIfChanged(string current, string baseline)
        {
            return current != null && !string.Equals(current, baseline, StringComparison.Ordinal)
                ? current
                : null;
        }

        /// <summary>
        /// Writes one sparse edit to every selected item entry, after confirming what is
        /// about to change and snapshotting the old values for a single level of undo.
        /// </summary>
        private void ApplyItemEditToSelection(int[] graphics, ItemDataEdit edit)
        {
            if (graphics.Length == 0)
            {
                return;
            }

            string what = TileDataBulkEdit.Describe(edit);
            if (!ConfirmBulkApply(what, graphics.Length))
            {
                return;
            }

            _lastBulkUndo = TileDataBulkUndo.ForItems(Client, graphics, what);

            using (new WaitCursorScope(this))
            {
                foreach (int graphic in graphics)
                {
                    Client.TileData.ItemTable[graphic] = TileDataBulkEdit.Apply(Client.TileData.ItemTable[graphic], edit);

                    // Mark without RedrawItemRow - that scans the projection array per
                    // call, which would be quadratic over a large selection. One
                    // Invalidate below repaints the lot.
                    _modifiedItems.Add(graphic);
                    _events.RaiseTileDataChanged(this, graphic + 0x4000);
                }
            }

            _changes.SetChanged(FileChangeTracker.TileData, true);
            listViewItem.Invalidate();
            QueueItemEditorRefresh();

            ReportBulkApply(what, graphics.Length);
        }

        private void ApplyLandEditToSelection(int[] graphics, LandDataEdit edit)
        {
            if (graphics.Length == 0)
            {
                return;
            }

            string what = TileDataBulkEdit.Describe(edit);
            if (!ConfirmBulkApply(what, graphics.Length))
            {
                return;
            }

            _lastBulkUndo = TileDataBulkUndo.ForLand(Client, graphics, what);

            using (new WaitCursorScope(this))
            {
                foreach (int graphic in graphics)
                {
                    Client.TileData.LandTable[graphic] = TileDataBulkEdit.Apply(Client.TileData.LandTable[graphic], edit);
                    _modifiedLand.Add(graphic);
                    _events.RaiseTileDataChanged(this, graphic);
                }
            }

            _changes.SetChanged(FileChangeTracker.TileData, true);
            listViewLand.Invalidate();
            QueueLandEditorRefresh();

            ReportBulkApply(what, graphics.Length);
        }

        private bool ConfirmBulkApply(string what, int count)
        {
            if (string.IsNullOrEmpty(what))
            {
                MessageBox.Show(
                    "Nothing to apply - every box is empty and every flag is left unchanged.",
                    "Apply to selection", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }

            return MessageBox.Show(
                $"Apply {what} to {count} entries?",
                "Apply to selection", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        private void ReportBulkApply(string what, int count)
        {
            if (!memorySaveWarningToolStripMenuItem.Checked)
            {
                return;
            }

            MessageBox.Show(
                $"Applied {what} to {count} entries in memory.\r\n\r\nClick 'Save' to write to file.",
                "Applied", MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1);
        }

        private void MiscToolStripDropDownButton_DropDownOpening(object sender, EventArgs e)
        {
            undoBulkApplyToolStripMenuItem.Enabled = _lastBulkUndo != null;
            undoBulkApplyToolStripMenuItem.Text = _lastBulkUndo == null
                ? "Undo Last Bulk Apply"
                : $"Undo Last Bulk Apply ({_lastBulkUndo.Count} entries)";
        }

        private void OnClickUndoBulkApply(object sender, EventArgs e)
        {
            TileDataBulkUndo undo = _lastBulkUndo;
            if (undo == null)
            {
                return;
            }

            if (MessageBox.Show(
                    $"Restore {undo.Count} entries to the values they had before '{undo.Description}' was applied?",
                    "Undo bulk apply", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button1) != DialogResult.Yes)
            {
                return;
            }

            using (new WaitCursorScope(this))
            {
                for (int i = 0; i < undo.Ids.Length; ++i)
                {
                    int graphic = undo.Ids[i];
                    if (undo.Land)
                    {
                        Client.TileData.LandTable[graphic] = undo.Lands[i];
                        _events.RaiseTileDataChanged(this, graphic);
                    }
                    else
                    {
                        Client.TileData.ItemTable[graphic] = undo.Items[i];
                        _events.RaiseTileDataChanged(this, graphic + 0x4000);
                    }
                }
            }

            // The entries keep their modified marker on purpose: undoing restores what
            // was in memory before this apply, which is not necessarily what is on disk.
            _lastBulkUndo = null;
            _changes.SetChanged(FileChangeTracker.TileData, true);

            if (undo.Land)
            {
                listViewLand.Invalidate();
                QueueLandEditorRefresh();
            }
            else
            {
                listViewItem.Invalidate();
                QueueItemEditorRefresh();
            }
        }

        private void SaveDirectlyOnChangesToolStripMenuItemOnCheckedChanged(object sender, EventArgs eventArgs)
        {
            _settings.TileDataDirectlySaveOnChange = saveDirectlyOnChangesToolStripMenuItem.Checked;
        }

        // "Apply Edits Immediately" writes on every keystroke, which has no sensible
        // meaning across a multi-selection - half-typed values would land on every
        // selected entry. Bulk edits go through Apply instead, so the
        // per-keystroke path only runs while exactly one entry is selected.
        private bool DirectSaveItemEnabled =>
            saveDirectlyOnChangesToolStripMenuItem.Checked && listViewItem.SelectedIndices.Count == 1;

        private bool DirectSaveLandEnabled =>
            saveDirectlyOnChangesToolStripMenuItem.Checked && listViewLand.SelectedIndices.Count == 1;

        private void OnTextChangedItemAnim(object sender, EventArgs e)
        {
            if (!DirectSaveItemEnabled)
            {
                return;
            }

            if (_changingIndex)
            {
                return;
            }

            int index = GetSelectedItemGraphic();
            if (index < 0)
            {
                return;
            }

            if (!short.TryParse(textBoxAnim.Text, out short shortRes))
            {
                return;
            }

            ItemData item = Client.TileData.ItemTable[index];
            item.Animation = shortRes;
            Client.TileData.ItemTable[index] = item;
            MarkItemModified(index);
            _changes.SetChanged(FileChangeTracker.TileData, true);
            QueueTileDataChanged(index + 0x4000);
        }

        private void OnTextChangedItemName(object sender, EventArgs e)
        {
            if (!DirectSaveItemEnabled)
            {
                return;
            }

            if (_changingIndex)
            {
                return;
            }

            int index = GetSelectedItemGraphic();
            if (index < 0)
            {
                return;
            }

            ItemData item = Client.TileData.ItemTable[index];
            string name = textBoxName.Text;
            if (name.Length == 0)
            {
                return;
            }

            if (name.Length > 20)
            {
                name = name.Substring(0, 20);
            }

            item.Name = name;

            Client.TileData.ItemTable[index] = item;
            MarkItemModified(index);
            _changes.SetChanged(FileChangeTracker.TileData, true);
            QueueTileDataChanged(index + 0x4000);
            UpdateStatusLabels();
        }

        private void OnTextChangedItemWeight(object sender, EventArgs e)
        {
            if (!DirectSaveItemEnabled)
            {
                return;
            }

            if (_changingIndex)
            {
                return;
            }

            int index = GetSelectedItemGraphic();
            if (index < 0)
            {
                return;
            }

            if (!byte.TryParse(textBoxWeight.Text, out byte byteRes))
            {
                return;
            }

            ItemData item = Client.TileData.ItemTable[index];
            item.Weight = byteRes;
            Client.TileData.ItemTable[index] = item;
            MarkItemModified(index);
            _changes.SetChanged(FileChangeTracker.TileData, true);
            QueueTileDataChanged(index + 0x4000);
        }

        private void OnTextChangedItemQuality(object sender, EventArgs e)
        {
            if (!DirectSaveItemEnabled)
            {
                return;
            }

            if (_changingIndex)
            {
                return;
            }

            int index = GetSelectedItemGraphic();
            if (index < 0)
            {
                return;
            }

            if (!byte.TryParse(textBoxQuality.Text, out byte byteRes))
            {
                return;
            }

            ItemData item = Client.TileData.ItemTable[index];
            item.Quality = byteRes;
            Client.TileData.ItemTable[index] = item;
            MarkItemModified(index);
            _changes.SetChanged(FileChangeTracker.TileData, true);
            QueueTileDataChanged(index + 0x4000);
        }

        private void OnTextChangedItemQuantity(object sender, EventArgs e)
        {
            if (!DirectSaveItemEnabled)
            {
                return;
            }

            if (_changingIndex)
            {
                return;
            }

            int index = GetSelectedItemGraphic();
            if (index < 0)
            {
                return;
            }

            if (!byte.TryParse(textBoxQuantity.Text, out byte byteRes))
            {
                return;
            }

            ItemData item = Client.TileData.ItemTable[index];
            item.Quantity = byteRes;
            Client.TileData.ItemTable[index] = item;
            MarkItemModified(index);
            _changes.SetChanged(FileChangeTracker.TileData, true);
            QueueTileDataChanged(index + 0x4000);
        }

        private void OnTextChangedItemHue(object sender, EventArgs e)
        {
            if (!DirectSaveItemEnabled)
            {
                return;
            }

            if (_changingIndex)
            {
                return;
            }

            int index = GetSelectedItemGraphic();
            if (index < 0)
            {
                return;
            }

            if (!byte.TryParse(textBoxHue.Text, out byte byteRes))
            {
                return;
            }

            ItemData item = Client.TileData.ItemTable[index];
            item.Hue = byteRes;
            Client.TileData.ItemTable[index] = item;
            MarkItemModified(index);
            _changes.SetChanged(FileChangeTracker.TileData, true);
            QueueTileDataChanged(index + 0x4000);
        }

        private void OnTextChangedItemStackOff(object sender, EventArgs e)
        {
            if (!DirectSaveItemEnabled)
            {
                return;
            }

            if (_changingIndex)
            {
                return;
            }

            int index = GetSelectedItemGraphic();
            if (index < 0)
            {
                return;
            }

            if (!byte.TryParse(textBoxStackOff.Text, out byte byteRes))
            {
                return;
            }

            ItemData item = Client.TileData.ItemTable[index];
            item.StackingOffset = byteRes;
            Client.TileData.ItemTable[index] = item;
            MarkItemModified(index);
            _changes.SetChanged(FileChangeTracker.TileData, true);
            QueueTileDataChanged(index + 0x4000);
        }

        private void OnTextChangedItemValue(object sender, EventArgs e)
        {
            if (!DirectSaveItemEnabled)
            {
                return;
            }

            if (_changingIndex)
            {
                return;
            }

            int index = GetSelectedItemGraphic();
            if (index < 0)
            {
                return;
            }

            if (!byte.TryParse(textBoxValue.Text, out byte byteRes))
            {
                return;
            }

            ItemData item = Client.TileData.ItemTable[index];
            item.Value = byteRes;
            Client.TileData.ItemTable[index] = item;
            MarkItemModified(index);
            _changes.SetChanged(FileChangeTracker.TileData, true);
            QueueTileDataChanged(index + 0x4000);
        }

        private void OnTextChangedItemHeight(object sender, EventArgs e)
        {
            if (!DirectSaveItemEnabled)
            {
                return;
            }

            if (_changingIndex)
            {
                return;
            }

            int index = GetSelectedItemGraphic();
            if (index < 0)
            {
                return;
            }

            if (!byte.TryParse(textBoxHeigth.Text, out byte byteRes))
            {
                return;
            }

            ItemData item = Client.TileData.ItemTable[index];
            item.Height = byteRes;
            Client.TileData.ItemTable[index] = item;
            MarkItemModified(index);
            _changes.SetChanged(FileChangeTracker.TileData, true);
            QueueTileDataChanged(index + 0x4000);
        }

        private void OnTextChangedItemMiscData(object sender, EventArgs e)
        {
            if (!DirectSaveItemEnabled)
            {
                return;
            }

            if (_changingIndex)
            {
                return;
            }

            int index = GetSelectedItemGraphic();
            if (index < 0)
            {
                return;
            }

            if (!short.TryParse(textBoxUnk1.Text, out short shortRes))
            {
                return;
            }

            ItemData item = Client.TileData.ItemTable[index];
            item.MiscData = shortRes;
            Client.TileData.ItemTable[index] = item;
            MarkItemModified(index);
            _changes.SetChanged(FileChangeTracker.TileData, true);
            QueueTileDataChanged(index + 0x4000);
        }

        private void OnTextChangedItemUnk2(object sender, EventArgs e)
        {
            if (!DirectSaveItemEnabled)
            {
                return;
            }

            if (_changingIndex)
            {
                return;
            }

            int index = GetSelectedItemGraphic();
            if (index < 0)
            {
                return;
            }

            if (!byte.TryParse(textBoxUnk2.Text, out byte byteRes))
            {
                return;
            }

            ItemData item = Client.TileData.ItemTable[index];
            item.Unk2 = byteRes;
            Client.TileData.ItemTable[index] = item;
            MarkItemModified(index);
            _changes.SetChanged(FileChangeTracker.TileData, true);
            QueueTileDataChanged(index + 0x4000);
        }

        private void OnTextChangedItemUnk3(object sender, EventArgs e)
        {
            if (!DirectSaveItemEnabled)
            {
                return;
            }

            if (_changingIndex)
            {
                return;
            }

            int index = GetSelectedItemGraphic();
            if (index < 0)
            {
                return;
            }

            if (!byte.TryParse(textBoxUnk3.Text, out byte byteRes))
            {
                return;
            }

            ItemData item = Client.TileData.ItemTable[index];
            item.Unk3 = byteRes;
            Client.TileData.ItemTable[index] = item;
            MarkItemModified(index);
            _changes.SetChanged(FileChangeTracker.TileData, true);
            QueueTileDataChanged(index + 0x4000);
        }

        private void OnTextChangedLandName(object sender, EventArgs e)
        {
            if (!DirectSaveLandEnabled)
            {
                return;
            }

            if (_changingIndex)
            {
                return;
            }

            int index = GetSelectedLandGraphic();
            if (index < 0)
            {
                return;
            }

            LandData land = Client.TileData.LandTable[index];
            string name = textBoxNameLand.Text;
            if (name.Length == 0)
            {
                return;
            }

            if (name.Length > 20)
            {
                name = name.Substring(0, 20);
            }

            land.Name = name;
            Client.TileData.LandTable[index] = land;
            MarkLandModified(index);
            _changes.SetChanged(FileChangeTracker.TileData, true);
            QueueTileDataChanged(index);
            UpdateStatusLabels();
        }

        private void OnTextChangedLandTexID(object sender, EventArgs e)
        {
            if (!DirectSaveLandEnabled)
            {
                return;
            }

            if (_changingIndex)
            {
                return;
            }

            int index = GetSelectedLandGraphic();
            if (index < 0)
            {
                return;
            }

            if (!ushort.TryParse(textBoxTexID.Text, out ushort shortRes))
            {
                return;
            }

            LandData land = Client.TileData.LandTable[index];
            land.TextureId = shortRes;
            Client.TileData.LandTable[index] = land;
            MarkLandModified(index);
            _changes.SetChanged(FileChangeTracker.TileData, true);
            QueueTileDataChanged(index);
        }

        private void OnFlagItemCheckItems(object sender, ItemCheckEventArgs e)
        {
            if (_changingIndex)
            {
                return;
            }

            if (listViewItem.SelectedIndices.Count > 1)
            {
                bool wasMixed = _itemMultiBaseline != null
                                && FlagWasMixed(_itemMultiBaseline.SetFlags, _itemMultiBaseline.ClearFlags, e.Index);
                e.NewValue = NextMultiSelectFlagState(e.CurrentValue, wasMixed);
                return;
            }

            if (!saveDirectlyOnChangesToolStripMenuItem.Checked)
            {
                return;
            }

            if (e.CurrentValue == e.NewValue)
            {
                return;
            }

            int index = GetSelectedItemGraphic();
            if (index < 0)
            {
                return;
            }

            ItemData item = Client.TileData.ItemTable[index];
            Array enumValues = Enum.GetValues(typeof(TileFlag));

            TileFlag changeFlag = (TileFlag)enumValues.GetValue(e.Index + 1);

            if ((item.Flags & changeFlag) != 0) // better double check
            {
                if (e.NewValue != CheckState.Unchecked)
                {
                    return;
                }

                item.Flags ^= changeFlag;
                Client.TileData.ItemTable[index] = item;
                MarkItemModified(index);
                _changes.SetChanged(FileChangeTracker.TileData, true);
                _events.RaiseTileDataChanged(this, index + 0x4000);
            }
            else if ((item.Flags & changeFlag) == 0)
            {
                if (e.NewValue != CheckState.Checked)
                {
                    return;
                }

                item.Flags |= changeFlag;
                Client.TileData.ItemTable[index] = item;
                MarkItemModified(index);
                _changes.SetChanged(FileChangeTracker.TileData, true);
                _events.RaiseTileDataChanged(this, index + 0x4000);
            }
        }

        private void OnFlagItemCheckLandTiles(object sender, ItemCheckEventArgs e)
        {
            if (_changingIndex)
            {
                return;
            }

            if (listViewLand.SelectedIndices.Count > 1)
            {
                bool wasMixed = _landMultiBaseline != null
                                && FlagWasMixed(_landMultiBaseline.SetFlags, _landMultiBaseline.ClearFlags, e.Index);
                e.NewValue = NextMultiSelectFlagState(e.CurrentValue, wasMixed);
                return;
            }

            if (!saveDirectlyOnChangesToolStripMenuItem.Checked)
            {
                return;
            }

            if (e.CurrentValue == e.NewValue)
            {
                return;
            }

            int index = GetSelectedLandGraphic();
            if (index < 0)
            {
                return;
            }

            LandData land = Client.TileData.LandTable[index];

            // The list holds every TileFlag in enum order (index 0 is None and is not
            // listed), the same mapping OnClickApply uses. It used to be a
            // hardcoded switch over five flags, which toggled the wrong bit for the
            // first five entries and did nothing at all past them.
            Array enumValues = Enum.GetValues(typeof(TileFlag));
            var changeFlag = (TileFlag)enumValues.GetValue(e.Index + 1);

            if ((land.Flags & changeFlag) != 0)
            {
                if (e.NewValue != CheckState.Unchecked)
                {
                    return;
                }

                land.Flags ^= changeFlag;
                Client.TileData.LandTable[index] = land;
                MarkLandModified(index);
                _changes.SetChanged(FileChangeTracker.TileData, true);
                _events.RaiseTileDataChanged(this, index);
            }
            else if ((land.Flags & changeFlag) == 0)
            {
                if (e.NewValue != CheckState.Checked)
                {
                    return;
                }

                land.Flags |= changeFlag;
                Client.TileData.LandTable[index] = land;
                MarkLandModified(index);
                _changes.SetChanged(FileChangeTracker.TileData, true);
                _events.RaiseTileDataChanged(this, index);
            }
        }

        private void OnClickExport(object sender, EventArgs e)
        {
            string path = _settings.OutputPath;
            if (tabcontrol.SelectedIndex == 0) // items
            {
                string fileName = Path.Combine(path, "ItemData.csv");
                Client.TileData.ExportItemDataToCsv(fileName);

                SaveFeedback.Saved(FindForm(), fileName);
            }
            else
            {
                string fileName = Path.Combine(path, "LandData.csv");
                Client.TileData.ExportLandDataToCsv(fileName);

                SaveFeedback.Saved(FindForm(), fileName);
            }
        }
        private void OnClickSelectItem(object sender, EventArgs e)
        {
            int index = GetSelectedItemGraphic();
            if (index < 0)
            {
                return;
            }

            var found = _navigator.ShowItem(index);
            if (!found)
            {
                MessageBox.Show("You need to load Items tab first.", "Information");
            }
        }

        private void OnClickSelectInLandTiles(object sender, EventArgs e)
        {
            int index = GetSelectedLandGraphic();
            if (index < 0)
            {
                return;
            }

            var found = _navigator.ShowLandTile(index);
            if (!found)
            {
                MessageBox.Show("You need to load Land Tiles tab first.", "Information");
            }
        }

        private void OnClickSelectRadarItem(object sender, EventArgs e)
        {
            int index = GetSelectedItemGraphic();
            if (index < 0)
            {
                return;
            }

            _navigator.ShowRadarColor(index, false);
        }

        private void OnClickSelectRadarLand(object sender, EventArgs e)
        {
            int index = GetSelectedLandGraphic();
            if (index < 0)
            {
                return;
            }

            _navigator.ShowRadarColor(index, true);
        }

        private void OnClickImport(object sender, EventArgs e)
        {
            using (var dialog = new OpenFileDialog
            {
                Multiselect = false,
                Title = "Choose csv file to import",
                CheckFileExists = true,
                Filter = "csv files (*.csv)|*.csv"
            })
            {
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                _changes.SetChanged(FileChangeTracker.TileData, true);
                if (tabcontrol.SelectedIndex == 0) // items
                {
                    Client.TileData.ImportItemDataFromCsv(dialog.FileName);
                }
                else
                {
                    Client.TileData.ImportLandDataFromCsv(dialog.FileName);
                }

                Reload();
            }
        }

        private TileDataFilterForm _filterFormForm;

        private void OnClickSetFilter(object sender, EventArgs e)
        {
            if (_filterFormForm?.IsDisposed == false)
            {
                return;
            }

            _filterFormForm = new TileDataFilterForm(Client, ApplyFilterItem, ApplyFilterLand)
            {
                TopMost = true
            };
            _filterFormForm.Show();
        }

        private const int _maleGumpOffset = 50_000;
        private const int _femaleGumpOffset = 60_000;

        private void SelectInGumpsTab(int tiledataIndex, bool female = false)
        {
            int gumpOffset = female ? _femaleGumpOffset : _maleGumpOffset;
            var animation = Client.TileData.ItemTable[tiledataIndex].Animation;

            _navigator.ShowGump(animation + gumpOffset);
        }

        private void SelectInGumpsTabMaleToolStripMenuItem_Click(object sender, EventArgs e)
        {
            int graphic = GetSelectedItemGraphic();
            if (graphic <= 0)
            {
                return;
            }

            SelectInGumpsTab(graphic);
        }

        private void SelectInGumpsTabFemaleToolStripMenuItem_Click(object sender, EventArgs e)
        {
            int graphic = GetSelectedItemGraphic();
            if (graphic <= 0)
            {
                return;
            }

            SelectInGumpsTab(graphic, true);
        }

        // In-process clipboard for tiledata entries, one slot per table so item data can
        // never land on a land tile. Not the Windows clipboard - there is no sensible
        // text form of a tiledata entry to hand to other applications. It holds this
        // session's client data, so it goes with the session.
        private ItemData? _copiedItem;
        private int _copiedItemGraphic = -1;
        private LandData? _copiedLand;
        private int _copiedLandGraphic = -1;

        // The Paste Special dialog's choices of the last paste, for the next one.
        private readonly TileDataPasteChoices _pasteChoices = new TileDataPasteChoices();

        private void OnClickCopyItemTileData(object sender, EventArgs e)
        {
            int graphic = GetSelectedItemGraphic();
            if (graphic < 0)
            {
                return;
            }

            _copiedItem = Client.TileData.ItemTable[graphic];
            _copiedItemGraphic = graphic;
        }

        private void OnClickCopyLandTileData(object sender, EventArgs e)
        {
            int graphic = GetSelectedLandGraphic();
            if (graphic < 0)
            {
                return;
            }

            _copiedLand = Client.TileData.LandTable[graphic];
            _copiedLandGraphic = graphic;
        }

        private void OnClickPasteSpecialItem(object sender, EventArgs e)
        {
            if (_copiedItem == null)
            {
                return;
            }

            int[] graphics = GetSelectedItemGraphics();
            if (graphics.Length == 0)
            {
                return;
            }

            using (var dialog = new TileDataPasteSpecialForm(Client, _copiedItem.Value, _copiedItemGraphic, graphics.Length, _pasteChoices))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                ApplyItemEditToSelection(graphics, dialog.BuildItemEdit());
            }
        }

        private void OnClickPasteSpecialLand(object sender, EventArgs e)
        {
            if (_copiedLand == null)
            {
                return;
            }

            int[] graphics = GetSelectedLandGraphics();
            if (graphics.Length == 0)
            {
                return;
            }

            using (var dialog = new TileDataPasteSpecialForm(Client, _copiedLand.Value, _copiedLandGraphic, graphics.Length, _pasteChoices))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                ApplyLandEditToSelection(graphics, dialog.BuildLandEdit());
            }
        }

        private void LandTilesContextMenuStrip_Opening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            int selectedCount = listViewLand.SelectedIndices.Count;

            copyLandTileDataToolStripMenuItem.Enabled = CanCopy(listViewLand);
            pasteSpecialLandToolStripMenuItem.Enabled = _copiedLand != null && HasSelection(listViewLand);
            pasteSpecialLandToolStripMenuItem.Text = selectedCount > 1
                ? $"Paste Special onto {selectedCount}..."
                : "Paste Special...";
        }

        private void ItemsContextMenuStrip_Opening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            int selectedCount = listViewItem.SelectedIndices.Count;

            copyItemTileDataToolStripMenuItem.Enabled = CanCopy(listViewItem);
            pasteSpecialItemToolStripMenuItem.Enabled = _copiedItem != null && HasSelection(listViewItem);
            pasteSpecialItemToolStripMenuItem.Text = selectedCount > 1
                ? $"Paste Special onto {selectedCount}..."
                : "Paste Special...";

            int graphic = GetSelectedItemGraphic();
            if (graphic <= 0)
            {
                selectInGumpsTabMaleToolStripMenuItem.Enabled = false;
                selectInGumpsTabFemaleToolStripMenuItem.Enabled = false;
                selectInAnimDataTabToolStripMenuItem.Enabled = false;
            }
            else
            {
                var itemData = Client.TileData.ItemTable[graphic];

                if (itemData.Animation > 0)
                {
                    selectInGumpsTabMaleToolStripMenuItem.Enabled =
                        _navigator.HasGump(itemData.Animation + _maleGumpOffset);

                    selectInGumpsTabFemaleToolStripMenuItem.Enabled =
                        _navigator.HasGump(itemData.Animation + _femaleGumpOffset);
                }
                else
                {
                    selectInGumpsTabMaleToolStripMenuItem.Enabled = false;
                    selectInGumpsTabFemaleToolStripMenuItem.Enabled = false;
                }

                selectInAnimDataTabToolStripMenuItem.Enabled =
                    Client.Animdata.GetAnimData(graphic) != null;
            }
        }

        private void SelectInAnimDataTabToolStripMenuItem_Click(object sender, EventArgs e)
        {
            int graphic = GetSelectedItemGraphic();
            if (graphic <= 0)
            {
                return;
            }

            _navigator.ShowAnimData(graphic);
        }

        /// <summary>
        /// DoubleClick event handler on the TextBoxTexID. Sets the TexID to the Tag value of the node
        /// i.e. 0x256 (598) lava -> 598.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void TextBoxTexID_DoubleClick(object sender, EventArgs e)
        {
            if (!setTextureOnDoubleClickToolStripMenuItem.Checked)
            {
                return;
            }

            int index = GetSelectedLandGraphic();
            if (index < 0)
            {
                return;
            }

            if (!int.TryParse(textBoxTexID.Text, out int texIdValue) || texIdValue == index)
            {
                return;
            }

            textBoxTexID.Text = $"{index}";
        }

        /// <summary>
        /// Click event handler on the "Set Textures" menu item. Sets all the land tiles TextureId to their index.
        /// This is written under the assumption that LandTileID == TextureId for every LandTile.
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void SetTextureMenuItem_Click(object sender, EventArgs e)
        {
            DialogResult result = MessageBox.Show(
                "Do you want to set TexID for all land tiles?\n\n" +
                "This operation assumes that land tile index value is equal to texture index value.\n\n" +
                "It will only consider land tiles where TexID is 0.\n\nContinue?",
                "Set textures",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (result != DialogResult.Yes)
            {
                return;
            }

            var updated = 0;
            for (int i = 0; i < Client.TileData.LandTable.Length; ++i)
            {
                if (!Client.Textures.TestTexture(i) || Client.TileData.LandTable[i].TextureId != 0)
                {
                    continue;
                }

                Client.TileData.LandTable[i].TextureId = (ushort)i;

                MarkLandModified(i);
                updated++;

                _changes.SetChanged(FileChangeTracker.TileData, true);
            }

            MessageBox.Show(updated > 0 ? $"Updated {updated} land tile(s)." : "Nothing was updated.", "Set textures");
        }

        // Typing selects the entry with that id; keys that do not change the text (Ctrl+G, F3) leave the selection alone.
        private void SearchByIdToolStripTextBox_TextChanged(object sender, EventArgs e)
        {
            SelectEntryByIndexText();
        }

        // Enter selects the entry again, as it did when every key-up searched.
        private void SearchByIdToolStripTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            e.Handled = true;
            e.SuppressKeyPress = true;
            SelectEntryByIndexText();
        }

        /// <summary>
        /// Selects the entry whose id the index box holds in the showing list; an empty or unparsable box does nothing.
        /// </summary>
        private void SelectEntryByIndexText()
        {
            if (!Utils.ConvertStringToInt(searchByIdToolStripTextBox.Text, out int indexValue, 0, Client.Art.GetMaxItemId()))
            {
                return;
            }

            var maximumIndex = Client.Art.GetMaxItemId();

            if (indexValue < 0)
            {
                indexValue = 0;
            }

            if (indexValue > maximumIndex)
            {
                indexValue = maximumIndex;
            }

            var landTilesSelected = tabcontrol.SelectedIndex != 0;

            SearchGraphic(indexValue, landTilesSelected);
        }

        private void SearchByNameToolStripTextBox_KeyUp(object sender, KeyEventArgs e)
        {
            // F3 / Shift+F3 run through the command table.
            // Typing is handled by TextChanged through the debouncer.
            // Enter runs the pending search at once.
            if (e.KeyCode == Keys.Enter)
            {
                _nameSearchDebouncer.Flush();
            }
        }

        private void SearchByNameToolStripButton_Click(object sender, EventArgs e)
        {
            FindNextName(true);
        }

        private void HelpToolStripButton_Click(object sender, EventArgs e)
        {
            using var form = new TileDataHelpForm(_appSettings);
            form.ShowDialog(this);
        }

        private void AssignToolTipsToLabels()
        {
            // Statics
            toolTipComponent.SetToolTip(nameLabel, GetDescription(nameLabel));
            toolTipComponent.SetToolTip(animLabel, GetDescription(animLabel));
            toolTipComponent.SetToolTip(weightLabel, GetDescription(weightLabel));
            toolTipComponent.SetToolTip(layerLabel, GetDescription(layerLabel));
            toolTipComponent.SetToolTip(quantityLabel, GetDescription(quantityLabel));
            toolTipComponent.SetToolTip(valueLabel, GetDescription(valueLabel));
            toolTipComponent.SetToolTip(stackOffLabel, GetDescription(stackOffLabel));
            toolTipComponent.SetToolTip(hueLabel, GetDescription(hueLabel));
            toolTipComponent.SetToolTip(unknown2Label, GetDescription(unknown2Label));
            toolTipComponent.SetToolTip(miscDataLabel, GetDescription(miscDataLabel));
            toolTipComponent.SetToolTip(heightLabel, GetDescription(heightLabel));
            toolTipComponent.SetToolTip(unknown3Label, GetDescription(unknown3Label));

            // Land Tiles
            toolTipComponent.SetToolTip(landNameLabel, GetDescription(landNameLabel));
            toolTipComponent.SetToolTip(landTexIdLabel, GetDescription(landTexIdLabel));
        }

        private string GetDescription(object sender)
        {
            string description = string.Empty;

            if (sender == nameLabel)
            {
                description = "This field is for the name of the item, which can be a maximum of 20 characters.";
            }
            else if (sender == animLabel)
            {
                description = "This field is for the animation ID associated with the item.";
            }
            else if (sender == weightLabel)
            {
                description = "This field is for the weight of the item.";
            }
            else if (sender == layerLabel)
            {
                description = new StringBuilder()
                    .AppendLine("This field is for the layer of the item:")
                    .AppendLine("")
                    .AppendLine("1 One handed weapon")
                    .AppendLine("2 Two handed weapon, shield, or misc.")
                    .AppendLine("3 Shoes")
                    .AppendLine("4 Pants")
                    .AppendLine("5 Shirt")
                    .AppendLine("6 Helm / Line")
                    .AppendLine("7 Gloves")
                    .AppendLine("8 Ring")
                    .AppendLine("9 Talisman")
                    .AppendLine("10 Neck")
                    .AppendLine("11 Hair")
                    .AppendLine("12 Waist (half apron)")
                    .AppendLine("13 Torso (inner) (chest armor)")
                    .AppendLine("14 Bracelet")
                    .AppendLine("15 Unused (but backpackers for backpackers go to 21)")
                    .AppendLine("16 Facial Hair")
                    .AppendLine("17 Torso (middle) (surcoat, tunic, full apron, sash)")
                    .AppendLine("18 Earrings")
                    .AppendLine("19 Arms")
                    .AppendLine("20 Back (cloak)")
                    .AppendLine("21 Backpack")
                    .AppendLine("22 Torso (outer) (robe)")
                    .AppendLine("23 Legs (outer) (skirt / kilt)")
                    .AppendLine("24 Legs (inner) (leg armor)")
                    .AppendLine("25 Mount (horse, ostard, etc)")
                    .AppendLine("26 NPC Buy Restock container")
                    .AppendLine("27 NPC Buy no restock container")
                    .AppendLine("28 NPC Sell container")
                    .ToString();
            }
            else if (sender == quantityLabel)
            {
                description = "This field is for the quantity of the item.";
            }
            else if (sender == valueLabel)
            {
                description = "This field is for the value of the item.";
            }
            else if (sender == stackOffLabel)
            {
                description = new StringBuilder()
                    .AppendLine("StackOff refers to the stacking offset in pixels when multiple items are stacked.")
                    .AppendLine("A higher StackOff value means the items will appear further apart from each other within the stack.")
                    .ToString();
            }
            else if (sender == hueLabel)
            {
                description = "This field is for the hue (color) of the item.";
            }
            else if (sender == unknown2Label)
            {
                description = "This field is for the second unknown value.";
            }
            else if (sender == miscDataLabel)
            {
                description = "Old UO Demo weapon template definition";
            }
            else if (sender == heightLabel)
            {
                description = "This field is for the height of the item.";
            }
            else if (sender == unknown3Label)
            {
                description = "This field is for the third unknown value.";
            }
            else if (sender == landNameLabel)
            {
                description = "This field is for the name of the land tile, which can be a maximum of 20 characters.";
            }
            else if (sender == landTexIdLabel)
            {
                description = "This field is for the texture ID associated with the land tile.";
            }

            return description;
        }
    }
}