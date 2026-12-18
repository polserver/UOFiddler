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
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;
using Ultima;
using Ultima.Uop;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Controls.Forms;
using UoFiddler.Controls.Helpers;

namespace UoFiddler.Controls.UserControls
{
    public partial class GumpControl : UserControl, ITabCommands
    {
        // The key UiMemory remembers this tab's export format under.
        private const string _exportFormatKey = "Gumps";

        // The name prefix the single and bulk exports write, which Replace from Folder reads back.
        private const string _exportNamePrefix = "Gump ";

        private readonly UltimaClient _client;
        private readonly AppPaths _paths;
        private readonly AppSettings _appSettings;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly ClientFileSaveCommand _saveCommand;
        private readonly BulkExportRunner _exportRunner = new BulkExportRunner();

        // Tells the save command the preload reads the gumps; held from its start to its completed event.
        private IDisposable _preloadRead;

        // Number of gumps the running preload reads; the progress bar's maximum.
        private int _preloadTotal;
        private readonly AppEvents _events;
        private readonly UiMemory _uiMemory;
        private readonly TabStatusLine _status;
        private readonly SaveButtonState.Binding _saveButtonState;

        /// <summary>
        /// The client this control reads from.
        /// </summary>
        public UltimaClient Client => _client;

        public TabCommandTable Commands { get; }

        public bool SavesFiles => true;

        public GumpControl(UltimaClient client, AppPaths paths, AppSettings appSettings, ProfileSettings settings,
            FileChangeTracker changes, AppEvents events, ClientFileSaveCommand saveCommand, UiMemory uiMemory)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(paths);
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);
            ArgumentNullException.ThrowIfNull(saveCommand);
            ArgumentNullException.ThrowIfNull(uiMemory);

            _client = client;
            _paths = paths;
            _appSettings = appSettings;
            _settings = settings;
            _changes = changes;
            _events = events;
            _saveCommand = saveCommand;
            _uiMemory = uiMemory;
            InitializeComponent();
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint,
                true);
            ConfigureListView();

            pictureBox.BackColor = _settings.PreviewBackgroundColor;

            Disposed += (_, _) =>
            {
                _rowBackgroundBrush.Dispose();
                _tagFont?.Dispose();
            };

            _reload = new DeferredReload(this, Reload);
            _nameFilterDebouncer = new InputDebouncer(this, ApplyNameFilter);

            _status = new TabStatusLine(statusStrip, MessageLabel, ProgressBar);
            _saveButtonState = SaveButtonState.Bind(saveToolStripButton, _changes, FileChangeTracker.Gumps);
            Disposed += (_, _) => _saveButtonState.Dispose();

            Commands = new TabCommandTable(() => listView.Focused);
            Commands.Add(StandardCommands.Save, () => OnClickSave(this, EventArgs.Empty), () => _loaded, saveToolStripButton);
            Commands.Add(StandardCommands.FindName, () => FocusSearchBox(searchByNameToolStripTextBox), null, searchByNameToolStripTextBox);
            Commands.Add(StandardCommands.GoToIndex, () => FocusSearchBox(searchByIdToolStripTextBox), null, searchByIdToolStripTextBox);
            Commands.Add(StandardCommands.FindNext, () => FindNextName(true), HasNameSearchText, findNextToolStripButton);
            Commands.Add(StandardCommands.FindPrevious, () => FindNextName(false), HasNameSearchText);
            Commands.Add(StandardCommands.Export, () => ExportGumpImage(SelectedGumpId, Utils.GetImageFormatFor(_uiMemory.GetExportFormat(_exportFormatKey))),
                HasValidSelection, extractImageToolStripMenuItem);
            Commands.Add(StandardCommands.Remove, () => OnClickRemove(this, EventArgs.Empty), HasValidSelection, removeToolStripMenuItem);
            Commands.Add(StandardCommands.Copy, () => OnClickCopyImage(this, EventArgs.Empty), HasValidSelection, copyImageToolStripMenuItem);
            Commands.Add(StandardCommands.Paste, () => OnClickPasteImage(this, EventArgs.Empty), () => SelectedGumpId >= 0, pasteImageToolStripMenuItem);
        }

        private sealed record GumpEntry(string Name, string[] Tags)
        {
            /// <summary>
            /// The tags as a row shows them, "#a #b".
            /// </summary>
            public string TagLine { get; } = string.Join(" ", Array.ConvertAll(Tags, t => "#" + t));
        }

        // Drawing objects of the rows, made once (the tag font again when the control's font changes).
        private readonly SolidBrush _rowBackgroundBrush = new SolidBrush(SystemColors.Window);
        private Font _tagFont;
        private Font _tagFontSource;
        private Font _measuredFont;
        private float _idTextHeight;

        // The item handed out last by RetrieveVirtualItem; the list asks for the same row many times.
        private int _virtualItemIndex = -1;
        private int _virtualItemId = -1;
        private ListViewItem _virtualItem;

        private bool _loaded;
        private bool _eventsSubscribed;

        // A reload after the client files changed, held while the tab is hidden.
        private readonly DeferredReload _reload;

        // Filters the list once typing in the name box pauses.
        private readonly InputDebouncer _nameFilterDebouncer;

        // Set while Clear All unchecks the tag items, so their CheckedChanged does not repopulate per item.
        private bool _clearingTagFilters;
        private bool _showFreeSlots;
        private Dictionary<int, GumpEntry> _gumpEntries = new();
        private string _activeNameFilter = string.Empty;
        private readonly HashSet<string> _activeTagFilters = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Gump ids currently listed, ascending. The list is virtual, so this is the only place a row's
        /// identity lives - with free slots hidden a row's position is not its id.
        /// </summary>
        private readonly List<int> _ids = new();

        /// <summary>
        /// Row height. A list view has no ItemHeight of its own, so it comes from the image list.
        /// </summary>
        private const int _rowHeight = 75;

        /// <summary>
        /// Row currently selected, or -1. Kept here because <see cref="DrawListViewItemEventArgs.State"/>
        /// does not carry the selection for a virtual owner drawn list view - the item being painted is a
        /// fresh one built in <see cref="ListView_RetrieveVirtualItem"/>, so every row read as selected.
        /// </summary>
        private int _selectedPosition = -1;

        private static readonly string[] _layerTags =
        {
            "",             // 0x00
            "one-hand",     // 0x01
            "two-hand",     // 0x02
            "boots",        // 0x03
            "pants",        // 0x04
            "shirt",        // 0x05
            "helmet",       // 0x06
            "gloves",       // 0x07
            "ring",         // 0x08
            "talisman",     // 0x09
            "gorget",       // 0x0A
            "hair",         // 0x0B
            "waist",        // 0x0C
            "chest-armor",  // 0x0D
            "bracelet",     // 0x0E
            "",             // 0x0F
            "facial-hair",  // 0x10
            "tunic",        // 0x11
            "earring",      // 0x12
            "sleeves",      // 0x13
            "cloak",        // 0x14
            "backpack",     // 0x15
            "robe",         // 0x16
            "skirt",        // 0x17
            "leg-armor",    // 0x18
        };

        /// <summary>
        /// Sets up the virtual list. It replaced a ListBox because the gump id space (0x12000) is larger
        /// than the 16 bit item index a list box exposes through LB_ITEMFROMPOINT and its scroll bar, so
        /// with free slots shown every row above 65535 aliased onto a row near the start of the list.
        /// </summary>
        private void ConfigureListView()
        {
            listView.SmallImageList = new ImageList { ImageSize = new Size(1, _rowHeight) };
            listView.Columns.Add(new ColumnHeader { Width = listView.ClientSize.Width });
            listView.ClientSizeChanged += (_, _) => listView.Columns[0].Width = listView.ClientSize.Width;

            // A row is a 105 pixel thumbnail plus a name and a tag line, so width past that is empty
            // background. Keep the pane where the user put it when the form resizes, and clamp it.
            splitContainer1.FixedPanel = FixedPanel.Panel1;
            splitContainer1.SplitterMoved += (_, _) => ClampListWidth();
            splitContainer1.SizeChanged += (_, _) => ClampListWidth();
            ClampListWidth();
        }

        /// <summary>
        /// Widest the list pane may get, whether by dragging the splitter or by the form growing.
        /// </summary>
        private const int _maxListWidth = 450;

        private void ClampListWidth()
        {
            if (splitContainer1.Width <= 0)
            {
                return;
            }

            int max = Math.Min(_maxListWidth,
                splitContainer1.Width - splitContainer1.Panel2MinSize - splitContainer1.SplitterWidth);

            // Assigning outside the panels' own bounds throws; leave a pane too small to clamp alone.
            if (max < splitContainer1.Panel1MinSize || splitContainer1.SplitterDistance <= max)
            {
                return;
            }

            splitContainer1.SplitterDistance = max;
        }

        /// <summary>Gump id of the selected row, or -1 when nothing is selected.</summary>
        private int SelectedGumpId
        {
            get
            {
                int position = listView.SelectedIndices.Count > 0 ? listView.SelectedIndices[0] : -1;

                return position >= 0 && position < _ids.Count ? _ids[position] : -1;
            }
        }

        private void SelectPosition(int position)
        {
            if (position < 0 || position >= _ids.Count)
            {
                return;
            }

            listView.SelectedIndices.Clear();
            listView.SelectedIndices.Add(position);
            _selectedPosition = position;
            listView.EnsureVisible(position);
        }

        /// <summary>
        /// Adds an id to the listed set, keeping it ascending, and selects it. Does nothing but select
        /// when the id is already listed.
        /// </summary>
        private void InsertId(int id)
        {
            int position = _ids.BinarySearch(id);
            if (position < 0)
            {
                position = ~position;
                _ids.Insert(position, id);
                listView.VirtualListSize = _ids.Count;
            }

            SelectPosition(position);
            listView.Invalidate();
        }

        /// <summary>
        /// Reload when loaded (file changed)
        /// </summary>
        private void Reload()
        {
            if (!_loaded)
            {
                return;
            }

            _loaded = false;
            _status.ClearMessage();
            OnLoad(EventArgs.Empty);
        }

        protected override void OnLoad(EventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            if (_loaded)
            {
                return;
            }

            using (new WaitCursorScope(this))
            {
                _changes.SetLoaded(FileChangeTracker.Gumps, true);
                _showFreeSlots = false;
                showFreeSlotsToolStripMenuItem.Checked = false;

                // The XML first: the list is built once, with the names and tags it may filter by.
                LoadGumpXml();
                PopulateListBox(true);

                // Reload clears _loaded, so a separate flag keeps the handlers from being added twice.
                if (!_eventsSubscribed)
                {
                    // Once, on the first load: the client is only set after construction.
                    if (!Client.Options.CacheData)
                    {
                        preloadToolStripMenuItem.Visible = false;
                    }

                    _events.FilePathChanged += OnFilePathChangeEvent;
                    _events.GumpChanged += OnGumpChangeEvent;
                    _events.PreviewBackgroundColorChanged += OnPreviewBackgroundColorChanged;
                    _eventsSubscribed = true;
                }

                _loaded = true;
            }
        }

        private void PopulateListBox(bool showOnlyValid)
        {
            listView.BeginUpdate();
            listView.SelectedIndices.Clear();
            _selectedPosition = -1;
            _ids.Clear();

            bool hasNameFilter = _activeNameFilter.Length > 0;
            bool hasTagFilter = _activeTagFilters.Count > 0;
            string[] tagFilters = _activeTagFilters.ToArray();

            GumpStore gumps = Client.Gumps;
            int count = gumps.GetCount();
            for (int i = 0; i < count; ++i)
            {
                if (showOnlyValid && !gumps.IsValidIndex(i))
                {
                    continue;
                }

                if (hasNameFilter || hasTagFilter)
                {
                    // Gumps with no XML entry are hidden only while a filter is active.
                    // When all filters are cleared every gump reappears as normal.
                    if (!_gumpEntries.TryGetValue(i, out GumpEntry entry))
                    {
                        continue;
                    }

                    if (hasNameFilter && !entry.Name.ContainsCaseInsensitive(_activeNameFilter))
                    {
                        continue;
                    }

                    // AND logic: gump must carry every checked tag
                    if (hasTagFilter && !HasAllTags(entry.Tags, tagFilters))
                    {
                        continue;
                    }
                }

                _ids.Add(i);
            }

            listView.VirtualListSize = _ids.Count;
            listView.EndUpdate();
            listView.Invalidate();

            SelectPosition(0);
        }

        private static bool HasAllTags(string[] tags, string[] required)
        {
            foreach (string tag in required)
            {
                if (!tags.Contains(tag, StringComparer.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            return true;
        }

        private void LoadGumpXml()
        {
            _gumpEntries.Clear();
            string path = Path.Combine(_paths.AppDataPath, "Gumplist.xml");
            if (!File.Exists(path))
            {
                return;
            }

            try
            {
                var doc = new XmlDocument();
                doc.Load(path);
                XmlElement root = doc["Gumps"];
                if (root == null)
                {
                    return;
                }

                int maxId = Client.Gumps.GetCount();
                foreach (XmlElement elem in root.SelectNodes("Gump"))
                {
                    string idAttr = elem.GetAttribute("id");
                    if (!Utils.ConvertStringToInt(idAttr, out int id, 0, maxId) || id >= maxId)
                    {
                        continue;
                    }

                    string name = elem.GetAttribute("name");
                    string tagsAttr = elem.GetAttribute("tags");
                    string[] tags = string.IsNullOrWhiteSpace(tagsAttr)
                        ? Array.Empty<string>()
                        : tagsAttr.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

                    _gumpEntries[id] = new GumpEntry(name, tags);
                }
            }
            catch
            {
                _gumpEntries.Clear();
            }

            RebuildTagDropdown();
        }

        private void RebuildTagDropdown()
        {
            tagFilterDropDownButton.DropDownItems.Clear();
            _activeTagFilters.Clear();

            var allTags = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (GumpEntry entry in _gumpEntries.Values)
            {
                foreach (string tag in entry.Tags)
                {
                    if (!string.IsNullOrWhiteSpace(tag))
                    {
                        allTags.Add(tag);
                    }
                }
            }

            tagFilterDropDownButton.Enabled = allTags.Count > 0;

            if (allTags.Count == 0)
            {
                return;
            }

            var clearItem = new ToolStripMenuItem("Clear All");
            clearItem.Click += OnClearTagFilters;
            tagFilterDropDownButton.DropDownItems.Add(clearItem);
            tagFilterDropDownButton.DropDownItems.Add(new ToolStripSeparator());

            foreach (string tag in allTags)
            {
                var item = new ToolStripMenuItem(tag) { CheckOnClick = true };
                item.CheckedChanged += OnTagFilterChanged;
                tagFilterDropDownButton.DropDownItems.Add(item);
            }

            // Keep dropdown open while the user checks/unchecks items
            tagFilterDropDownButton.DropDown.Closing -= OnTagDropDownClosing;
            tagFilterDropDownButton.DropDown.Closing += OnTagDropDownClosing;
        }

        private void OnTagDropDownClosing(object sender, ToolStripDropDownClosingEventArgs e)
        {
            if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked)
            {
                e.Cancel = true;
            }
        }

        private void OnClearTagFilters(object sender, EventArgs e)
        {
            _clearingTagFilters = true;
            try
            {
                foreach (ToolStripItem item in tagFilterDropDownButton.DropDownItems)
                {
                    if (item is ToolStripMenuItem mi)
                    {
                        mi.Checked = false;
                    }
                }
            }
            finally
            {
                _clearingTagFilters = false;
            }

            _activeTagFilters.Clear();
            PopulateListBox(!_showFreeSlots);
        }

        private void OnTagFilterChanged(object sender, EventArgs e)
        {
            if (_clearingTagFilters)
            {
                return;
            }

            _activeTagFilters.Clear();
            foreach (ToolStripItem item in tagFilterDropDownButton.DropDownItems)
            {
                if (item is ToolStripMenuItem { Checked: true } mi)
                {
                    _activeTagFilters.Add(mi.Text);
                }
            }

            PopulateListBox(!_showFreeSlots);
        }

        private void OnFilePathChangeEvent()
        {
            _reload.Request();
        }

        private void OnPreviewBackgroundColorChanged()
        {
            pictureBox.BackColor = _settings.PreviewBackgroundColor;
        }

        private void OnGumpChangeEvent(object sender, int index)
        {
            // A pending reload rebuilds the list from the files anyway.
            if (!_loaded || _reload.IsPending)
            {
                return;
            }

            if (ReferenceEquals(sender, this))
            {
                return;
            }

            if (Client.Gumps.IsValidIndex(index))
            {
                InsertId(index);

                return;
            }

            // Gone. With free slots shown the row stays, it just draws as free.
            int position = _ids.BinarySearch(index);
            if (position >= 0 && !_showFreeSlots)
            {
                listView.SelectedIndices.Clear();
                _selectedPosition = -1;
                _ids.RemoveAt(position);
                listView.VirtualListSize = _ids.Count;
            }

            listView.Invalidate();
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

        private void ListView_RetrieveVirtualItem(object sender, RetrieveVirtualItemEventArgs e)
        {
            // Everything visible is painted in ListView_DrawItem; the text is here so the row still has
            // an accessible name and a keyboard type-ahead target.
            if ((uint)e.ItemIndex >= (uint)_ids.Count)
            {
                e.Item = new ListViewItem(string.Empty);
                return;
            }

            int id = _ids[e.ItemIndex];
            if (_virtualItem == null || _virtualItemIndex != e.ItemIndex || _virtualItemId != id)
            {
                _virtualItem = new ListViewItem(id.ToString());
                _virtualItemIndex = e.ItemIndex;
                _virtualItemId = id;
            }

            e.Item = _virtualItem;
        }

        private void ListView_DrawItem(object sender, DrawListViewItemEventArgs e)
        {
            // Hover and scroll repaint rows over their old pixels, so clear the row first or the
            // anti-aliased text is drawn on top of itself.
            _rowBackgroundBrush.Color = listView.BackColor;
            e.Graphics.FillRectangle(_rowBackgroundBrush, e.Bounds);

            // A full repaint draws into the list's 32 bpp buffer (ClearType) and a hover repaint straight onto
            // the window (aliased), so rows changed look on hover. Aliased text renders the same on both.
            e.Graphics.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;

            if ((uint)e.ItemIndex >= (uint)_ids.Count)
            {
                return;
            }

            Brush fontBrush = Brushes.Gray;

            bool isSelected = e.ItemIndex == _selectedPosition;
            int i = _ids[e.ItemIndex];
            bool hasEntry = _gumpEntries.TryGetValue(i, out GumpEntry entry);

            if (Client.Gumps.IsValidIndex(i))
            {
                Bitmap bmp = Client.Gumps.GetGump(i, out bool patched);

                if (bmp != null)
                {
                    int thumbMaxH = e.Bounds.Height - 6;
                    int width = bmp.Width > 100 ? 100 : bmp.Width;
                    int height = bmp.Height > thumbMaxH ? thumbMaxH : bmp.Height;

                    if (isSelected)
                    {
                        e.Graphics.FillRectangle(Brushes.LightSteelBlue, e.Bounds.X, e.Bounds.Y, 105, e.Bounds.Height);
                    }
                    else if (patched)
                    {
                        e.Graphics.FillRectangle(Brushes.LightCoral, e.Bounds.X, e.Bounds.Y, 105, e.Bounds.Height);
                    }
                    e.Graphics.DrawImage(bmp, new Rectangle(e.Bounds.X + 3, e.Bounds.Y + 3, width, height));

                    if (Client.Gumps.IsModified(i))
                    {
                        ModifiedMarker.Draw(e.Graphics, new Rectangle(e.Bounds.X, e.Bounds.Y, 105, e.Bounds.Height));
                    }
                }
                else
                {
                    fontBrush = Brushes.Red;
                }
            }
            else
            {
                if (isSelected)
                {
                    e.Graphics.FillRectangle(Brushes.LightSteelBlue, e.Bounds.X, e.Bounds.Y, 105, e.Bounds.Height);
                }

                fontBrush = Brushes.Red;
            }

            string idText = $"0x{i:X} ({i})";
            float idY = hasEntry
                ? e.Bounds.Y + 4
                : e.Bounds.Y + ((e.Bounds.Height / 2f) - (MeasureIdTextHeight(e.Graphics, idText) / 2f));

            e.Graphics.DrawString(idText, Font, fontBrush, new PointF(105, idY));

            if (hasEntry)
            {
                if (!string.IsNullOrEmpty(entry.Name))
                {
                    e.Graphics.DrawString(entry.Name, Font, fontBrush, new PointF(105, e.Bounds.Y + 22));
                }

                if (entry.Tags.Length > 0)
                {
                    e.Graphics.DrawString(entry.TagLine, GetTagFont(), Brushes.Gray, new PointF(105, e.Bounds.Y + 42));
                }
            }
        }

        /// <summary>
        /// Height of the one line id text in the control's font. Every id text is one line of the same
        /// font, so it is measured once per font.
        /// </summary>
        private float MeasureIdTextHeight(Graphics graphics, string idText)
        {
            if (!ReferenceEquals(_measuredFont, Font))
            {
                _idTextHeight = graphics.MeasureString(idText, Font).Height;
                _measuredFont = Font;
            }

            return _idTextHeight;
        }

        private Font GetTagFont()
        {
            if (_tagFont == null || !ReferenceEquals(_tagFontSource, Font))
            {
                _tagFont?.Dispose();
                _tagFont = new Font(Font.FontFamily, Font.Size - 1f);
                _tagFontSource = Font;
            }

            return _tagFont;
        }

        private void ListView_SelectedIndexChanged(object sender, EventArgs e)
        {
            int previousPosition = _selectedPosition;
            _selectedPosition = listView.SelectedIndices.Count > 0 ? listView.SelectedIndices[0] : -1;
            _status.ClearMessage();

            // Only the rows that lost or gained the selection look different.
            InvalidateRow(previousPosition);
            InvalidateRow(_selectedPosition);

            int i = SelectedGumpId;
            if (i < 0)
            {
                pictureBox.BackgroundImage = null;

                return;
            }

            pictureBox.BackColor = _settings.PreviewBackgroundColor;
            if (Client.Gumps.IsValidIndex(i))
            {
                Bitmap bmp = Client.Gumps.GetGump(i);
                if (bmp != null)
                {
                    pictureBox.BackgroundImage = bmp;
                    IDLabel.Text = $"ID: {TabStatusLine.FormatId(i)}";
                    SizeLabel.Text = $"Size: {bmp.Width},{bmp.Height}";
                }
                else
                {
                    pictureBox.BackgroundImage = null;
                }
            }
            else
            {
                pictureBox.BackgroundImage = null;
            }

            JumpToMaleFemaleInvalidate();
        }

        private void InvalidateRow(int position)
        {
            if (position >= 0 && position < listView.VirtualListSize && listView.IsHandleCreated)
            {
                listView.Invalidate(listView.GetItemRect(position));
            }
        }

        private void JumpToMaleFemaleInvalidate()
        {
            int gumpId = SelectedGumpId;
            if (gumpId < 0)
            {
                return;
            }

            if (gumpId >= 50000)
            {
                if (gumpId >= 60000)
                {
                    jumpToMaleFemale.Text = "Jump to Male";
                    jumpToMaleFemale.Enabled = HasGumpId(gumpId - 10000);
                }
                else
                {
                    jumpToMaleFemale.Text = "Jump to Female";
                    jumpToMaleFemale.Enabled = HasGumpId(gumpId + 10000);
                }
            }
            else
            {
                jumpToMaleFemale.Enabled = false;
                jumpToMaleFemale.Text = "Jump to Male/Female";
            }
        }

        private void ContextMenuStrip_Opening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            copyImageToolStripMenuItem.Enabled = HasValidSelection();
            pasteImageToolStripMenuItem.Enabled = CanPasteImage();
        }

        /// <summary>
        /// True when the selected row is a gump that exists (not a free slot).
        /// </summary>
        private bool HasValidSelection()
        {
            int id = SelectedGumpId;
            return id >= 0 && Client.Gumps.IsValidIndex(id);
        }

        private bool CanPasteImage()
        {
            return SelectedGumpId >= 0 && ImageClipboard.ContainsImage();
        }

        private void OnClickCopyImage(object sender, EventArgs e)
        {
            int id = SelectedGumpId;
            if (id < 0 || !Client.Gumps.IsValidIndex(id))
            {
                return;
            }

            if (!ImageClipboard.TryCopy(Client.Gumps.GetGump(id), out string error))
            {
                MessageBox.Show(error, "Copy Image", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OnClickPasteImage(object sender, EventArgs e)
        {
            int id = SelectedGumpId;
            if (id < 0)
            {
                return;
            }

            using Bitmap pasted = ImageClipboard.TryPaste(out string error);
            if (pasted == null)
            {
                MessageBox.Show(error, "Paste Image", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // Gumps have no fixed size, but the idx packs width and height into one int and the
            // decoder refuses anything past 0xFFFF on either axis.
            if (pasted.Width == 0 || pasted.Height == 0 || pasted.Width > 0xFFFF || pasted.Height > 0xFFFF)
            {
                MessageBox.Show(
                    $"Invalid gump dimensions!\n\n" +
                    $"Clipboard image: {pasted.Width}x{pasted.Height}\n" +
                    $"Gumps may be up to 65535x65535 pixels.\n\n" +
                    "No changes made.",
                    "Invalid Size", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Client.Gumps.ReplaceGump(id, Utils.ToUoBitmap(pasted));
            _events.RaiseGumpChanged(this, id);
            listView.Invalidate();
            ListView_SelectedIndexChanged(this, EventArgs.Empty);
            _changes.SetChanged(FileChangeTracker.Gumps, true);
        }

        // Keys are routed here rather than set as menu ShortcutKeys: a shortcut on a ContextMenuStrip is
        // processed for the whole form, which would swallow Ctrl+C/Ctrl+V in every text box on every tab.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            return Commands.TryRun(keyData) || base.ProcessCmdKey(ref msg, keyData);
        }

        private void OnClickReplace(object sender, EventArgs e)
        {
            if (SelectedGumpId < 0)
            {
                return;
            }

            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Multiselect = false;
                dialog.Title = "Choose image file to replace";
                dialog.CheckFileExists = true;
                dialog.Filter = "Image files (*.tif;*.tiff;*.bmp;*.png)|*.tif;*.tiff;*.bmp;*.png";
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                using (var bmpTemp = new Bitmap(dialog.FileName))
                {
                    Bitmap bitmap = new Bitmap(bmpTemp);

                    if (dialog.FileName.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase))
                    {
                        bitmap = Utils.ConvertBmpAndDispose(bitmap);
                    }

                    int i = SelectedGumpId;

                    Client.Gumps.ReplaceGump(i, bitmap);

                    _events.RaiseGumpChanged(this, i);

                    listView.Invalidate();
                    ListView_SelectedIndexChanged(this, EventArgs.Empty);

                    _changes.SetChanged(FileChangeTracker.Gumps, true);
                }
            }
        }

        private void OnClickReplaceFromFolder(object sender, EventArgs e)
        {
            int selectedId = SelectedGumpId;

            int replaced = ReplaceFromFolderRunner.Run(this, IsIndexValid, ReplaceGumpFromFile, _exportNamePrefix);

            listView.VirtualListSize = _ids.Count;
            listView.Invalidate();

            // Rows added before the selection moved it; select the same gump again and refresh the labels.
            if (selectedId < 0 || !Search(selectedId))
            {
                ListView_SelectedIndexChanged(this, EventArgs.Empty);
            }

            if (replaced > 0)
            {
                _changes.SetChanged(FileChangeTracker.Gumps, true);
            }
        }

        /// <summary>
        /// True for an id inside the gump file's slots; negatives are refused.
        /// </summary>
        private bool IsIndexValid(int index)
        {
            return index >= 0 && index < Client.Gumps.GetCount();
        }

        /// <summary>
        /// Replaces one gump from an image file; throws <see cref="ArgumentException"/> when the size does not fit.
        /// </summary>
        private void ReplaceGumpFromFile(string fileName, int index)
        {
            using (Bitmap bmpTemp = new Bitmap(fileName))
            {
                // The idx packs width and height into one int; the decoder refuses past 0xFFFF on either axis.
                if (bmpTemp.Width == 0 || bmpTemp.Height == 0 || bmpTemp.Width > 0xFFFF || bmpTemp.Height > 0xFFFF)
                {
                    throw new ArgumentException($"{bmpTemp.Width}x{bmpTemp.Height}, gumps may be up to 65535x65535");
                }

                Bitmap bitmap = new Bitmap(bmpTemp);

                if (fileName.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase))
                {
                    bitmap = Utils.ConvertBmpAndDispose(bitmap);
                }

                Client.Gumps.ReplaceGump(index, bitmap);
            }

            _events.RaiseGumpChanged(this, index);

            int position = _ids.BinarySearch(index);
            if (position < 0)
            {
                _ids.Insert(~position, index);
            }
        }

        private async void OnClickSave(object sender, EventArgs e)
        {
            // Nothing unsaved: nothing is written.
            if (_saveButtonState.SkipUnchanged(_status))
            {
                return;
            }

            DialogResult result = MessageBox.Show("Are you sure? Will take a while", "Save", MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (result != DialogResult.Yes)
            {
                return;
            }

            await _saveCommand.RunAsync(this, FileType.GumpartLegacyMul, (path, progress) => Client.Gumps.Save(path, progress), FileChangeTracker.Gumps,
                createProgress: () => new ProgressBarDialog(Client.Gumps.GetCount(), "Save"));
        }

        private void OnClickRemove(object sender, EventArgs e)
        {
            int i = SelectedGumpId;
            if (i < 0)
            {
                return;
            }

            DialogResult result = MessageBox.Show($"Are you sure to remove {i}", "Remove", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (result != DialogResult.Yes)
            {
                return;
            }

            Client.Gumps.RemoveGump(i);
            _events.RaiseGumpChanged(this, i);
            if (!_showFreeSlots)
            {
                int position = _ids.BinarySearch(i);
                if (position >= 0)
                {
                    listView.SelectedIndices.Clear();
                    _selectedPosition = -1;
                    _ids.RemoveAt(position);
                    listView.VirtualListSize = _ids.Count;
                }
            }

            pictureBox.BackgroundImage = null;
            listView.Invalidate();
            _changes.SetChanged(FileChangeTracker.Gumps, true);
        }

        private void OnClickFindFree(object sender, EventArgs e)
        {
            int position = listView.SelectedIndices.Count > 0 ? listView.SelectedIndices[0] : -1;
            if (position < 0)
            {
                return;
            }

            int id = _ids[position] + 1;
            for (int i = position + 1; i < _ids.Count; ++i, ++id)
            {
                // A gap in the listed ids is a free slot when free slots are hidden.
                if (id < _ids[i])
                {
                    SelectPosition(i);
                    break;
                }

                if (!_showFreeSlots)
                {
                    continue;
                }

                if (!Client.Gumps.IsValidIndex(_ids[i]))
                {
                    SelectPosition(i);
                    break;
                }
            }
        }

        private void OnTextChanged_InsertAt(object sender, EventArgs e)
        {
            Color invalidColor = _appSettings.DarkMode ? Color.OrangeRed : Color.Red;
            if (Utils.ConvertStringToInt(InsertText.Text, out int index, 0, Client.Gumps.GetCount() - 1))
            {
                InsertText.ForeColor = Client.Gumps.IsValidIndex(index) ? invalidColor : SystemColors.ControlText;
            }
            else
            {
                InsertText.ForeColor = invalidColor;
            }
        }

        private void OnKeydown_InsertText(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            if (!Utils.ConvertStringToInt(InsertText.Text, out int index, 0, Client.Gumps.GetCount() - 1))
            {
                return;
            }

            if (Client.Gumps.IsValidIndex(index))
            {
                return;
            }

            contextMenuStrip.Close();
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Multiselect = false;
                dialog.Title = $"Choose image file to insert at 0x{index:X}";
                dialog.CheckFileExists = true;
                dialog.Filter = "Image files (*.tif;*.tiff;*.bmp;*.png)|*.tif;*.tiff;*.bmp;*.png";
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                using (var bmpTemp = new Bitmap(dialog.FileName))
                {
                    Bitmap bitmap = new Bitmap(bmpTemp);

                    if (dialog.FileName.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase))
                    {
                        bitmap = Utils.ConvertBmpAndDispose(bitmap);
                    }

                    Client.Gumps.ReplaceGump(index, bitmap);

                    _events.RaiseGumpChanged(this, index);

                    InsertId(index);

                    _changes.SetChanged(FileChangeTracker.Gumps, true);
                }
            }
        }

        private void Extract_Image_ClickBmp(object sender, EventArgs e)
        {
            ExportGumpImageAs(ImageFormat.Bmp);
        }

        private void Extract_Image_ClickTiff(object sender, EventArgs e)
        {
            ExportGumpImageAs(ImageFormat.Tiff);
        }

        private void Extract_Image_ClickJpg(object sender, EventArgs e)
        {
            ExportGumpImageAs(ImageFormat.Jpeg);
        }

        private void Extract_Image_ClickPng(object sender, EventArgs e)
        {
            ExportGumpImageAs(ImageFormat.Png);
        }

        /// <summary>
        /// A format menu item's export: remembers the format for Ctrl+E once the export succeeded.
        /// </summary>
        private void ExportGumpImageAs(ImageFormat imageFormat)
        {
            if (ExportGumpImage(SelectedGumpId, imageFormat))
            {
                _uiMemory.SetExportFormat(_exportFormatKey, Utils.GetFileExtensionFor(imageFormat));
            }
        }

        /// <summary>
        /// Exports one gump to the output folder; false when the id is no gump.
        /// </summary>
        private bool ExportGumpImage(int index, ImageFormat imageFormat)
        {
            // The menu entries reach this with the selected id, which is -1 when nothing is selected.
            if (index < 0 || !Client.Gumps.IsValidIndex(index))
            {
                return false;
            }

            string fileExtension = Utils.GetFileExtensionFor(imageFormat);
            string fileName = Path.Combine(_settings.OutputPath, $"{_exportNamePrefix}{Utils.FormatExportId(index, _appSettings)}.{fileExtension}");

            using (Bitmap bit = new Bitmap(Client.Gumps.GetGump(index)))
            {
                bit.Save(fileName, imageFormat);
            }

            SaveFeedback.Exported(_status, fileName);
            return true;
        }

        private async void OnClick_SaveAllBmp(object sender, EventArgs e)
        {
            await ExportAllGumpsAs(ImageFormat.Bmp);
        }

        private async void OnClick_SaveAllTiff(object sender, EventArgs e)
        {
            await ExportAllGumpsAs(ImageFormat.Tiff);
        }

        private async void OnClick_SaveAllJpg(object sender, EventArgs e)
        {
            await ExportAllGumpsAs(ImageFormat.Jpeg);
        }

        private async void OnClick_SaveAllPng(object sender, EventArgs e)
        {
            await ExportAllGumpsAs(ImageFormat.Png);
        }

        /// <summary>
        /// A format menu item's Export All: remembers the format for Ctrl+E once the export finished.
        /// </summary>
        private async Task ExportAllGumpsAs(ImageFormat imageFormat)
        {
            if (await ExportAllGumps(imageFormat))
            {
                _uiMemory.SetExportFormat(_exportFormatKey, Utils.GetFileExtensionFor(imageFormat));
            }
        }

        /// <summary>
        /// Exports every listed gump to a chosen folder; false when cancelled or failed.
        /// </summary>
        private async Task<bool> ExportAllGumps(ImageFormat imageFormat)
        {
            string fileExtension = Utils.GetFileExtensionFor(imageFormat);

            string folder;
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Select directory";
                dialog.ShowNewFolderButton = true;
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return false;
                }

                folder = dialog.SelectedPath;
            }

            int[] ids = _ids.ToArray();
            int written = 0;
            bool done = await _exportRunner.RunAsync(this, $"Export to {fileExtension}", ids.Length, i =>
            {
                int index = ids[i];
                if (index < 0)
                {
                    return;
                }

                string fileName = Path.Combine(folder, $"{_exportNamePrefix}{Utils.FormatExportId(index, _appSettings)}.{fileExtension}");
                Bitmap gump = Client.Gumps.GetGump(index);
                if (gump is null)
                {
                    return;
                }

                using (Bitmap bit = new Bitmap(gump))
                {
                    bit.Save(fileName, imageFormat);
                }

                Interlocked.Increment(ref written);
            });

            if (done)
            {
                SaveFeedback.Saved(FindForm(), folder, written);
            }

            return done;
        }

        private void OnClickShowFreeSlots(object sender, EventArgs e)
        {
            _showFreeSlots = !_showFreeSlots;
            PopulateListBox(!_showFreeSlots);
        }

        private void OnClickPreLoad(object sender, EventArgs e)
        {
            if (PreLoader.IsBusy)
            {
                return;
            }

            _preloadTotal = Client.Gumps.GetCount();
            _status.ShowProgress(0, _preloadTotal);
            // Saves of the gumps are refused until the workers are done (see PreLoaderCompleted).
            _preloadRead = _saveCommand.BeginBackgroundRead(FileType.GumpartLegacyMul);
            PreLoader.RunWorkerAsync();
        }

        private void PreLoaderDoWork(object sender, DoWorkEventArgs e)
        {
            Client.Gumps.PreloadParallel(0, done => PreLoader.ReportProgress(done));
        }

        private void PreLoaderProgressChanged(object sender, ProgressChangedEventArgs e)
        {
            _status.ShowProgress(e.ProgressPercentage, _preloadTotal);
        }

        private void PreLoaderCompleted(object sender, RunWorkerCompletedEventArgs e)
        {
            _preloadRead?.Dispose();
            _preloadRead = null;
            _status.HideProgress();
        }

        internal void SelectGump(int gumpId)
        {
            if (!_loaded)
            {
                OnLoad(EventArgs.Empty);
            }

            _reload.Flush();

            TabPageNavigator.ActivateOwningTabPage(this);

            Search(gumpId);
        }

        internal bool HasGumpId(int gumpId)
        {
            if (!_loaded)
            {
                OnLoad(EventArgs.Empty);
            }

            _reload.Flush();

            return _ids.BinarySearch(gumpId) >= 0;
        }

        private void JumpToMaleFemale_Click(object sender, EventArgs e)
        {
            int gumpId = SelectedGumpId;
            if (gumpId < 0)
            {
                return;
            }

            gumpId = gumpId < 60000 ? (gumpId % 10000) + 60000 : (gumpId % 10000) + 50000;

            SelectGump(gumpId);
        }

        private bool Search(int graphic)
        {
            if (!_loaded)
            {
                OnLoad(EventArgs.Empty);
            }

            int position = _ids.BinarySearch(graphic);
            if (position < 0)
            {
                return false;
            }

            SelectPosition(position);

            return true;
        }

        private static void FocusSearchBox(ToolStripTextBox box)
        {
            box.Focus();
            box.SelectAll();
        }

        private void SearchByNameToolStripTextBox_TextChanged(object sender, EventArgs e)
        {
            _nameFilterDebouncer.Restart();
        }

        private void SearchByNameToolStripTextBox_KeyUp(object sender, KeyEventArgs e)
        {
            // F3 / Shift+F3 run through the command table; typing goes through TextChanged; Enter applies at once.
            if (e.KeyCode == Keys.Enter)
            {
                _nameFilterDebouncer.Flush();
            }
        }

        private void FilterByNameToolStripButton_CheckedChanged(object sender, EventArgs e)
        {
            _nameFilterDebouncer.Cancel();
            ApplyNameFilter();
        }

        /// <summary>
        /// Runs once typing in the name box pauses (or on Enter): filters the list by the typed name while
        /// the Filter button is checked; unchecked, the list shows every gump.
        /// </summary>
        private void ApplyNameFilter()
        {
            string filter = filterByNameToolStripButton.Checked ? searchByNameToolStripTextBox.Text.Trim() : string.Empty;
            if (filter == _activeNameFilter)
            {
                return;
            }

            _activeNameFilter = filter;
            if (!_loaded)
            {
                return;
            }

            PopulateListBox(!_showFreeSlots);
        }

        private bool HasNameSearchText()
        {
            return searchByNameToolStripTextBox.Text.Trim().Length > 0;
        }

        private void FindNextToolStripButton_Click(object sender, EventArgs e)
        {
            FindNextName(true);
        }

        /// <summary>
        /// F3 / Shift+F3 and the Find next button: selects the next or previous listed gump whose name
        /// matches the name box, wrapping at the ends.
        /// </summary>
        private void FindNextName(bool forward)
        {
            _nameFilterDebouncer.Flush();

            string name = searchByNameToolStripTextBox.Text.Trim();
            if (name.Length == 0 || _ids.Count == 0)
            {
                return;
            }

            int start = _selectedPosition >= 0 && _selectedPosition < _ids.Count
                ? _selectedPosition
                : (forward ? _ids.Count - 1 : 0);
            int step = forward ? 1 : -1;
            for (int n = 1; n <= _ids.Count; ++n)
            {
                int position = ((start + (n * step)) % _ids.Count + _ids.Count) % _ids.Count;
                if (_gumpEntries.TryGetValue(_ids[position], out GumpEntry entry)
                    && entry.Name.ContainsCaseInsensitive(name))
                {
                    SelectPosition(position);
                    return;
                }
            }
        }

        private void InsertStartingFromTb_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            if (!Utils.ConvertStringToInt(InsertStartingFromTb.Text, out int index, 0, Client.Gumps.GetCount()))
            {
                return;
            }

            contextMenuStrip.Close();

            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Multiselect = true;
                dialog.Title = $"Choose image file to insert at 0x{index:X}";
                dialog.CheckFileExists = true;
                dialog.Filter = "Image files (*.tif;*.tiff;*.bmp;*.png)|*.tif;*.tiff;*.bmp;*.png";
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                var fileCount = dialog.FileNames.Length;
                if (CheckForIndexes(index, fileCount))
                {
                    for (int i = 0; i < fileCount; i++)
                    {
                        var currentIdx = index + i;
                        AddSingleGump(dialog.FileNames[i], currentIdx);
                    }

                    Search(index + (fileCount - 1));
                }
            }

            _changes.SetChanged(FileChangeTracker.Gumps, true);
        }

        /// <summary>
        /// Check if all the indexes from baseIndex to baseIndex + count are valid
        /// </summary>
        /// <param name="baseIndex">Starting Index</param>
        /// <param name="count">Number of the indexes to check.</param>
        /// <returns></returns>
        private bool CheckForIndexes(int baseIndex, int count)
        {
            for (int i = baseIndex; i < baseIndex + count; i++)
            {
                if (i >= Client.Gumps.GetCount() || Client.Gumps.IsValidIndex(i))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Adds a single Gump.
        /// </summary>
        /// <param name="fileName">Filename of the gump to add</param>
        /// <param name="index">Index where the gump shall be added.</param>
        private void AddSingleGump(string fileName, int index)
        {
            using (var bmpTemp = new Bitmap(fileName))
            {
                Bitmap bitmap = new Bitmap(bmpTemp);

                if (fileName.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase))
                {
                    bitmap = Utils.ConvertBmpAndDispose(bitmap);
                }

                Client.Gumps.ReplaceGump(index, bitmap);

                _events.RaiseGumpChanged(this, index);

                InsertId(index);
            }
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

        private void SelectEntryByIndexText()
        {
            var max = Client.Gumps.GetCount();
            if (!Utils.ConvertStringToInt(searchByIdToolStripTextBox.Text, out int graphic, 0, max))
            {
                return;
            }

            Search(graphic);
        }

        private void SaveGumpXml()
        {
            string path = Path.Combine(_paths.AppDataPath, "Gumplist.xml");
            try
            {
                var doc = new XmlDocument();
                doc.AppendChild(doc.CreateXmlDeclaration("1.0", "utf-8", null));
                XmlElement root = doc.CreateElement("Gumps");
                doc.AppendChild(root);

                foreach (var kvp in _gumpEntries.OrderBy(k => k.Key))
                {
                    XmlElement elem = doc.CreateElement("Gump");
                    elem.SetAttribute("id", kvp.Key.ToString());
                    elem.SetAttribute("name", kvp.Value.Name);
                    if (kvp.Value.Tags.Length > 0)
                    {
                        elem.SetAttribute("tags", string.Join(",", kvp.Value.Tags));
                    }

                    root.AppendChild(elem);
                }

                doc.Save(path);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Failed to save Gumplist.xml:\n{ex.Message}", "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnClickGenerateFromTileData(object sender, EventArgs e)
        {
            if (Client.TileData.ItemTable == null || Client.TileData.ItemTable.Length == 0)
            {
                MessageBox.Show("TileData is not loaded. Please open the Items or TileData tab first.",
                    "TileData Not Loaded", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // Collect the first item name and layer per animation body ID.
            // Multiple items can share the same animation body, so we keep the first found.
            var animMap = new Dictionary<short, (string Name, byte Layer)>();
            for (int i = 0; i < Client.TileData.ItemTable.Length; i++)
            {
                ItemData item = Client.TileData.ItemTable[i];
                if (!item.Wearable || item.Animation <= 0)
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(item.Name))
                {
                    continue;
                }

                if (!animMap.ContainsKey(item.Animation))
                {
                    animMap[item.Animation] = (item.Name, item.Quality);
                }
            }

            int maxGumpId = Client.Gumps.GetCount();
            int added = 0;

            foreach (var kvp in animMap)
            {
                short animId = kvp.Key;
                string name = kvp.Value.Name;
                byte layer = kvp.Value.Layer;
                string layerTag = layer < _layerTags.Length ? _layerTags[layer] : string.Empty;

                int maleId = animId + 50000;
                if (maleId < maxGumpId && Client.Gumps.IsValidIndex(maleId) && !_gumpEntries.ContainsKey(maleId))
                {
                    string[] tags = BuildEquipTags(layerTag, "male");
                    _gumpEntries[maleId] = new GumpEntry($"[M] {name}", tags);
                    added++;
                }

                int femaleId = animId + 60000;
                if (femaleId < maxGumpId && Client.Gumps.IsValidIndex(femaleId) && !_gumpEntries.ContainsKey(femaleId))
                {
                    string[] tags = BuildEquipTags(layerTag, "female");
                    _gumpEntries[femaleId] = new GumpEntry($"[F] {name}", tags);
                    added++;
                }
            }

            if (added == 0)
            {
                MessageBox.Show("No new entries were generated (all matching gumps already have entries or none found).",
                    "Generate Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            SaveGumpXml();
            PopulateListBox(!_showFreeSlots);
            MessageBox.Show($"Added {added} entries and saved to Gumplist.xml.",
                "Generate Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private static string[] BuildEquipTags(string layerTag, string gender)
        {
            var tags = new List<string> { "equipment", gender };
            if (!string.IsNullOrEmpty(layerTag))
            {
                tags.Add(layerTag);
            }

            return tags.ToArray();
        }
    }
}