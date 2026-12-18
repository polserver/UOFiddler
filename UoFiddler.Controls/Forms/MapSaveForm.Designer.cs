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

namespace UoFiddler.Controls.Forms
{
    partial class MapSaveForm
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            PromptLabel = new System.Windows.Forms.Label();
            MapsGrid = new System.Windows.Forms.DataGridView();
            NameColumn = new System.Windows.Forms.DataGridViewTextBoxColumn();
            StaticsColumn = new System.Windows.Forms.DataGridViewCheckBoxColumn();
            MapColumn = new System.Windows.Forms.DataGridViewCheckBoxColumn();
            DetailsTextBox = new System.Windows.Forms.TextBox();
            OutputLabel = new System.Windows.Forms.Label();
            OutputTextBox = new System.Windows.Forms.TextBox();
            SaveDialogButton = new System.Windows.Forms.Button();
            CancelDialogButton = new System.Windows.Forms.Button();
            ((System.ComponentModel.ISupportInitialize)MapsGrid).BeginInit();
            SuspendLayout();
            // 
            // PromptLabel
            // 
            PromptLabel.AutoSize = true;
            PromptLabel.Location = new System.Drawing.Point(12, 12);
            PromptLabel.Name = "PromptLabel";
            PromptLabel.Size = new System.Drawing.Size(298, 15);
            PromptLabel.TabIndex = 0;
            PromptLabel.Text = "Choose what to write for each map with unsaved statics.";
            // 
            // MapsGrid
            // 
            MapsGrid.AllowUserToAddRows = false;
            MapsGrid.AllowUserToDeleteRows = false;
            MapsGrid.AllowUserToResizeRows = false;
            MapsGrid.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            MapsGrid.Columns.AddRange(new System.Windows.Forms.DataGridViewColumn[] { NameColumn, StaticsColumn, MapColumn });
            MapsGrid.Location = new System.Drawing.Point(12, 34);
            MapsGrid.MultiSelect = false;
            MapsGrid.Name = "MapsGrid";
            MapsGrid.RowHeadersVisible = false;
            MapsGrid.Size = new System.Drawing.Size(396, 160);
            MapsGrid.TabIndex = 1;
            MapsGrid.CellValueChanged += OnCellValueChanged;
            MapsGrid.CurrentCellDirtyStateChanged += OnCurrentCellDirtyStateChanged;
            // 
            // NameColumn
            // 
            NameColumn.AutoSizeMode = System.Windows.Forms.DataGridViewAutoSizeColumnMode.Fill;
            NameColumn.HeaderText = "Name";
            NameColumn.Name = "NameColumn";
            NameColumn.ReadOnly = true;
            // 
            // StaticsColumn
            // 
            StaticsColumn.HeaderText = "Statics";
            StaticsColumn.Name = "StaticsColumn";
            StaticsColumn.ToolTipText = "Writes staidx and statics with the unsaved changes.";
            StaticsColumn.Width = 70;
            // 
            // MapColumn
            // 
            MapColumn.HeaderText = "Map";
            MapColumn.Name = "MapColumn";
            MapColumn.ToolTipText = "Writes the cleaned copy of the map file that Rewrite Map File writes.";
            MapColumn.Width = 70;
            // 
            // DetailsTextBox
            // 
            DetailsTextBox.Location = new System.Drawing.Point(12, 200);
            DetailsTextBox.Multiline = true;
            DetailsTextBox.Name = "DetailsTextBox";
            DetailsTextBox.ReadOnly = true;
            DetailsTextBox.ScrollBars = System.Windows.Forms.ScrollBars.Vertical;
            DetailsTextBox.Size = new System.Drawing.Size(396, 96);
            DetailsTextBox.TabIndex = 2;
            // 
            // OutputLabel
            // 
            OutputLabel.AutoSize = true;
            OutputLabel.Location = new System.Drawing.Point(12, 304);
            OutputLabel.Name = "OutputLabel";
            OutputLabel.Size = new System.Drawing.Size(84, 15);
            OutputLabel.TabIndex = 3;
            OutputLabel.Text = "Output folder:";
            // 
            // OutputTextBox
            // 
            OutputTextBox.Location = new System.Drawing.Point(12, 322);
            OutputTextBox.Name = "OutputTextBox";
            OutputTextBox.ReadOnly = true;
            OutputTextBox.Size = new System.Drawing.Size(396, 23);
            OutputTextBox.TabIndex = 4;
            // 
            // SaveDialogButton
            // 
            SaveDialogButton.DialogResult = System.Windows.Forms.DialogResult.OK;
            SaveDialogButton.Location = new System.Drawing.Point(197, 358);
            SaveDialogButton.Name = "SaveDialogButton";
            SaveDialogButton.Size = new System.Drawing.Size(130, 25);
            SaveDialogButton.TabIndex = 5;
            SaveDialogButton.Text = "Save Statics";
            SaveDialogButton.UseVisualStyleBackColor = true;
            // 
            // CancelDialogButton
            // 
            CancelDialogButton.DialogResult = System.Windows.Forms.DialogResult.Cancel;
            CancelDialogButton.Location = new System.Drawing.Point(333, 358);
            CancelDialogButton.Name = "CancelDialogButton";
            CancelDialogButton.Size = new System.Drawing.Size(75, 25);
            CancelDialogButton.TabIndex = 6;
            CancelDialogButton.Text = "Cancel";
            CancelDialogButton.UseVisualStyleBackColor = true;
            // 
            // MapSaveForm
            // 
            AcceptButton = SaveDialogButton;
            AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            CancelButton = CancelDialogButton;
            ClientSize = new System.Drawing.Size(420, 395);
            Controls.Add(PromptLabel);
            Controls.Add(MapsGrid);
            Controls.Add(DetailsTextBox);
            Controls.Add(OutputLabel);
            Controls.Add(OutputTextBox);
            Controls.Add(SaveDialogButton);
            Controls.Add(CancelDialogButton);
            FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Name = "MapSaveForm";
            ShowInTaskbar = false;
            StartPosition = System.Windows.Forms.FormStartPosition.CenterParent;
            Text = "Save Map";
            ((System.ComponentModel.ISupportInitialize)MapsGrid).EndInit();
            ResumeLayout(false);
            PerformLayout();
        }

        #endregion

        private System.Windows.Forms.Label PromptLabel;
        private System.Windows.Forms.DataGridView MapsGrid;
        private System.Windows.Forms.DataGridViewTextBoxColumn NameColumn;
        private System.Windows.Forms.DataGridViewCheckBoxColumn StaticsColumn;
        private System.Windows.Forms.DataGridViewCheckBoxColumn MapColumn;
        private System.Windows.Forms.TextBox DetailsTextBox;
        private System.Windows.Forms.Label OutputLabel;
        private System.Windows.Forms.TextBox OutputTextBox;
        private System.Windows.Forms.Button SaveDialogButton;
        private System.Windows.Forms.Button CancelDialogButton;
    }
}
