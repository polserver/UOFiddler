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
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Ultima;
using Ultima.Text;
using Ultima.TileData;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Controls.Forms;
using UoFiddler.Controls.Helpers;

namespace UoFiddler.Controls.UserControls
{
    public partial class ClilocControl : UserControl, ITabCommands
    {
        private readonly UltimaClient _client;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly AppEvents _events;
        private readonly TabStatusLine _status;
        private readonly SaveButtonState.Binding _saveButtonState;

        public TabCommandTable Commands { get; }

        public bool SavesFiles => true;

        /// <summary>
        /// The client this control reads from.
        /// </summary>
        public UltimaClient Client => _client;

        public ClilocControl(UltimaClient client, ProfileSettings settings, FileChangeTracker changes, AppEvents events)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);

            _client = client;
            _settings = settings;
            _changes = changes;
            _events = events;
            InitializeComponent();
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            FindEntry.TextBox.PreviewKeyDown += FindEntry_PreviewKeyDown;

            _reload = new DeferredReload(this, Reload);

            _status = new TabStatusLine(statusStrip1, MessageLabel);
            _saveButtonState = SaveButtonState.Bind(toolStripButton1, _changes, FileChangeTracker.Cliloc);
            Disposed += (_, _) => _saveButtonState.Dispose();

            Commands = new TabCommandTable(IsEntryListFocused);
            Commands.Add(StandardCommands.Save, () => OnClickSave(this, EventArgs.Empty), () => _loaded, toolStripButton1);
            Commands.Add(StandardCommands.FindName, () => FocusSearchBox(FindEntry), null, FindEntry);
            Commands.Add(StandardCommands.GoToIndex, () => FocusSearchBox(GotoEntry), null, GotoEntry);
            Commands.Add(StandardCommands.FindNext, () => FindEntryClick(this, EventArgs.Empty), HasFindText, FindButton);
            Commands.Add(StandardCommands.FindPrevious, FindPreviousEntry, HasFindText);
            Commands.Add(StandardCommands.Remove, () => OnClick_DeleteEntry(this, EventArgs.Empty), HasSelectedEntry, deleteEntryToolStripMenuItem);
            Commands.Add(StandardCommands.PrimaryAction, OpenSelectedEntry, HasSelectedEntry);
        }

        /// <summary>
        /// The grid has the focus and no cell is being edited: the edit box keeps Enter, Delete and the like.
        /// </summary>
        private bool IsEntryListFocused()
        {
            return dataGridView1.Focused && !dataGridView1.IsCurrentCellInEditMode;
        }

        private bool HasSelectedEntry()
        {
            return dataGridView1.SelectedCells.Count > 0;
        }

        private bool HasFindText()
        {
            return !string.IsNullOrEmpty(FindEntry.Text);
        }

        private static void FocusSearchBox(ToolStripTextBox box)
        {
            box.Focus();
            box.SelectAll();
        }

        private void UpdateStatusLabels()
        {
            NumberLabel.Text = dataGridView1.SelectedCells.Count > 0 && dataGridView1.SelectedCells[0].OwningRow.Cells[0].Value is int number
                ? $"Number: {number}"
                : "Number:";
            EntriesLabel.Text = $"Entries: {_cliloc?.Entries.Count ?? 0}";
        }

        private void OnSelectionChanged(object sender, EventArgs e)
        {
            UpdateStatusLabels();
        }

        // A reload after the client files changed, held while the tab is hidden.
        private readonly DeferredReload _reload;

        private readonly BindingSource _source = new BindingSource();
        private StringList _cliloc;
        private int _lang;
        private SortOrder _sortOrder;
        private int _sortColumn;
        private bool _loaded;

        /// <summary>
        /// Sets Language and loads cliloc
        /// </summary>
        private int Lang
        {
            get => _lang;
            set
            {
                _lang = value;
                switch (value)
                {
                    case 0:
                        _cliloc = new StringList(Client.Files, "enu", false);
                        break;
                    case 1:
                        _cliloc = new StringList(Client.Files, "deu", false);
                        break;
                    case 2:
                        TestCustomLang("cliloc.custom1");
                        _cliloc = new StringList(Client.Files, "custom1", false);
                        break;
                    case 3:
                        TestCustomLang("cliloc.custom2");
                        _cliloc = new StringList(Client.Files, "custom2", false);
                        break;
                }

                if (!string.IsNullOrEmpty(_cliloc?.LoadWarning))
                {
                    MessageBox.Show(this, _cliloc.LoadWarning, "Cliloc parsed with warnings",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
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

            OnLoad(this, EventArgs.Empty);
        }

        private void OnLoad(object sender, EventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            using (new WaitCursorScope(this))
            {
                _sortOrder = SortOrder.Ascending;
                _sortColumn = 0;
                LangComboBox.SelectedIndex = 0;
                Lang = 0;
                _cliloc.Entries.Sort(new StringList.NumberComparer(false));
                _source.DataSource = _cliloc.Entries;
                dataGridView1.DataSource = _source;
                if (dataGridView1.Columns.Count > 0)
                {
                    dataGridView1.Columns[0].HeaderCell.SortGlyphDirection = SortOrder.Ascending;
                    dataGridView1.Columns[0].Width = 60;
                    dataGridView1.Columns[1].HeaderCell.SortGlyphDirection = SortOrder.None;
                    dataGridView1.Columns[2].HeaderCell.SortGlyphDirection = SortOrder.None;
                    dataGridView1.Columns[2].Width = 60;
                    dataGridView1.Columns[2].ReadOnly = true;
                }
                dataGridView1.Invalidate();
                UpdateStatusLabels();
                LangComboBox.Items[2] = Client.Files.GetFilePath("cliloc.custom1") != null
                    ? $"Custom 1 ({Path.GetExtension(Client.Files.GetFilePath("cliloc.custom1"))})"
                    : "Custom 1";

                LangComboBox.Items[3] = Client.Files.GetFilePath("cliloc.custom2") != null
                    ? $"Custom 2 ({Path.GetExtension(Client.Files.GetFilePath("cliloc.custom2"))})"
                    : "Custom 2";

                if (!_loaded)
                {
                    _events.FilePathChanged += OnFilePathChangeEvent;
                }

                _loaded = true;
            }
        }

        private void OnFilePathChangeEvent()
        {
            _reload.Request();
        }

        private void TestCustomLang(string what)
        {
            if (Client.Files.GetFilePath(what) != null)
            {
                return;
            }

            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Multiselect = false;
                dialog.Title = "Choose Cliloc file to open";
                dialog.CheckFileExists = true;
                dialog.Filter = "cliloc files (cliloc.*)|cliloc.*";
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                Client.Files.SetMulPath(dialog.FileName, what);
                LangComboBox.BeginUpdate();
                if (what == "cliloc.custom1")
                {
                    LangComboBox.Items[2] = $"Custom 1 ({Path.GetExtension(dialog.FileName)})";
                }
                else
                {
                    LangComboBox.Items[3] = $"Custom 2 ({Path.GetExtension(dialog.FileName)})";
                }

                LangComboBox.EndUpdate();
            }
        }

        private void OnLangChange(object sender, EventArgs e)
        {
            if (LangComboBox.SelectedIndex == Lang)
            {
                return;
            }

            Lang = LangComboBox.SelectedIndex;
            _sortOrder = SortOrder.Ascending;
            _sortColumn = 0;
            _cliloc.Entries.Sort(new StringList.NumberComparer(false));
            _source.DataSource = _cliloc.Entries;

            if (dataGridView1.Columns.Count > 0)
            {
                dataGridView1.Columns[0].HeaderCell.SortGlyphDirection = SortOrder.Ascending;
                dataGridView1.Columns[0].Width = 60;
                dataGridView1.Columns[1].HeaderCell.SortGlyphDirection = SortOrder.None;
                dataGridView1.Columns[2].HeaderCell.SortGlyphDirection = SortOrder.None;
                dataGridView1.Columns[2].Width = 60;
                dataGridView1.Columns[2].ReadOnly = true;
            }

            dataGridView1.Invalidate();
            UpdateStatusLabels();
        }

        private void GotoNr(object sender, EventArgs e)
        {
            if (int.TryParse(GotoEntry.Text, NumberStyles.Integer, null, out int nr))
            {
                // The grid shows the entries in list order, so a row's position is the entry's.
                int count = RowCount;
                for (int i = 0; i < count; ++i)
                {
                    if (_cliloc.Entries[i].Number != nr)
                    {
                        continue;
                    }

                    dataGridView1.Rows[i].Selected = true;
                    dataGridView1.FirstDisplayedScrollingRowIndex = i;
                    return;
                }
            }

            MessageBox.Show(
                "Number not found.",
                "Goto",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error,
                MessageBoxDefaultButton.Button1);
        }

        private void FindEntryClick(object sender, EventArgs e)
        {
            FindNextEntry();
        }

        /// <summary>
        /// Finds the next entry whose text matches, after the selected row (from the first row with none selected),
        /// wrapping at the end.
        /// </summary>
        private void FindNextEntry()
        {
            if (string.IsNullOrEmpty(FindEntry.Text))
            {
                MessageBox.Show("Please provide search text", "Find Entry", MessageBoxButtons.OK, MessageBoxIcon.Error,
                    MessageBoxDefaultButton.Button1);

                return;
            }

            Func<string, SearchResult> searchMethod = SearchHelper.GetSearchMethod(RegexToolStripButton.Checked, FindEntry.Text);

            bool hasErrors = false;

            int count = RowCount;
            int selectedRow = dataGridView1.Rows.GetFirstRow(DataGridViewElementStates.Selected);
            for (int step = 0; step < count; ++step)
            {
                int i = SearchHelper.WrapPosition(selectedRow, step, count, true);
                SearchResult searchResult = searchMethod(_cliloc.Entries[i].Text);
                if (searchResult.HasErrors)
                {
                    hasErrors = true;
                    break;
                }

                if (!searchResult.EntryFound)
                {
                    continue;
                }

                dataGridView1.Rows[i].Selected = true;
                dataGridView1.FirstDisplayedScrollingRowIndex = i;
                return;
            }

            MessageBox.Show(hasErrors ? "Invalid regular expression." : "Entry not found.", "Find Entry",
                MessageBoxButtons.OK, MessageBoxIcon.Error,
                MessageBoxDefaultButton.Button1);
        }

        /// <summary>
        /// Rows the searches walk: the grid's rows, each the entry at the same position of the list it is
        /// bound to. Searching the list saves materializing a grid row per entry.
        /// </summary>
        private int RowCount => _cliloc == null ? 0 : Math.Min(dataGridView1.Rows.Count, _cliloc.Entries.Count);

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            return Commands.TryRun(keyData) || base.ProcessCmdKey(ref msg, keyData);
        }

        private void FindPreviousEntry()
        {
            if (string.IsNullOrEmpty(FindEntry.Text))
            {
                MessageBox.Show("Please provide search text", "Find Entry", MessageBoxButtons.OK, MessageBoxIcon.Error,
                    MessageBoxDefaultButton.Button1);

                return;
            }

            Func<string, SearchResult> searchMethod = SearchHelper.GetSearchMethod(RegexToolStripButton.Checked, FindEntry.Text);

            bool hasErrors = false;

            // Wraps at the top like Find next wraps at the bottom; with nothing selected it starts at the last row.
            int count = RowCount;
            int selectedRow = dataGridView1.Rows.GetFirstRow(DataGridViewElementStates.Selected);
            for (int step = 0; step < count; ++step)
            {
                int i = SearchHelper.WrapPosition(selectedRow, step, count, false);
                SearchResult searchResult = searchMethod(_cliloc.Entries[i].Text);
                if (searchResult.HasErrors)
                {
                    hasErrors = true;
                    break;
                }

                if (!searchResult.EntryFound)
                {
                    continue;
                }

                dataGridView1.ClearSelection();
                dataGridView1.Rows[i].Selected = true;
                dataGridView1.FirstDisplayedScrollingRowIndex = i;
                return;
            }

            MessageBox.Show(hasErrors ? "Invalid regular expression." : "Entry not found.", "Find Entry",
                MessageBoxButtons.OK, MessageBoxIcon.Error,
                MessageBoxDefaultButton.Button1);
        }

        private void OnClickSave(object sender, EventArgs e)
        {
            // Keep a typed cell value; a value that fails validation stops the save
            if (dataGridView1.IsCurrentCellInEditMode && !dataGridView1.EndEdit())
            {
                return;
            }

            // Nothing unsaved: nothing is written.
            if (_saveButtonState.SkipUnchanged(_status))
            {
                return;
            }

            string path = _settings.OutputPath;
            string fileName;

            if (_cliloc.Language == "custom1")
            {
                fileName = Path.Combine(path, $"Cliloc{Path.GetExtension(Client.Files.GetFilePath("cliloc.custom1"))}");
            }
            else
            {
                fileName = _cliloc.Language == "custom2"
                    ? Path.Combine(path, $"Cliloc{Path.GetExtension(Client.Files.GetFilePath("cliloc.custom2"))}")
                    : Path.Combine(path, $"Cliloc.{_cliloc.Language}");
            }

            _cliloc.SaveStringList(fileName);
            dataGridView1.Columns[_sortColumn].HeaderCell.SortGlyphDirection = SortOrder.None;
            dataGridView1.Columns[0].HeaderCell.SortGlyphDirection = SortOrder.Ascending;
            _sortColumn = 0;
            _sortOrder = SortOrder.Ascending;
            dataGridView1.Invalidate();
            UpdateStatusLabels();
            _changes.SetChanged(FileChangeTracker.Cliloc, false);

            SaveFeedback.Saved(this, fileName);
        }

        private void OnCell_dbClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0)
            {
                return;
            }

            OpenEntry(e.RowIndex);
        }

        private void OpenEntry(int rowIndex)
        {
            int cellNr = (int)dataGridView1.Rows[rowIndex].Cells[0].Value;
            string cellText = (string)dataGridView1.Rows[rowIndex].Cells[1].Value;

            new ClilocDetailForm(cellNr, cellText, SaveEntry).Show();
        }

        private void OpenSelectedEntry()
        {
            OpenEntry(dataGridView1.SelectedCells[0].OwningRow.Index);
        }

        private void OnClick_AddEntry(object sender, EventArgs e)
        {
            int? initial = null;
            if (dataGridView1.SelectedCells.Count > 0)
            {
                var cellValue = dataGridView1.SelectedCells[0].OwningRow.Cells[0].Value;
                if (cellValue is int n)
                {
                    initial = GetNextFreeNumber(n);
                }
            }

            initial ??= GetNextFreeNumber(null);

            new ClilocAddForm(IsNumberFree, AddEntry, GetNextFreeNumber, initial).Show();
        }

        private void OnClick_DeleteEntry(object sender, EventArgs e)
        {
            if (dataGridView1.SelectedCells.Count <= 0)
            {
                return;
            }

            _cliloc.Entries.RemoveAt(dataGridView1.SelectedCells[0].OwningRow.Index);
            _source.ResetBindings(false);
            dataGridView1.Invalidate();
            _changes.SetChanged(FileChangeTracker.Cliloc, true);
            UpdateStatusLabels();
        }

        private void OnHeaderClicked(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (_sortColumn == e.ColumnIndex)
            {
                _sortOrder = _sortOrder == SortOrder.Ascending ? SortOrder.Descending : SortOrder.Ascending;
            }
            else
            {
                _sortOrder = SortOrder.Ascending;
                dataGridView1.Columns[_sortColumn].HeaderCell.SortGlyphDirection = SortOrder.None;
            }

            dataGridView1.Columns[e.ColumnIndex].HeaderCell.SortGlyphDirection = _sortOrder;
            _sortColumn = e.ColumnIndex;

            switch (e.ColumnIndex)
            {
                case 0:
                    _cliloc.Entries.Sort(new StringList.NumberComparer(_sortOrder == SortOrder.Descending));
                    break;
                case 1:
                    _cliloc.Entries.Sort(new StringList.TextComparer(_sortOrder == SortOrder.Descending));
                    break;
                default:
                    _cliloc.Entries.Sort(new StringList.FlagComparer(_sortOrder == SortOrder.Descending));
                    break;
            }

            dataGridView1.Invalidate();
            UpdateStatusLabels();
        }

        private void OnCLick_CopyClilocNumber(object sender, EventArgs e)
        {
            if (dataGridView1.SelectedCells.Count > 0)
            {
                Clipboard.SetDataObject(
                    ((int)dataGridView1.SelectedCells[0].OwningRow.Cells[0].Value).ToString(), true);
            }
        }

        private void OnCLick_CopyClilocText(object sender, EventArgs e)
        {
            if (dataGridView1.SelectedCells.Count > 0)
            {
                Clipboard.SetDataObject(
                    (string)dataGridView1.SelectedCells[0].OwningRow.Cells[1].Value, true);
            }
        }

        // A cell edited in the grid (F2) marks the entry modified and the file unsaved, as the detail form does.
        private void OnCellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (_cliloc == null || e.RowIndex < 0 || e.RowIndex >= _cliloc.Entries.Count)
            {
                return;
            }

            _cliloc.Entries[e.RowIndex].Flag = StringEntry.CliLocFlag.Modified;
            _changes.SetChanged(FileChangeTracker.Cliloc, true);
        }

        public void SaveEntry(int number, string text)
        {
            // The detail and add forms may answer after the tab was hidden and its reload held.
            _reload.Flush();

            for (int i = 0; i < _cliloc.Entries.Count; ++i)
            {
                if (_cliloc.Entries[i].Number != number)
                {
                    continue;
                }

                _cliloc.Entries[i].Text = text;
                _cliloc.Entries[i].Flag = StringEntry.CliLocFlag.Modified;

                dataGridView1.Invalidate();
                dataGridView1.Rows[i].Selected = true;
                dataGridView1.FirstDisplayedScrollingRowIndex = i;

                _changes.SetChanged(FileChangeTracker.Cliloc, true);

                return;
            }
        }

        public bool IsNumberFree(int number)
        {
            _reload.Flush();

            foreach (StringEntry entry in _cliloc.Entries)
            {
                if (entry.Number == number)
                {
                    return false;
                }
            }

            return true;
        }

        public int GetNextFreeNumber(int? startFrom)
        {
            _reload.Flush();

            var clilocIds = new System.Collections.Generic.List<int>(_cliloc.Entries.Count);
            clilocIds.AddRange(_cliloc.Entries.Select(entry => entry.Number));
            clilocIds.Sort();

            int candidate = startFrom ?? (clilocIds.Count > 0 ? clilocIds[0] : 0);
            foreach (var id in clilocIds.Where(n => n >= candidate))
            {
                if (id == candidate)
                {
                    candidate++;
                }
                else
                {
                    return candidate;
                }
            }

            return candidate;
        }

        public void AddEntry(int number)
        {
            _reload.Flush();

            int index = 0;

            foreach (StringEntry entry in _cliloc.Entries)
            {
                if (entry.Number > number)
                {
                    _cliloc.Entries.Insert(index, new StringEntry(number, "", StringEntry.CliLocFlag.Custom));

                    _source.ResetBindings(false);
                    dataGridView1.Invalidate();
                    dataGridView1.Rows[index].Selected = true;
                    dataGridView1.FirstDisplayedScrollingRowIndex = index;

                    _changes.SetChanged(FileChangeTracker.Cliloc, true);
                    UpdateStatusLabels();

                    return;
                }

                ++index;
            }

            _cliloc.Entries.Add(new StringEntry(number, "", StringEntry.CliLocFlag.Custom));

            _source.ResetBindings(false);
            dataGridView1.Invalidate();

            int newIndex = _cliloc.Entries.Count - 1;
            if (newIndex >= 0 && newIndex < dataGridView1.Rows.Count)
            {
                dataGridView1.Rows[newIndex].Selected = true;
                dataGridView1.FirstDisplayedScrollingRowIndex = newIndex;
            }

            _changes.SetChanged(FileChangeTracker.Cliloc, true);
            UpdateStatusLabels();
        }

        private static void FindEntry_PreviewKeyDown(object sender, PreviewKeyDownEventArgs e)
        {
            //if (e.KeyData == Keys.Control) || (e.Ke Keys.Alt | Keys.Tab | Keys.a))
            e.IsInputKey = true;
        }

        private void OnClickExportCSV(object sender, EventArgs e)
        {
            string path = _settings.OutputPath;
            string fileName = Path.Combine(path, "CliLoc.csv");

            using (StreamWriter tex = new StreamWriter(new FileStream(fileName, FileMode.Create, FileAccess.ReadWrite)))
            {
                tex.WriteLine("Number;Text;Flag");

                foreach (StringEntry entry in _cliloc.Entries)
                {
                    tex.WriteLine("{0};{1};{2}", entry.Number, entry.Text, entry.Flag);
                }
            }

            SaveFeedback.Saved(this, fileName);
        }

        private void OnClickImportCSV(object sender, EventArgs e)
        {
            OpenFileDialog dialog = new OpenFileDialog
            {
                Multiselect = false,
                Title = "Choose csv file to import",
                CheckFileExists = true,
                Filter = "csv files (*.csv)|*.csv"
            };

            if (dialog.ShowDialog() == DialogResult.OK)
            {
                using (StreamReader sr = new StreamReader(dialog.FileName))
                {
                    int count = 0;

                    while (sr.ReadLine() is { } line)
                    {
                        if ((line = line.Trim()).Length == 0 || line.StartsWith("#"))
                        {
                            continue;
                        }

                        if (line.StartsWith("Number;"))
                        {
                            continue;
                        }

                        try
                        {
                            // Number;Text;Flag - the text itself can contain ';', so it is everything
                            // between the first and the last separator.
                            int first = line.IndexOf(';');
                            int last = line.LastIndexOf(';');
                            if (first < 0 || last <= first)
                            {
                                continue;
                            }

                            int id = int.Parse(line.AsSpan(0, first).Trim());
                            string text = line.Substring(first + 1, last - first - 1).Trim();

                            int index = 0;
                            bool handled = false;
                            foreach (StringEntry entry in _cliloc.Entries)
                            {
                                if (entry.Number == id)
                                {
                                    if (entry.Text != text)
                                    {
                                        entry.Text = text;
                                        entry.Flag = StringEntry.CliLocFlag.Modified;
                                        count++;
                                    }
                                    handled = true;
                                    break;
                                }

                                if (entry.Number > id)
                                {
                                    _cliloc.Entries.Insert(index, new StringEntry(id, text, StringEntry.CliLocFlag.Custom));
                                    count++;
                                    handled = true;
                                    break;
                                }
                                ++index;
                            }

                            if (!handled)
                            {
                                _cliloc.Entries.Add(new StringEntry(id, text, StringEntry.CliLocFlag.Custom));
                                count++;
                            }

                            dataGridView1.Invalidate();
                        }
                        catch
                        {
                            // ignored
                        }
                    }

                    if (count > 0)
                    {
                        _changes.SetChanged(FileChangeTracker.Cliloc, true);
                        _source.ResetBindings(false);
                        dataGridView1.Invalidate();
                        UpdateStatusLabels();
                        MessageBox.Show(this, $"{count} entries changed.", "Import Done", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    else
                    {
                        MessageBox.Show(this, "No entries changed.", "Import Done", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                }
            }
            dialog.Dispose();
        }

        private void TileDataToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Cursor.Current = Cursors.WaitCursor;

            TileDataSyncPreviewForm preview;
            try
            {
                List<TileDataSyncChange> changes = BuildTileDataSyncPlan();

                if (changes.Count == 0)
                {
                    Cursor.Current = Cursors.Default;
                    MessageBox.Show(this, "No differences between TileData and CliLoc — nothing to sync.", "Sync from TileData", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                preview = new TileDataSyncPreviewForm(changes);
            }
            catch
            {
                Cursor.Current = Cursors.Default;
                throw;
            }

            // Cursor stays as WaitCursor across ShowDialog; the form resets it in OnShown.
            using (preview)
            {
                if (preview.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                var accepted = preview.AcceptedChanges;
                if (accepted.Count == 0)
                {
                    MessageBox.Show(this, "No changes were selected — nothing applied.", "Sync from TileData", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                int added, updated, removed;
                using (new WaitCursorScope(this))
                {
                    ApplyTileDataSyncPlan(accepted, out added, out updated, out removed);
                }

                if (added + updated + removed > 0)
                {
                    _changes.SetChanged(FileChangeTracker.Cliloc, true);
                }

                _source.ResetBindings(false);
                dataGridView1.Invalidate();
                UpdateStatusLabels();

                MessageBox.Show(
                    this,
                    $"Sync from TileData applied:\r\n\r\nAdded: {added}\r\nUpdated: {updated}\r\nRemoved: {removed}",
                    "Sync from TileData",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        }

        private List<TileDataSyncChange> BuildTileDataSyncPlan()
        {
            var byId = new System.Collections.Generic.Dictionary<int, StringEntry>(_cliloc.Entries.Count);
            foreach (StringEntry entry in _cliloc.Entries)
            {
                byId[entry.Number] = entry;
            }

            var changes = new List<TileDataSyncChange>();
            for (int index = 0; index < Client.TileData.ItemTable.Length; index++)
            {
                ItemData itemData = Client.TileData.ItemTable[index];
                int id = index + GetCliLocBaseId(index);
                bool exists = byId.TryGetValue(id, out StringEntry existing);

                if (string.IsNullOrWhiteSpace(itemData.Name))
                {
                    if (exists)
                    {
                        changes.Add(new TileDataSyncChange
                        {
                            Kind = TileDataSyncKind.Remove,
                            Number = id,
                            OldText = existing.Text,
                            NewText = string.Empty,
                        });
                    }
                }
                else if (!exists)
                {
                    changes.Add(new TileDataSyncChange
                    {
                        Kind = TileDataSyncKind.Add,
                        Number = id,
                        OldText = string.Empty,
                        NewText = itemData.Name,
                    });
                }
                else if (existing.Text != itemData.Name)
                {
                    changes.Add(new TileDataSyncChange
                    {
                        Kind = TileDataSyncKind.Update,
                        Number = id,
                        OldText = existing.Text,
                        NewText = itemData.Name,
                    });
                }
            }

            return changes;
        }

        private void ApplyTileDataSyncPlan(IReadOnlyList<TileDataSyncChange> changes, out int added, out int updated, out int removed)
        {
            added = updated = removed = 0;

            var byId = new System.Collections.Generic.Dictionary<int, StringEntry>(_cliloc.Entries.Count);
            foreach (StringEntry entry in _cliloc.Entries)
            {
                byId[entry.Number] = entry;
            }

            bool insertedAny = false;

            foreach (var change in changes)
            {
                switch (change.Kind)
                {
                    case TileDataSyncKind.Add:
                        var fresh = new StringEntry(change.Number, change.NewText, StringEntry.CliLocFlag.Modified);
                        _cliloc.Entries.Add(fresh);
                        byId[change.Number] = fresh;
                        insertedAny = true;
                        added++;
                        break;

                    case TileDataSyncKind.Update:
                        if (byId.TryGetValue(change.Number, out StringEntry toUpdate))
                        {
                            toUpdate.Text = change.NewText;
                            toUpdate.Flag = StringEntry.CliLocFlag.Modified;
                            updated++;
                        }
                        break;

                    case TileDataSyncKind.Remove:
                        int idx = _cliloc.Entries.FindIndex(x => x.Number == change.Number);
                        if (idx >= 0)
                        {
                            _cliloc.Entries.RemoveAt(idx);
                            byId.Remove(change.Number);
                            removed++;
                        }
                        break;
                }
            }

            if (insertedAny)
            {
                _cliloc.Entries.Sort(new StringList.NumberComparer(false));
            }
        }

        private static int GetCliLocBaseId(int tileId)
        {
            if (tileId >= 0x4000u)
            {
                if (tileId >= 0x8000u)
                {
                    if (tileId < 0x10000)
                    {
                        return 1084024;
                    }
                }
                else
                {
                    return 1078872;
                }
            }
            else
            {
                return 1020000;
            }

            throw new ArgumentException("Tile id out of range.", nameof(tileId));
        }

        private void GotoEntry_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            GotoNr(sender, e);
            e.SuppressKeyPress = true;
            e.Handled = true;
        }

        private void FindEntry_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            FindNextEntry();
            e.SuppressKeyPress = true;
            e.Handled = true;
        }
    }
}
