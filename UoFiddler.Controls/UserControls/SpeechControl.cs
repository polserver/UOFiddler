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
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Forms;
using UoFiddler.Controls.Helpers;

namespace UoFiddler.Controls.UserControls
{
    public partial class SpeechControl : UserControl
    {
        private readonly UltimaClient _client;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;

        /// <summary>
        /// The client this control reads from.
        /// </summary>
        public UltimaClient Client => _client;

        private const string _idEntryPlaceholder = "Find ID...";
        private const string _keywordEntryPlaceholder = "KeyWord...";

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

            IDEntry.Text = _idEntryPlaceholder;
            KeyWordEntry.Text = _keywordEntryPlaceholder;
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
        }

        private void OnCellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            Client.Speech.Entries[e.RowIndex].KeyWord ??= string.Empty;

            _changes.SetChanged(FileChangeTracker.Speech, true);
        }

        private void FindId(int index)
        {
            if (short.TryParse(IDEntry.Text, NumberStyles.Integer, null, out short nr))
            {
                for (int i = index; i < dataGridView1.Rows.Count; ++i)
                {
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

            for (int i = index; i < dataGridView1.Rows.Count; ++i)
            {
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

        private void OnClickFindID(object sender, EventArgs e)
        {
            FindId(0);
        }

        private void OnClickNextID(object sender, EventArgs e)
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

        private void OnClickFindKeyWord(object sender, EventArgs e)
        {
            FindKeyWord(0);
        }

        private void OnClickNextKeyWord(object sender, EventArgs e)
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
            if (keyData == Keys.F3 || keyData == (Keys.F3 | Keys.Shift))
            {
                bool isNext = keyData == Keys.F3;

                if (IDEntry.Focused)
                {
                    if (isNext)
                    {
                        OnClickNextID(null, EventArgs.Empty);
                    }
                    else
                    {
                        FindIdPrevious();
                    }
                }
                else
                {
                    if (isNext)
                    {
                        OnClickNextKeyWord(null, EventArgs.Empty);
                    }
                    else
                    {
                        FindKeyWordPrevious();
                    }
                }
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void FindIdPrevious()
        {
            if (!short.TryParse(IDEntry.Text, NumberStyles.Integer, null, out short nr))
            {
                MessageBox.Show("ID not found.", "Goto", MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1);
                return;
            }

            int startRow = dataGridView1.SelectedRows.Count > 0
                ? dataGridView1.SelectedRows[0].Index - 1
                : dataGridView1.Rows.Count - 1;

            if (startRow < 0)
            {
                startRow = dataGridView1.Rows.Count - 1;
            }

            for (int i = startRow; i >= 0; --i)
            {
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
            if (string.IsNullOrEmpty(KeyWordEntry.Text) || KeyWordEntry.Text == _keywordEntryPlaceholder)
            {
                return;
            }

            string toFind = KeyWordEntry.Text;

            int startRow = dataGridView1.SelectedRows.Count > 0
                ? dataGridView1.SelectedRows[0].Index - 1
                : dataGridView1.Rows.Count - 1;

            if (startRow < 0)
            {
                startRow = dataGridView1.Rows.Count - 1;
            }

            for (int i = startRow; i >= 0; --i)
            {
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
            dataGridView1.CancelEdit();

            string path = _settings.OutputPath;
            string fileName = Path.Combine(path, "speech.mul");

            Client.Speech.SaveSpeechList(fileName);

            dataGridView1.Invalidate();

            _changes.SetChanged(FileChangeTracker.Speech, false);

            FileSavedDialog.Show(FindForm(), fileName, "Speech saved successfully.");
        }

        private void OnAddEntry(object sender, EventArgs e)
        {
            _source.Add(new SpeechEntry(0, "", Client.Speech.Entries.Count));

            dataGridView1.Invalidate();
            dataGridView1.Rows[^1].Selected = true;
            dataGridView1.FirstDisplayedScrollingRowIndex = dataGridView1.Rows.Count - 1;

            _changes.SetChanged(FileChangeTracker.Speech, true);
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
        }

        private void OnClickExport(object sender, EventArgs e)
        {
            string path = _settings.OutputPath;
            string fileName = Path.Combine(path, "Speech.csv");

            Client.Speech.ExportToCsv(fileName);

            FileSavedDialog.Show(FindForm(), fileName, "Speech saved successfully.");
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
            }

            dialog.Dispose();
        }

        private void IDEntry_Enter(object sender, EventArgs e)
        {
            if (IDEntry.Text == _idEntryPlaceholder)
            {
                IDEntry.Text = string.Empty;
            }
        }

        private void KeyWordEntry_Enter(object sender, EventArgs e)
        {
            if (KeyWordEntry.Text == _keywordEntryPlaceholder)
            {
                KeyWordEntry.Text = string.Empty;
            }
        }
    }
}
