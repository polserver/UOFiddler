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
using System.Windows.Forms;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Controls.Forms
{
    /// <summary>
    /// The Map tab's Save: one row per map with unsaved statics, each with a Statics and a Map tick. The ticks are
    /// written back to the rows the caller passed in; it reads them after OK.
    /// </summary>
    public partial class MapSaveForm : Form
    {
        private readonly IReadOnlyList<MapSaveRow> _rows;

        public MapSaveForm(IReadOnlyList<MapSaveRow> rows, string outputFolder)
        {
            _rows = rows ?? throw new ArgumentNullException(nameof(rows));

            InitializeComponent();

            Icon = AppIcon.Get();
            OutputTextBox.Text = outputFolder;

            foreach (MapSaveRow row in _rows)
            {
                int index = MapsGrid.Rows.Add(row.Name, row.Statics, row.Map);
                DataGridViewRow gridRow = MapsGrid.Rows[index];
                gridRow.Tag = row;
                if (!row.CanWriteMap)
                {
                    DataGridViewCell mapCell = gridRow.Cells[MapColumn.Index];
                    mapCell.ReadOnly = true;
                    mapCell.ToolTipText = $"No map{row.MapId}.mul or map{row.MapId}LegacyMUL.uop in this client.";
                }
            }

            UpdateChoice();
        }

        // A tick counts at once, not when the cell is left.
        private void OnCurrentCellDirtyStateChanged(object sender, EventArgs e)
        {
            if (MapsGrid.IsCurrentCellDirty && MapsGrid.CurrentCell is DataGridViewCheckBoxCell)
            {
                MapsGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        }

        private void OnCellValueChanged(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || MapsGrid.Rows[e.RowIndex].Tag is not MapSaveRow row)
            {
                return;
            }

            DataGridViewRow gridRow = MapsGrid.Rows[e.RowIndex];
            row.Statics = gridRow.Cells[StaticsColumn.Index].Value is true;
            row.Map = gridRow.Cells[MapColumn.Index].Value is true;
            UpdateChoice();
        }

        private void UpdateChoice()
        {
            SaveDialogButton.Text = MapSavePlan.ConfirmText(_rows);
            SaveDialogButton.Enabled = MapSavePlan.CanConfirm(_rows);

            IReadOnlyList<string> files = MapSavePlan.FileNames(_rows);
            List<string> lines = new List<string>
            {
                files.Count > 0 ? "Writes " + string.Join(", ", files) : "Nothing is ticked."
            };
            lines.AddRange(MapSavePlan.SharedFileConflicts(_rows));
            lines.AddRange(MapSavePlan.Notes(_rows));
            DetailsTextBox.Text = string.Join(Environment.NewLine, lines);
        }
    }
}
