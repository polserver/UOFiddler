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
using System.Globalization;
using System.IO;
using System.Windows.Forms;
using Ultima;
using Ultima.Text;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Controls.Forms;
using UoFiddler.Controls.Helpers;

namespace UoFiddler.Controls.UserControls
{
    public partial class SpeechControl : UserControl, ITabCommands
    {
        private readonly UltimaClient _client;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;

        /// <summary>
        /// The client this control reads from.
        /// </summary>
        public UltimaClient Client => _client;

        private readonly TabStatusLine _status;
        private readonly SaveButtonState.Binding _saveButtonState;
        private bool _lastSearchWasId;

        public TabCommandTable Commands { get; }

        public bool SavesFiles => true;

        private readonly BindingSource _source;
        private readonly AppEvents _events;
        private SortOrder _sortOrder;
        private int _sortColumn;
        private bool _loaded;

        public SpeechControl(UltimaClient client, ProfileSettings settings, FileChangeTracker changes, AppEvents events)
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
            _reload = new DeferredReload(this, Reload);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            _source = new BindingSource();

            _status = new TabStatusLine(statusStrip1, MessageLabel);
            _saveButtonState = SaveButtonState.Bind(toolStripButton1, _changes, FileChangeTracker.Speech);
            Disposed += (_, _) => _saveButtonState.Dispose();

            Commands = new TabCommandTable(IsEntryListFocused);
            Commands.Add(StandardCommands.Save, () => OnClickSave(this, EventArgs.Empty), () => _loaded, toolStripButton1);
            Commands.Add(StandardCommands.FindName, () => FocusSearchBox(KeyWordEntry), null, KeyWordEntry);
            Commands.Add(StandardCommands.GoToIndex, () => FocusSearchBox(IDEntry), null, IDEntry);
            Commands.Add(StandardCommands.FindNext, FindNext, HasSearchText, FindNextButton);
            Commands.Add(StandardCommands.FindPrevious, FindPrevious, HasSearchText);
            Commands.Add(StandardCommands.Remove, () => OnDeleteEntry(this, EventArgs.Empty), HasSelectedEntry, deleteEntryToolStripMenuItem);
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

        private bool HasSearchText()
        {
            return !string.IsNullOrEmpty(IDEntry.Text) || !string.IsNullOrEmpty(KeyWordEntry.Text);
        }

        private static void FocusSearchBox(ToolStripTextBox box)
        {
            box.Focus();
            box.SelectAll();
        }

        /// <summary>
        /// True when Find next and Find previous work on the ID box: the only box with text, or the one searched last when both have text.
        /// </summary>
        private bool SearchUsesId()
        {
            bool hasId = !string.IsNullOrEmpty(IDEntry.Text);
            bool hasKeyword = !string.IsNullOrEmpty(KeyWordEntry.Text);

            return hasId && (!hasKeyword || _lastSearchWasId);
        }

        private void UpdateStatusLabels()
        {
            IDLabel.Text = dataGridView1.SelectedCells.Count > 0 && dataGridView1.SelectedCells[0].OwningRow.Cells[0].Value is short id
                ? $"ID: {id}"
                : "ID:";
            EntriesLabel.Text = $"Entries: {Client.Speech.Entries.Count}";
        }

        private void OnSelectionChanged(object sender, EventArgs e)
        {
            _status.ClearMessage();
            UpdateStatusLabels();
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

            _changes.SetLoaded(FileChangeTracker.Speech, true);

            _sortOrder = SortOrder.Ascending;
            _sortColumn = 2;
            _source.DataSource = Client.Speech.Entries;

            dataGridView1.DataSource = _source;

            if (dataGridView1.Columns.Count > 0)
            {
                dataGridView1.Columns[0].Width = 60;
            }

            dataGridView1.Invalidate();
            _status.ClearMessage();
            UpdateStatusLabels();

            if (!_loaded)
            {
                _events.FilePathChanged += OnFilePathChangeEvent;
            }

            _loaded = true;
        }

        // A reload after the client files changed, held while the tab is hidden.
        private readonly DeferredReload _reload;

        private void OnFilePathChangeEvent()
        {
            _reload.Request();
        }

        private void OnHeaderClick(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (_sortColumn == e.ColumnIndex)
            {
                _sortOrder = _sortOrder == SortOrder.Ascending
                    ? SortOrder.Descending
                    : SortOrder.Ascending;
            }
            else
            {
                _sortOrder = SortOrder.Ascending;

                if (_sortColumn != 2)
                {
                    dataGridView1.Columns[_sortColumn].HeaderCell.SortGlyphDirection = SortOrder.None;
                }
            }

            dataGridView1.Columns[e.ColumnIndex].HeaderCell.SortGlyphDirection = _sortOrder;

            _sortColumn = e.ColumnIndex;

            switch (e.ColumnIndex)
            {
                case 0:
                    Client.Speech.Entries.Sort(new SpeechIdComparer(_sortOrder == SortOrder.Descending));
                    break;
                case 1:
                    Client.Speech.Entries.Sort(new SpeechKeyWordComparer(_sortOrder == SortOrder.Descending));
                    break;
            }

            dataGridView1.Invalidate();
            UpdateStatusLabels();
        }

        private void OnCellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            Client.Speech.Entries[e.RowIndex].KeyWord ??= string.Empty;

            _changes.SetChanged(FileChangeTracker.Speech, true);
            UpdateStatusLabels();
        }

        private void FindId(int index)
        {
            if (short.TryParse(IDEntry.Text, NumberStyles.Integer, null, out short nr))
            {
                // From the row at index on, wrapping past the last row.
                int count = dataGridView1.Rows.Count;
                for (int step = 0; step < count; ++step)
                {
                    int i = (index + step) % count;
                    if ((short)dataGridView1.Rows[i].Cells[0].Value != nr)
                    {
                        continue;
                    }

                    dataGridView1.Rows[i].Selected = true;
                    dataGridView1.FirstDisplayedScrollingRowIndex = i;
                    return;
                }
            }

            MessageBox.Show("ID not found.", "Goto", MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1);
        }

        private void FindKeyWord(int index)
        {
            string toFind = KeyWordEntry.Text;

            // From the row at index on, wrapping past the last row.
            int count = dataGridView1.Rows.Count;
            for (int step = 0; step < count; ++step)
            {
                int i = (index + step) % count;
                if (!dataGridView1.Rows[i].Cells[1].Value.ToString().Contains(toFind))
                {
                    continue;
                }

                dataGridView1.Rows[i].Selected = true;
                dataGridView1.FirstDisplayedScrollingRowIndex = i;

                return;
            }

            MessageBox.Show("KeyWord not found.", "Entry", MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1);
        }

        private void OnClickFindNext(object sender, EventArgs e)
        {
            FindNext();
        }

        private void FindNext()
        {
            if (SearchUsesId())
            {
                FindNextId();
            }
            else
            {
                FindNextKeyWord();
            }
        }

        private void FindPrevious()
        {
            if (SearchUsesId())
            {
                FindIdPrevious();
            }
            else
            {
                FindKeyWordPrevious();
            }
        }

        private void FindNextId()
        {
            if (dataGridView1.SelectedRows.Count > 0)
            {
                FindId(dataGridView1.SelectedRows[0].Index + 1);
            }
            else
            {
                FindId(0);
            }
        }

        private void FindNextKeyWord()
        {
            if (dataGridView1.SelectedRows.Count > 0)
            {
                FindKeyWord(dataGridView1.SelectedRows[0].Index + 1);
            }
            else
            {
                FindKeyWord(0);
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            return Commands.TryRun(keyData) || base.ProcessCmdKey(ref msg, keyData);
        }

        private void FindIdPrevious()
        {
            if (!short.TryParse(IDEntry.Text, NumberStyles.Integer, null, out short nr))
            {
                MessageBox.Show("ID not found.", "Goto", MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1);
                return;
            }

            // Wraps at the top like Find next wraps at the bottom; with nothing selected it starts at the last row.
            int selectedRow = dataGridView1.SelectedRows.Count > 0 ? dataGridView1.SelectedRows[0].Index : -1;
            int count = dataGridView1.Rows.Count;

            for (int step = 0; step < count; ++step)
            {
                int i = SearchHelper.WrapPosition(selectedRow, step, count, false);
                if ((short)dataGridView1.Rows[i].Cells[0].Value != nr)
                {
                    continue;
                }

                dataGridView1.Rows[i].Selected = true;
                dataGridView1.FirstDisplayedScrollingRowIndex = i;
                return;
            }

            MessageBox.Show("ID not found.", "Goto", MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1);
        }

        private void FindKeyWordPrevious()
        {
            if (string.IsNullOrEmpty(KeyWordEntry.Text))
            {
                return;
            }

            string toFind = KeyWordEntry.Text;

            // Wraps at the top like Find next wraps at the bottom; with nothing selected it starts at the last row.
            int selectedRow = dataGridView1.SelectedRows.Count > 0 ? dataGridView1.SelectedRows[0].Index : -1;
            int count = dataGridView1.Rows.Count;

            for (int step = 0; step < count; ++step)
            {
                int i = SearchHelper.WrapPosition(selectedRow, step, count, false);
                if (!dataGridView1.Rows[i].Cells[1].Value.ToString().Contains(toFind))
                {
                    continue;
                }

                dataGridView1.Rows[i].Selected = true;
                dataGridView1.FirstDisplayedScrollingRowIndex = i;
                return;
            }

            MessageBox.Show("KeyWord not found.", "Entry", MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1);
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
            string fileName = Path.Combine(path, "speech.mul");

            Client.Speech.SaveSpeechList(fileName);

            dataGridView1.Invalidate();

            _changes.SetChanged(FileChangeTracker.Speech, false);

            UpdateStatusLabels();

            SaveFeedback.Saved(this, fileName);
        }

        private void OnAddEntry(object sender, EventArgs e)
        {
            _source.Add(new SpeechEntry(0, "", Client.Speech.Entries.Count));

            dataGridView1.Invalidate();
            dataGridView1.Rows[^1].Selected = true;
            dataGridView1.FirstDisplayedScrollingRowIndex = dataGridView1.Rows.Count - 1;

            _changes.SetChanged(FileChangeTracker.Speech, true);
            UpdateStatusLabels();
        }

        private void OnDeleteEntry(object sender, EventArgs e)
        {
            if (dataGridView1.SelectedCells.Count <= 0)
            {
                return;
            }

            _source.RemoveCurrent();

            dataGridView1.Invalidate();

            _changes.SetChanged(FileChangeTracker.Speech, true);
            UpdateStatusLabels();
        }

        private void OnClickExport(object sender, EventArgs e)
        {
            string path = _settings.OutputPath;
            string fileName = Path.Combine(path, "Speech.csv");

            Client.Speech.ExportToCsv(fileName);

            SaveFeedback.Saved(this, fileName);
        }

        private void OnClickImport(object sender, EventArgs e)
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
                _changes.SetChanged(FileChangeTracker.Speech, true);

                Client.Speech.ImportFromCsv(dialog.FileName);

                _source.DataSource = Client.Speech.Entries;
                dataGridView1.Invalidate();
                UpdateStatusLabels();
            }

            dialog.Dispose();
        }

        // Find next and Find previous follow the box typed in last.
        private void IDEntry_TextChanged(object sender, EventArgs e)
        {
            _lastSearchWasId = true;
        }

        private void KeyWordEntry_TextChanged(object sender, EventArgs e)
        {
            _lastSearchWasId = false;
        }

        private void IDEntry_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            _lastSearchWasId = true;
            FindId(0);
            e.SuppressKeyPress = true;
            e.Handled = true;
        }

        private void KeyWordEntry_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            _lastSearchWasId = false;
            FindKeyWord(0);
            e.SuppressKeyPress = true;
            e.Handled = true;
        }
    }
}
