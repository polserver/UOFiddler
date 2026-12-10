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
using System.Linq;
using System.Windows.Forms;
using Ultima;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Forms;
using UoFiddler.Controls.Helpers;

namespace UoFiddler.Controls.UserControls
{
    public partial class SkillsControl : UserControl
    {
        private readonly UltimaClient _client;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly AppEvents _events;

        /// <summary>
        /// The client this control reads from.
        /// </summary>
        public UltimaClient Client => _client;

        public SkillsControl(UltimaClient client, ProfileSettings settings, FileChangeTracker changes, AppEvents events)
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
            _source = new BindingSource();
            dataGridView1.CellValidating += OnCellValidating;
        }

        private void OnCellValidating(object sender, DataGridViewCellValidatingEventArgs e)
        {
            // Only typed values; a name loaded with other bytes must not trap the cursor
            if (!dataGridView1.IsCurrentCellInEditMode ||
                dataGridView1.Columns[e.ColumnIndex].DataPropertyName != nameof(SkillInfo.Name))
            {
                return;
            }

            // skills.mul stores names as single bytes; the client has no Unicode for them
            string name = e.FormattedValue as string ?? string.Empty;
            if (name.Any(c => c > 127))
            {
                e.Cancel = true;
                MessageBox.Show("Use ASCII characters only: skills.mul stores names as single bytes.", "Skills",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private bool _loaded;
        private static BindingSource _source;

        /// <summary>
        /// ReLoads if loaded
        /// </summary>
        private void Reload()
        {
            if (_loaded)
            {
                OnLoad(this, EventArgs.Empty);
            }
        }

        private void OnLoad(object sender, EventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            using (new WaitCursorScope(this))
            {
                _changes.SetLoaded(FileChangeTracker.Skills, true);

                _source.DataSource = Client.Skills.SkillEntries;
                dataGridView1.DataSource = _source;
                dataGridView1.Invalidate();

                if (dataGridView1.Columns.Count > 0)
                {
                    dataGridView1.Columns[0].MinimumWidth = 40;
                    dataGridView1.Columns[0].FillWeight = 10.82822F;
                    dataGridView1.Columns[0].ReadOnly = true;
                    dataGridView1.Columns[0].HeaderText = "ID";
                    dataGridView1.Columns[1].MinimumWidth = 60;
                    dataGridView1.Columns[1].FillWeight = 10.80126F;
                    dataGridView1.Columns[1].ReadOnly = false;
                    dataGridView1.Columns[1].HeaderText = "is Action";
                    dataGridView1.Columns[2].FillWeight = 54.86799F;
                    dataGridView1.Columns[2].ReadOnly = false;
                    dataGridView1.Columns[3].Visible = false; // extraFlag
                }

                if (!_loaded)
                {
                    _events.FilePathChanged += OnFilePathChangeEvent;
                    _source.ListChanged += Source_ListChanged;
                }

                _loaded = true;
            }
        }

        private void Source_ListChanged(object sender, System.ComponentModel.ListChangedEventArgs e)
        {
            _changes.SetChanged(FileChangeTracker.Skills, true);
        }

        private void OnFilePathChangeEvent()
        {
            Reload();
        }

        private void OnClickSave(object sender, EventArgs e)
        {
            dataGridView1.CancelEdit();
            string path = _settings.OutputPath;
            Client.Skills.Save(path);
            _changes.SetChanged(FileChangeTracker.Skills, false);

            FileSavedDialog.Show(FindForm(), _settings.OutputPath, "Skills saved successfully.");
        }

        private void OnClickAdd(object sender, EventArgs e)
        {
            dataGridView1.CancelEdit();
            SkillInfo skill = new SkillInfo(Client.Skills.SkillEntries.Count, "new skill", false, 0);
            _source.Add(skill);
            _source.MoveLast();
            dataGridView1.Invalidate();
        }

        private void OnClickDelete(object sender, EventArgs e)
        {
            dataGridView1.CancelEdit();
            if (dataGridView1.SelectedRows.Count <= 0)
            {
                return;
            }

            foreach (SkillInfo skill in Client.Skills.SkillEntries)
            {
                if (skill.Index > dataGridView1.SelectedRows[0].Index)
                {
                    skill.Index--;
                }
            }
            _source.RemoveCurrent();
            dataGridView1.Invalidate();
        }
    }
}
