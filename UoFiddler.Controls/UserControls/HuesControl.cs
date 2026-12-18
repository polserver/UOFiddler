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
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Windows.Forms.VisualStyles;
using Ultima;
using Ultima.Hues;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Controls.Forms;
using UoFiddler.Controls.Helpers;

namespace UoFiddler.Controls.UserControls
{
    public partial class HuesControl : UserControl, ITabCommands
    {
        private readonly UltimaClient _client;
        private readonly AppPaths _paths;
        private readonly AppSettings _appSettings;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly AppEvents _events;
        private readonly TabStatusLine _status;
        private readonly SaveButtonState.Binding _saveButtonState;

        // The recent row of the hue editors this tab opens, kept while the session lasts.
        private readonly RecentColors _recentColors = new RecentColors();

        /// <summary>
        /// The client this control reads from.
        /// </summary>
        public UltimaClient Client => _client;

        public TabCommandTable Commands { get; }

        public bool SavesFiles => true;

        public HuesControl(UltimaClient client, AppPaths paths, AppSettings appSettings, ProfileSettings settings,
            FileChangeTracker changes, AppEvents events)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(paths);
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);

            _client = client;
            _paths = paths;
            _appSettings = appSettings;
            _settings = settings;
            _changes = changes;
            _events = events;
            InitializeComponent();
            _reload = new DeferredReload(this, Reload);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            Disposed += (_, _) => _colorBrush.Dispose();

            pictureBox.MouseWheel += OnMouseWheel;
            pictureBox.MouseDown += OnMouseDown;

            _nameSearchDebouncer = new InputDebouncer(this, OnNameSearchDebounced);
            HueNameToolStripTextBox.TextChanged += HueNameToolStripTextBox_TextChanged;

            _status = new TabStatusLine(StatusStrip, MessageLabel);
            _saveButtonState = SaveButtonState.Bind(SaveButton, _changes, FileChangeTracker.Hues);
            Disposed += (_, _) => _saveButtonState.Dispose();

            Commands = new TabCommandTable(() => !HuesTopMenuToolStrip.ContainsFocus);
            Commands.Add(StandardCommands.Save, () => OnClickSave(this, EventArgs.Empty), CanSave, SaveButton);
            Commands.Add(StandardCommands.FindName, () => FocusSearchBox(HueNameToolStripTextBox), null, HueNameToolStripTextBox);
            Commands.Add(StandardCommands.GoToIndex, () => FocusSearchBox(HueIndexToolStripTextBox), null, HueIndexToolStripTextBox);
            Commands.Add(StandardCommands.FindNext, () => FindNextName(true), HasNameSearchText, SearchNameToolStripButton);
            Commands.Add(StandardCommands.FindPrevious, () => FindNextName(false), HasNameSearchText);
            Commands.Add(StandardCommands.Export, () => OnExport(this, EventArgs.Empty), HasEditableSelection, exportToolStripMenuItem);
            Commands.Add(StandardCommands.PrimaryAction, OpenHueEditor, HasEditableSelection);
        }

        private const int _itemHeight = 20;

        // Paints every color cell of the rows; its color is set per cell.
        private readonly SolidBrush _colorBrush = new SolidBrush(Color.Black);
        private int _selected;
        private bool _loaded;
        private int _row;
        private int[] _visibleRows = [];
        private string _nameFilter = string.Empty;
        private readonly InputDebouncer _nameSearchDebouncer;

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool HuesEditable { get; set; } = true;

        /// <summary>
        /// Sets Selected Hue
        /// </summary>
        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int Selected
        {
            get => _selected;
            set
            {
                int previous = _selected;
                _selected = value;
                if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
                {
                    return;
                }

                if (!_loaded)
                {
                    return;
                }

                if (previous != value)
                {
                    _status.ClearMessage();
                }

                UpdateStatusLabels();

                if (Client.Hues.List.Length > 0)
                {
                    pictureBox.Invalidate();
                }
            }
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

            _selected = 0;
            _status.ClearMessage();
            OnLoad(this, EventArgs.Empty);
        }

        private void OnLoad(object sender, EventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            _changes.SetLoaded(FileChangeTracker.Hues, true);

            if (!HuesEditable)
            {
                pictureBox.MouseDoubleClick -= OnMouseDoubleClick;
                pictureBox.ContextMenuStrip = new ContextMenuStrip();
                SaveButton.Visible = false;
                MiscToolStripDropDownButton.Visible = false;

                // The hue picker pop-ups show no status line.
                StatusStrip.Visible = false;
            }

            vScrollBar.Minimum = 0;
            vScrollBar.SmallChange = 1;
            vScrollBar.LargeChange = 10;

            RebuildVisibleRows();
            if (!_loaded)
            {
                _events.FilePathChanged += OnFilePathChangeEvent;
                _events.HueChanged += OnHueChangeEvent;

                // The hue pop-ups close before their session ends.
                Disposed += (_, _) =>
                {
                    _events.FilePathChanged -= OnFilePathChangeEvent;
                    _events.HueChanged -= OnHueChangeEvent;
                };
            }
            _loaded = true;
        }

        // A reload after the client files changed, held while the tab is hidden.
        private readonly DeferredReload _reload;

        private void OnFilePathChangeEvent()
        {
            _reload.Request();
        }

        private void OnHueChangeEvent()
        {
            // A renamed hue may enter or leave the filtered list
            if (_nameFilter.Length > 0 && !BuildVisibleRows().AsSpan().SequenceEqual(_visibleRows))
            {
                RebuildVisibleRows();
                return;
            }

            UpdateStatusLabels();
            pictureBox.Invalidate();
        }

        private const int _noSelectionValue = -1;

        private int GetIndex(int y)
        {
            int row = vScrollBar.Value + y;
            return row < _visibleRows.Length ? _visibleRows[row] : _noSelectionValue;
        }

        /// <summary>
        /// Rebuilds the row → hue index map from the name filter, keeps the selection when it is still
        /// visible and scrolls to it.
        /// </summary>
        private void RebuildVisibleRows()
        {
            _visibleRows = BuildVisibleRows();

            vScrollBar.Value = 0;
            vScrollBar.Maximum = _visibleRows.Length;

            int previousSelected = _selected;
            if (_visibleRows.Length == 0)
            {
                // Nothing matches the name filter: don't leave a hidden hue selected
                _selected = _noSelectionValue;
            }
            else if (Array.IndexOf(_visibleRows, _selected) < 0)
            {
                _selected = _visibleRows[0];
            }

            if (_selected != previousSelected)
            {
                _status.ClearMessage();
            }

            UpdateStatusLabels();
            ScrollToHue(_selected);
            pictureBox.Invalidate();
        }

        /// <summary>
        /// Shows the selected hue's index and name on the status line.
        /// </summary>
        private void UpdateStatusLabels()
        {
            if (_selected < 0 || _selected >= Client.Hues.List.Length)
            {
                IndexLabel.Text = "Index:";
                NameLabel.Text = "Name:";
                return;
            }

            Hue hue = Client.Hues.List[_selected];
            IndexLabel.Text = "Index: " + TabStatusLine.FormatId(hue.Index + (IndexOffsetButton.Checked ? 1 : 0));
            NameLabel.Text = "Name: " + hue.Name;
        }

        /// <summary>
        /// The hue indexes the name filter shows, in order.
        /// </summary>
        private int[] BuildVisibleRows()
        {
            System.Collections.Generic.List<int> rows = new System.Collections.Generic.List<int>(Client.Hues.List.Length);
            for (int i = 0; i < Client.Hues.List.Length; ++i)
            {
                if (_nameFilter.Length == 0 || SearchHelper.NameMatches(Client.Hues.List[i].Name, _nameFilter))
                {
                    rows.Add(i);
                }
            }

            return rows.ToArray();
        }

        private void ScrollToHue(int hueIndex)
        {
            int row = Array.IndexOf(_visibleRows, hueIndex);
            if (row < 0)
            {
                return;
            }

            vScrollBar.Value = Math.Min(Math.Max(row - 1, 0), Math.Max(vScrollBar.Maximum, 0));
        }

        /// <summary>
        /// Applies the name box text as a list filter when the Filter button is checked.
        /// </summary>
        private void ApplyNameFilter()
        {
            string filter = FilterByNameToolStripButton.Checked ? HueNameToolStripTextBox.Text.Trim() : string.Empty;
            if (filter == _nameFilter)
            {
                return;
            }

            _nameFilter = filter;
            RebuildVisibleRows();
        }

        private void FilterByNameToolStripButton_CheckedChanged(object sender, EventArgs e)
        {
            _nameSearchDebouncer.Cancel();
            if (_loaded)
            {
                ApplyNameFilter();
            }
        }

        private void HueNameToolStripTextBox_TextChanged(object sender, EventArgs e)
        {
            _nameSearchDebouncer.Restart();
        }

        /// <summary>
        /// Runs once typing in the name box pauses: filters the list when the Filter button is checked,
        /// otherwise selects the first matching hue.
        /// </summary>
        private void OnNameSearchDebounced()
        {
            if (!_loaded)
            {
                return;
            }

            if (FilterByNameToolStripButton.Checked)
            {
                ApplyNameFilter();
                return;
            }

            FindByName(0);
        }

        /// <summary>
        /// Before a find next: a pending filter is applied so the list matches the text,
        /// a pending plain search is dropped so it doesn't move the selection afterwards.
        /// </summary>
        private void SettleNameSearch()
        {
            if (FilterByNameToolStripButton.Checked)
            {
                _nameSearchDebouncer.Flush();
            }
            else
            {
                _nameSearchDebouncer.Cancel();
            }
        }

        private void OnPaint(object sender, PaintEventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            e.Graphics.Clear(Color.White);

            for (int y = 0; y <= _row; ++y)
            {
                int index = GetIndex(y);
                if (index < 0)
                {
                    continue;
                }

                Rectangle rect = new Rectangle(0, y * _itemHeight, 200, _itemHeight);
                e.Graphics.FillRectangle(index == _selected ? SystemBrushes.Highlight : SystemBrushes.Window, rect);

                float size = (float)(pictureBox.Width - 200) / 32;
                Hue hue = Client.Hues.List[index];
                Rectangle stringRect = new Rectangle(3, y * _itemHeight, pictureBox.Width, _itemHeight);

                int hueDisplayIndex = hue.Index + (IndexOffsetButton.Checked ? 1 : 0);

                e.Graphics.DrawString(
                    $"{hueDisplayIndex,-5} {$"(0x{hueDisplayIndex:X})",-7} {hue.Name}", Font, SystemBrushes.ControlText, stringRect);

                for (int i = 0; i < hue.Colors.Length; ++i)
                {
                    Rectangle rectangle = new Rectangle(200 + (int)Math.Round(i * size), y * _itemHeight, (int)Math.Round(size + 1f), _itemHeight);
                    _colorBrush.Color = hue.GetColor(i);
                    e.Graphics.FillRectangle(_colorBrush, rectangle);
                }
            }
        }

        private void OnScroll(object sender, ScrollEventArgs e)
        {
            pictureBox.Invalidate();
        }

        private const int _scrollStep = 4;

        private void OnMouseWheel(object sender, MouseEventArgs e)
        {
            var newValue = e.Delta < 0 ? vScrollBar.Value + _scrollStep : vScrollBar.Value - _scrollStep;

            if (newValue < vScrollBar.Minimum || newValue >= vScrollBar.Maximum)
            {
                return;
            }

            vScrollBar.Value = newValue;

            pictureBox.Invalidate();
        }

        private void OnResize(object sender, EventArgs e)
        {
            _row = pictureBox.Height / _itemHeight;
            if (!_loaded)
            {
                return;
            }

            pictureBox.Invalidate();
        }

        // The picture box cannot take focus; the scroll bar takes it, so Enter reaches the list after a click.
        private void OnMouseDown(object sender, MouseEventArgs e)
        {
            vScrollBar.Focus();
        }

        private void OnMouseClick(object sender, MouseEventArgs e)
        {
            pictureBox.Focus();

            UpdateSelection();
        }

        private void UpdateSelection()
        {
            Point m = pictureBox.PointToClient(MousePosition);

            int index = GetIndex(m.Y / _itemHeight);

            if (index >= 0)
            {
                Selected = index;
            }
        }

        private void OnMouseDoubleClick(object sender, MouseEventArgs e)
        {
            UpdateSelection();
            OpenHueEditor();
        }

        private void OpenHueEditor()
        {
            if (Selected >= 0)
            {
                new HueEditForm(Client, Selected, _paths, _appSettings, _settings, _changes, _events, _recentColors).Show();
            }
        }

        private bool CanSave()
        {
            return _loaded && HuesEditable;
        }

        private bool HasEditableSelection()
        {
            return _loaded && HuesEditable && _selected >= 0;
        }

        private bool HasNameSearchText()
        {
            return !string.IsNullOrEmpty(HueNameToolStripTextBox.Text);
        }

        private static void FocusSearchBox(ToolStripTextBox box)
        {
            box.Focus();
            box.SelectAll();
        }

        private void OnClickSave(object sender, EventArgs e)
        {
            // Nothing unsaved: nothing is written.
            if (_saveButtonState.SkipUnchanged(_status))
            {
                return;
            }

            string path = _settings.OutputPath;
            Client.Hues.Save(path);
            _changes.SetChanged(FileChangeTracker.Hues, false);

            SaveFeedback.Saved(FindForm(), path);
        }

        private void OnTextChangedReplace(object sender, EventArgs e)
        {
            ReplaceText.ForeColor = Utils.ConvertStringToInt(ReplaceText.Text, out _, 1, 3000)
                ? SystemColors.ControlText
                : (_appSettings.DarkMode ? Color.OrangeRed : Color.Red);
        }

        private void OnKeyDownReplace(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter || _selected < 0)
            {
                return;
            }

            if (!Utils.ConvertStringToInt(ReplaceText.Text, out int index, 0, Client.Hues.List.Length - 1))
            {
                return;
            }

            contextMenuStrip1.Close();

            // Copy the values: sharing the source Hue object would tie both slots together.
            Hue source = Client.Hues.List[index];
            Hue target = Client.Hues.List[_selected];
            source.Colors.CopyTo(target.Colors, 0);
            target.Name = source.Name;
            target.TableStart = source.TableStart;
            target.TableEnd = source.TableEnd;

            _events.RaiseHueChanged();
            _changes.SetChanged(FileChangeTracker.Hues, true);
            pictureBox.Invalidate();
        }

        private void OnExport(object sender, EventArgs e)
        {
            if (_selected < 0)
            {
                return;
            }

            string path = _settings.OutputPath;
            string fileName = Path.Combine(path, $"Hue {_selected}.txt");
            Client.Hues.List[_selected].Export(fileName);
            SaveFeedback.Exported(_status, fileName);
        }

        private void OnImport(object sender, EventArgs e)
        {
            if (_selected < 0)
            {
                return;
            }

            using (OpenFileDialog dialog = new OpenFileDialog { Multiselect = false, Title = "Choose txt file to import", CheckFileExists = true, Filter = "txt files (*.txt)|*.txt" })
            {
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                Client.Hues.List[_selected].Import(dialog.FileName);
            }

            _changes.SetChanged(FileChangeTracker.Hues, true);
            _events.RaiseHueChanged();
        }

        /// <summary>
        /// Print a nice border
        /// </summary>
        /// <param name="e"></param>
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            const int borderWidth = 1;

            Color borderColor = VisualStyleInformation.TextControlBorder;

            ControlPaint.DrawBorder(e.Graphics, ClientRectangle, borderColor,
                borderWidth, ButtonBorderStyle.Solid, borderColor, borderWidth,
                ButtonBorderStyle.Solid, borderColor, borderWidth, ButtonBorderStyle.Solid,
                borderColor, borderWidth, ButtonBorderStyle.Solid);
        }

        // Typing selects the hue with that index; keys that do not change the text (Ctrl+G, F3) leave the selection alone.
        private void HueIndexToolStripTextBox_TextChanged(object sender, EventArgs e)
        {
            SelectHueByIndexText();
        }

        // Enter selects the hue again, as it did when every key-up searched.
        private void HueIndexToolStripTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            e.Handled = true;
            e.SuppressKeyPress = true;
            SelectHueByIndexText();
        }

        private void SelectHueByIndexText()
        {
            var maximumIndex = Client.Hues.List.Length;

            if (!Utils.ConvertStringToInt(HueIndexToolStripTextBox.Text, out int indexValue))
            {
                return;
            }

            if (IndexOffsetButton.Checked)
            {
                indexValue--;
            }

            if (indexValue < 0)
            {
                indexValue = 0;
            }

            if (indexValue >= maximumIndex)
            {
                indexValue = maximumIndex - 1;
            }

            if (_nameFilter.Length > 0 && Array.IndexOf(_visibleRows, indexValue) < 0)
            {
                FilterByNameToolStripButton.Checked = false; // raises CheckedChanged → ApplyNameFilter
            }

            Selected = indexValue;
            ScrollToHue(indexValue);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            return Commands.TryRun(keyData) || base.ProcessCmdKey(ref msg, keyData);
        }

        private void SearchNameToolStripButton_Click(object sender, EventArgs e)
        {
            FindNextName(true);
        }

        /// <summary>
        /// F3 / Shift+F3 and the Find next button: the next or previous hue whose name matches the name box.
        /// </summary>
        private void FindNextName(bool forward)
        {
            SettleNameSearch();
            if (forward)
            {
                FindByName(Selected);
            }
            else
            {
                FindPreviousByName(Selected);
            }
        }

        private void HueNameToolStripTextBox_KeyUp(object sender, KeyEventArgs e)
        {
            // Typing is handled by TextChanged through the debouncer; Enter runs it at once
            if (e.KeyCode == Keys.Enter)
            {
                _nameSearchDebouncer.Flush();
            }
        }

        private void FindByName(int startIndex)
        {
            if (HueNameToolStripTextBox.TextBox == null)
            {
                return;
            }

            var search = HueNameToolStripTextBox.TextBox.Text.Trim();

            if (string.IsNullOrEmpty(search))
            {
                return;
            }

            var searchResult = FindByNameInternal(search, startIndex);

            // try from the start
            if (searchResult == null)
            {
                searchResult = FindByNameInternal(search, -1);

                // searching from start failed we can return
                if (searchResult == null)
                {
                    return;
                }
            }

            Selected = searchResult.Index;
            ScrollToHue(searchResult.Index);
        }

        private void FindPreviousByName(int startIndex)
        {
            string search = HueNameToolStripTextBox.Text.Trim();
            if (string.IsNullOrEmpty(search))
            {
                return;
            }

            // The last match before the selection, else wrap to the last match of the list
            Hue searchResult = _visibleRows.Select(i => Client.Hues.List[i]).LastOrDefault(hue =>
                hue.Index < startIndex && SearchHelper.NameMatches(hue.Name, search))
                ?? _visibleRows.Select(i => Client.Hues.List[i]).LastOrDefault(hue => SearchHelper.NameMatches(hue.Name, search));
            if (searchResult == null)
            {
                return;
            }

            Selected = searchResult.Index;
            ScrollToHue(searchResult.Index);
        }

        private Hue FindByNameInternal(string search, int currentIndex)
        {
            return _visibleRows.Select(i => Client.Hues.List[i]).FirstOrDefault(hue =>
                hue.Index > currentIndex && SearchHelper.NameMatches(hue.Name, search));
        }

        private void ExportAllHueNamesListToolStripMenuItem_Click(object sender, EventArgs e)
        {
            string fileName = Path.Combine(_settings.OutputPath, "Hue names list.txt");

            Client.Hues.ExportHueList(fileName);

            SaveFeedback.Saved(FindForm(), fileName);
        }

        private void IndexOffsetButton_CheckedChanged(object sender, EventArgs e)
        {
            if (_loaded)
            {
                UpdateStatusLabels();
            }

            pictureBox.Invalidate();
        }
    }
}
