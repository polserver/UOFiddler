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

namespace UoFiddler.Controls.UserControls
{
    partial class ClilocControl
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

        #region Component Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            components = new System.ComponentModel.Container();
            dataGridView1 = new System.Windows.Forms.DataGridView();
            contextMenuStrip1 = new System.Windows.Forms.ContextMenuStrip(components);
            copyCliLocNumberToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            copyCliLocTextToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            toolStripSeparator3 = new System.Windows.Forms.ToolStripSeparator();
            addEntryToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            deleteEntryToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            statusStrip1 = new System.Windows.Forms.StatusStrip();
            NumberLabel = new System.Windows.Forms.ToolStripStatusLabel();
            EntriesLabel = new System.Windows.Forms.ToolStripStatusLabel();
            MessageLabel = new System.Windows.Forms.ToolStripStatusLabel();
            toolStrip1 = new System.Windows.Forms.ToolStrip();
            LangComboBox = new System.Windows.Forms.ToolStripComboBox();
            toolStripSeparator1 = new System.Windows.Forms.ToolStripSeparator();
            NumberToolStripLabel = new System.Windows.Forms.ToolStripLabel();
            GotoEntry = new System.Windows.Forms.ToolStripTextBox();
            TextToolStripLabel = new System.Windows.Forms.ToolStripLabel();
            FindEntry = new System.Windows.Forms.ToolStripTextBox();
            FindButton = new System.Windows.Forms.ToolStripButton();
            RegexToolStripButton = new System.Windows.Forms.ToolStripButton();
            toolStripSeparator2 = new System.Windows.Forms.ToolStripSeparator();
            toolStripDropDownButton1 = new System.Windows.Forms.ToolStripDropDownButton();
            exportToCsvToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            cSVToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            tileDataToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            toolStripButton1 = new System.Windows.Forms.ToolStripButton();
            ((System.ComponentModel.ISupportInitialize)dataGridView1).BeginInit();
            contextMenuStrip1.SuspendLayout();
            statusStrip1.SuspendLayout();
            toolStrip1.SuspendLayout();
            SuspendLayout();
            // 
            // dataGridView1
            // 
            dataGridView1.AllowUserToResizeRows = false;
            dataGridView1.AutoSizeColumnsMode = System.Windows.Forms.DataGridViewAutoSizeColumnsMode.Fill;
            dataGridView1.ContextMenuStrip = contextMenuStrip1;
            dataGridView1.Dock = System.Windows.Forms.DockStyle.Fill;
            dataGridView1.EditMode = System.Windows.Forms.DataGridViewEditMode.EditOnF2;
            dataGridView1.Location = new System.Drawing.Point(0, 25);
            dataGridView1.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            dataGridView1.MultiSelect = false;
            dataGridView1.Name = "dataGridView1";
            dataGridView1.RowHeadersBorderStyle = System.Windows.Forms.DataGridViewHeaderBorderStyle.Single;
            dataGridView1.RowHeadersVisible = false;
            dataGridView1.RowHeadersWidth = 30;
            dataGridView1.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.FullRowSelect;
            dataGridView1.Size = new System.Drawing.Size(902, 395);
            dataGridView1.TabIndex = 1;
            dataGridView1.CellContentDoubleClick += OnCell_dbClick;
            dataGridView1.CellValueChanged += OnCellValueChanged;
            dataGridView1.ColumnHeaderMouseClick += OnHeaderClicked;
            dataGridView1.SelectionChanged += OnSelectionChanged;
            // 
            // contextMenuStrip1
            // 
            contextMenuStrip1.Items.AddRange(new System.Windows.Forms.ToolStripItem[] { copyCliLocNumberToolStripMenuItem, copyCliLocTextToolStripMenuItem, toolStripSeparator3, addEntryToolStripMenuItem, deleteEntryToolStripMenuItem });
            contextMenuStrip1.Name = "contextMenuStrip1";
            contextMenuStrip1.Size = new System.Drawing.Size(186, 98);
            // 
            // copyCliLocNumberToolStripMenuItem
            // 
            copyCliLocNumberToolStripMenuItem.Name = "copyCliLocNumberToolStripMenuItem";
            copyCliLocNumberToolStripMenuItem.Size = new System.Drawing.Size(185, 22);
            copyCliLocNumberToolStripMenuItem.Text = "Copy CliLoc Number";
            copyCliLocNumberToolStripMenuItem.Click += OnCLick_CopyClilocNumber;
            // 
            // copyCliLocTextToolStripMenuItem
            // 
            copyCliLocTextToolStripMenuItem.Name = "copyCliLocTextToolStripMenuItem";
            copyCliLocTextToolStripMenuItem.Size = new System.Drawing.Size(185, 22);
            copyCliLocTextToolStripMenuItem.Text = "Copy CliLoc Text";
            copyCliLocTextToolStripMenuItem.Click += OnCLick_CopyClilocText;
            // 
            // toolStripSeparator3
            // 
            toolStripSeparator3.Name = "toolStripSeparator3";
            toolStripSeparator3.Size = new System.Drawing.Size(182, 6);
            // 
            // addEntryToolStripMenuItem
            // 
            addEntryToolStripMenuItem.Name = "addEntryToolStripMenuItem";
            addEntryToolStripMenuItem.Size = new System.Drawing.Size(185, 22);
            addEntryToolStripMenuItem.Text = "Add Entry...";
            addEntryToolStripMenuItem.Click += OnClick_AddEntry;
            // 
            // deleteEntryToolStripMenuItem
            // 
            deleteEntryToolStripMenuItem.Name = "deleteEntryToolStripMenuItem";
            deleteEntryToolStripMenuItem.Size = new System.Drawing.Size(185, 22);
            deleteEntryToolStripMenuItem.Text = "Remove";
            deleteEntryToolStripMenuItem.Click += OnClick_DeleteEntry;
            // 
            // statusStrip1
            // 
            statusStrip1.Items.AddRange(new System.Windows.Forms.ToolStripItem[] { NumberLabel, EntriesLabel, MessageLabel });
            statusStrip1.Location = new System.Drawing.Point(0, 420);
            statusStrip1.Name = "statusStrip1";
            statusStrip1.Padding = new System.Windows.Forms.Padding(1, 0, 16, 0);
            statusStrip1.Size = new System.Drawing.Size(902, 22);
            statusStrip1.SizingGrip = false;
            statusStrip1.TabIndex = 3;
            statusStrip1.Text = "statusStrip1";
            // 
            // NumberLabel
            // 
            NumberLabel.AutoSize = false;
            NumberLabel.Name = "NumberLabel";
            NumberLabel.Size = new System.Drawing.Size(130, 17);
            NumberLabel.Text = "Number:";
            NumberLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // EntriesLabel
            // 
            EntriesLabel.AutoSize = false;
            EntriesLabel.Name = "EntriesLabel";
            EntriesLabel.Size = new System.Drawing.Size(130, 17);
            EntriesLabel.Text = "Entries: 0";
            EntriesLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // MessageLabel
            // 
            MessageLabel.Name = "MessageLabel";
            MessageLabel.Size = new System.Drawing.Size(623, 17);
            MessageLabel.Spring = true;
            MessageLabel.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // toolStrip1
            // 
            toolStrip1.GripStyle = System.Windows.Forms.ToolStripGripStyle.Hidden;
            toolStrip1.Items.AddRange(new System.Windows.Forms.ToolStripItem[] { LangComboBox, toolStripSeparator1, NumberToolStripLabel, GotoEntry, TextToolStripLabel, FindEntry, FindButton, RegexToolStripButton, toolStripSeparator2, toolStripDropDownButton1, toolStripButton1 });
            toolStrip1.Location = new System.Drawing.Point(0, 0);
            toolStrip1.Name = "toolStrip1";
            toolStrip1.RenderMode = System.Windows.Forms.ToolStripRenderMode.System;
            toolStrip1.Size = new System.Drawing.Size(902, 25);
            toolStrip1.TabIndex = 2;
            toolStrip1.Text = "toolStrip1";
            // 
            // LangComboBox
            // 
            LangComboBox.Items.AddRange(new object[] { "English", "German", "Custom 1", "Custom 2" });
            LangComboBox.Name = "LangComboBox";
            LangComboBox.Size = new System.Drawing.Size(140, 25);
            LangComboBox.SelectedIndexChanged += OnLangChange;
            // 
            // toolStripSeparator1
            // 
            toolStripSeparator1.Name = "toolStripSeparator1";
            toolStripSeparator1.Size = new System.Drawing.Size(6, 25);
            // 
            // NumberToolStripLabel
            // 
            NumberToolStripLabel.Name = "NumberToolStripLabel";
            NumberToolStripLabel.Size = new System.Drawing.Size(54, 22);
            NumberToolStripLabel.Text = "Number:";
            // 
            // GotoEntry
            // 
            GotoEntry.MaxLength = 10;
            GotoEntry.Name = "GotoEntry";
            GotoEntry.Size = new System.Drawing.Size(116, 25);
            GotoEntry.ToolTipText = "Go to number";
            GotoEntry.KeyDown += GotoEntry_KeyDown;
            // 
            // TextToolStripLabel
            // 
            TextToolStripLabel.Name = "TextToolStripLabel";
            TextToolStripLabel.Size = new System.Drawing.Size(33, 22);
            TextToolStripLabel.Text = "Text:";
            // 
            // FindEntry
            // 
            FindEntry.AcceptsTab = true;
            FindEntry.Name = "FindEntry";
            FindEntry.Size = new System.Drawing.Size(163, 25);
            FindEntry.ToolTipText = "Find by text";
            FindEntry.KeyDown += FindEntry_KeyDown;
            // 
            // FindButton
            // 
            FindButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            FindButton.ImageTransparentColor = System.Drawing.Color.Magenta;
            FindButton.Name = "FindButton";
            FindButton.Size = new System.Drawing.Size(59, 22);
            FindButton.Text = "Find next";
            FindButton.Click += FindEntryClick;
            // 
            // RegexToolStripButton
            // 
            RegexToolStripButton.CheckOnClick = true;
            RegexToolStripButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            RegexToolStripButton.ImageTransparentColor = System.Drawing.Color.Magenta;
            RegexToolStripButton.Name = "RegexToolStripButton";
            RegexToolStripButton.Size = new System.Drawing.Size(129, 22);
            RegexToolStripButton.Text = "Use Regular Expression";
            // 
            // toolStripSeparator2
            // 
            toolStripSeparator2.Name = "toolStripSeparator2";
            toolStripSeparator2.Size = new System.Drawing.Size(6, 25);
            // 
            // toolStripDropDownButton1
            // 
            toolStripDropDownButton1.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            toolStripDropDownButton1.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] { exportToCsvToolStripMenuItem, cSVToolStripMenuItem, tileDataToolStripMenuItem });
            toolStripDropDownButton1.ImageTransparentColor = System.Drawing.Color.Magenta;
            toolStripDropDownButton1.Name = "toolStripDropDownButton1";
            toolStripDropDownButton1.Size = new System.Drawing.Size(45, 22);
            toolStripDropDownButton1.Text = "Misc";
            // 
            // exportToCsvToolStripMenuItem
            // 
            exportToCsvToolStripMenuItem.Name = "exportToCsvToolStripMenuItem";
            exportToCsvToolStripMenuItem.Size = new System.Drawing.Size(190, 22);
            exportToCsvToolStripMenuItem.Text = "Export to CSV";
            exportToCsvToolStripMenuItem.Click += OnClickExportCSV;
            // 
            // cSVToolStripMenuItem
            // 
            cSVToolStripMenuItem.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            cSVToolStripMenuItem.Name = "cSVToolStripMenuItem";
            cSVToolStripMenuItem.Size = new System.Drawing.Size(190, 22);
            cSVToolStripMenuItem.Text = "Import from CSV...";
            cSVToolStripMenuItem.Click += OnClickImportCSV;
            // 
            // tileDataToolStripMenuItem
            // 
            tileDataToolStripMenuItem.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            tileDataToolStripMenuItem.Name = "tileDataToolStripMenuItem";
            tileDataToolStripMenuItem.Size = new System.Drawing.Size(190, 22);
            tileDataToolStripMenuItem.Text = "Import from TileData...";
            tileDataToolStripMenuItem.Click += TileDataToolStripMenuItem_Click;
            // 
            // toolStripButton1
            // 
            toolStripButton1.Alignment = System.Windows.Forms.ToolStripItemAlignment.Right;
            toolStripButton1.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            toolStripButton1.ImageTransparentColor = System.Drawing.Color.Magenta;
            toolStripButton1.Name = "toolStripButton1";
            toolStripButton1.Size = new System.Drawing.Size(35, 22);
            toolStripButton1.Text = "Save";
            toolStripButton1.ToolTipText = "Save";
            toolStripButton1.Click += OnClickSave;
            // 
            // ClilocControl
            // 
            AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            Controls.Add(dataGridView1);
            Controls.Add(statusStrip1);
            Controls.Add(toolStrip1);
            DoubleBuffered = true;
            Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            Name = "ClilocControl";
            Size = new System.Drawing.Size(902, 442);
            Load += OnLoad;
            ((System.ComponentModel.ISupportInitialize)dataGridView1).EndInit();
            contextMenuStrip1.ResumeLayout(false);
            statusStrip1.ResumeLayout(false);
            statusStrip1.PerformLayout();
            toolStrip1.ResumeLayout(false);
            toolStrip1.PerformLayout();
            ResumeLayout(false);
            PerformLayout();

        }

        #endregion

        private System.Windows.Forms.ToolStripMenuItem addEntryToolStripMenuItem;
        private System.Windows.Forms.ContextMenuStrip contextMenuStrip1;
        private System.Windows.Forms.ToolStripMenuItem copyCliLocNumberToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem copyCliLocTextToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem cSVToolStripMenuItem;
        private System.Windows.Forms.DataGridView dataGridView1;
        private System.Windows.Forms.ToolStripMenuItem deleteEntryToolStripMenuItem;
        private System.Windows.Forms.ToolStripStatusLabel EntriesLabel;
        private System.Windows.Forms.ToolStripMenuItem exportToCsvToolStripMenuItem;
        private System.Windows.Forms.ToolStripButton FindButton;
        private System.Windows.Forms.ToolStripTextBox FindEntry;
        private System.Windows.Forms.ToolStripTextBox GotoEntry;
        private System.Windows.Forms.ToolStripComboBox LangComboBox;
        private System.Windows.Forms.ToolStripStatusLabel MessageLabel;
        private System.Windows.Forms.ToolStripLabel NumberToolStripLabel;
        private System.Windows.Forms.ToolStripStatusLabel NumberLabel;
        private System.Windows.Forms.StatusStrip statusStrip1;
        private System.Windows.Forms.ToolStripLabel TextToolStripLabel;
        private System.Windows.Forms.ToolStripMenuItem tileDataToolStripMenuItem;
        private System.Windows.Forms.ToolStrip toolStrip1;
        private System.Windows.Forms.ToolStripButton toolStripButton1;
        private System.Windows.Forms.ToolStripDropDownButton toolStripDropDownButton1;
        private System.Windows.Forms.ToolStripSeparator toolStripSeparator1;
        private System.Windows.Forms.ToolStripSeparator toolStripSeparator2;
        private System.Windows.Forms.ToolStripSeparator toolStripSeparator3;
        private System.Windows.Forms.ToolStripButton RegexToolStripButton;
    }
}
