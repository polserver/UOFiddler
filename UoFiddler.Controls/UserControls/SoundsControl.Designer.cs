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
    partial class SoundsControl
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
            if (disposing)
            {
                components?.Dispose();
                _underlineFont?.Dispose();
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
            listView = new System.Windows.Forms.ListView();
            listViewColumn = new System.Windows.Forms.ColumnHeader();
            cmStripSounds = new System.Windows.Forms.ContextMenuStrip(components);
            playSoundToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            renameToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            tsSeparator1 = new System.Windows.Forms.ToolStripSeparator();
            extractSoundToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            replaceToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            removeSoundToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            tsSeparator2 = new System.Windows.Forms.ToolStripSeparator();
            nextFreeSlotToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            statusStripSounds = new System.Windows.Forms.StatusStrip();
            IDLabel = new System.Windows.Forms.ToolStripStatusLabel();
            NameLabel = new System.Windows.Forms.ToolStripStatusLabel();
            LengthLabel = new System.Windows.Forms.ToolStripStatusLabel();
            playing = new System.Windows.Forms.ToolStripProgressBar();
            MessageLabel = new System.Windows.Forms.ToolStripStatusLabel();
            topToolStrip = new System.Windows.Forms.ToolStrip();
            IndexToolStripLabel = new System.Windows.Forms.ToolStripLabel();
            searchByIdToolStripTextBox = new System.Windows.Forms.ToolStripTextBox();
            NameToolStripLabel = new System.Windows.Forms.ToolStripLabel();
            searchByNameToolStripTextBox = new System.Windows.Forms.ToolStripTextBox();
            findNextToolStripButton = new System.Windows.Forms.ToolStripButton();
            filterByNameToolStripButton = new System.Windows.Forms.ToolStripButton();
            toolStripSeparator1 = new System.Windows.Forms.ToolStripSeparator();
            playToolStripButton = new System.Windows.Forms.ToolStripButton();
            stopToolStripButton = new System.Windows.Forms.ToolStripButton();
            toolStripSeparator2 = new System.Windows.Forms.ToolStripSeparator();
            showFreeSlotsToolStripButton = new System.Windows.Forms.ToolStripButton();
            nameSortToolStripButton = new System.Windows.Forms.ToolStripButton();
            miscToolStripDropDownButton = new System.Windows.Forms.ToolStripDropDownButton();
            exportAllToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            exportSoundListCsvToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            toolStripSeparator3 = new System.Windows.Forms.ToolStripSeparator();
            includeSoundIdToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            saveToolStripButton = new System.Windows.Forms.ToolStripButton();
            cmStripSounds.SuspendLayout();
            statusStripSounds.SuspendLayout();
            topToolStrip.SuspendLayout();
            SuspendLayout();
            // 
            // listView
            //
            listView.ContextMenuStrip = cmStripSounds;
            listView.Dock = System.Windows.Forms.DockStyle.Fill;
            listView.HideSelection = false;
            listView.Location = new System.Drawing.Point(0, 25);
            listView.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            listView.Name = "listView";
            listView.Size = new System.Drawing.Size(851, 652);
            listView.TabIndex = 0;
            listView.View = System.Windows.Forms.View.Details;
            listView.FullRowSelect = true;
            listView.MultiSelect = false;
            listView.HeaderStyle = System.Windows.Forms.ColumnHeaderStyle.None;
            listViewColumn.Text = "Sound";
            listViewColumn.Width = 400;
            listView.Columns.Add(listViewColumn);
            listView.SelectedIndexChanged += AfterSelect;
            listView.MouseDoubleClick += OnDoubleClick;
            // 
            // cmStripSounds
            // 
            cmStripSounds.Items.AddRange(new System.Windows.Forms.ToolStripItem[] { playSoundToolStripMenuItem, renameToolStripMenuItem, tsSeparator1, extractSoundToolStripMenuItem, replaceToolStripMenuItem, removeSoundToolStripMenuItem, tsSeparator2, nextFreeSlotToolStripMenuItem });
            cmStripSounds.Name = "contextMenuStrip1";
            cmStripSounds.Size = new System.Drawing.Size(181, 148);
            // 
            // playSoundToolStripMenuItem
            // 
            playSoundToolStripMenuItem.Enabled = false;
            playSoundToolStripMenuItem.Font = new System.Drawing.Font("Tahoma", 8.25F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point);
            playSoundToolStripMenuItem.Name = "playSoundToolStripMenuItem";
            playSoundToolStripMenuItem.Size = new System.Drawing.Size(180, 22);
            playSoundToolStripMenuItem.Text = "Play";
            playSoundToolStripMenuItem.Click += OnClickPlay;
            // 
            // renameToolStripMenuItem
            // 
            renameToolStripMenuItem.Enabled = false;
            renameToolStripMenuItem.Name = "renameToolStripMenuItem";
            renameToolStripMenuItem.Size = new System.Drawing.Size(180, 22);
            renameToolStripMenuItem.Text = "Rename";
            renameToolStripMenuItem.Click += OnClickRename;
            // 
            // tsSeparator1
            // 
            tsSeparator1.Name = "tsSeparator1";
            tsSeparator1.Size = new System.Drawing.Size(177, 6);
            // 
            // extractSoundToolStripMenuItem
            // 
            extractSoundToolStripMenuItem.Enabled = false;
            extractSoundToolStripMenuItem.Name = "extractSoundToolStripMenuItem";
            extractSoundToolStripMenuItem.Size = new System.Drawing.Size(180, 22);
            extractSoundToolStripMenuItem.Text = "Export Sound";
            extractSoundToolStripMenuItem.Click += OnClickExtract;
            // 
            // replaceToolStripMenuItem
            // 
            replaceToolStripMenuItem.Enabled = false;
            replaceToolStripMenuItem.Name = "replaceToolStripMenuItem";
            replaceToolStripMenuItem.Size = new System.Drawing.Size(180, 22);
            replaceToolStripMenuItem.Text = "Replace...";
            replaceToolStripMenuItem.Click += OnClickReplace;
            // 
            // removeSoundToolStripMenuItem
            // 
            removeSoundToolStripMenuItem.Enabled = false;
            removeSoundToolStripMenuItem.Name = "removeSoundToolStripMenuItem";
            removeSoundToolStripMenuItem.Size = new System.Drawing.Size(180, 22);
            removeSoundToolStripMenuItem.Text = "Remove";
            removeSoundToolStripMenuItem.Click += OnClickRemove;
            // 
            // tsSeparator2
            // 
            tsSeparator2.Name = "tsSeparator2";
            tsSeparator2.Size = new System.Drawing.Size(177, 6);
            // 
            // nextFreeSlotToolStripMenuItem
            // 
            nextFreeSlotToolStripMenuItem.Enabled = false;
            nextFreeSlotToolStripMenuItem.Name = "nextFreeSlotToolStripMenuItem";
            nextFreeSlotToolStripMenuItem.Size = new System.Drawing.Size(180, 22);
            nextFreeSlotToolStripMenuItem.Text = "Find Next Free Slot";
            nextFreeSlotToolStripMenuItem.Click += NextFreeSlotToolStripMenuItem_Click;
            // 
            // statusStripSounds
            // 
            statusStripSounds.Items.AddRange(new System.Windows.Forms.ToolStripItem[] { IDLabel, NameLabel, LengthLabel, playing, MessageLabel });
            statusStripSounds.Location = new System.Drawing.Point(0, 677);
            statusStripSounds.Name = "statusStripSounds";
            statusStripSounds.Padding = new System.Windows.Forms.Padding(1, 0, 16, 0);
            statusStripSounds.Size = new System.Drawing.Size(851, 22);
            statusStripSounds.SizingGrip = false;
            statusStripSounds.TabIndex = 1;
            statusStripSounds.Text = "statusStrip1";
            // 
            // IDLabel
            // 
            IDLabel.AutoSize = false;
            IDLabel.Name = "IDLabel";
            IDLabel.Size = new System.Drawing.Size(130, 17);
            IDLabel.Text = "ID:";
            IDLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // NameLabel
            // 
            NameLabel.AutoSize = false;
            NameLabel.Name = "NameLabel";
            NameLabel.Size = new System.Drawing.Size(250, 17);
            NameLabel.Text = "Name:";
            NameLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // LengthLabel
            // 
            LengthLabel.AutoSize = false;
            LengthLabel.Name = "LengthLabel";
            LengthLabel.Size = new System.Drawing.Size(130, 17);
            LengthLabel.Text = "Length:";
            LengthLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // playing
            // 
            playing.Name = "playing";
            playing.Size = new System.Drawing.Size(117, 16);
            playing.Style = System.Windows.Forms.ProgressBarStyle.Continuous;
            playing.Visible = false;
            // 
            // MessageLabel
            // 
            MessageLabel.Name = "MessageLabel";
            MessageLabel.Size = new System.Drawing.Size(324, 17);
            MessageLabel.Spring = true;
            MessageLabel.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // topToolStrip
            // 
            topToolStrip.GripStyle = System.Windows.Forms.ToolStripGripStyle.Hidden;
            topToolStrip.Items.AddRange(new System.Windows.Forms.ToolStripItem[] { IndexToolStripLabel, searchByIdToolStripTextBox, NameToolStripLabel, searchByNameToolStripTextBox, findNextToolStripButton, filterByNameToolStripButton, toolStripSeparator1, playToolStripButton, stopToolStripButton, toolStripSeparator2, showFreeSlotsToolStripButton, nameSortToolStripButton, miscToolStripDropDownButton, saveToolStripButton });
            topToolStrip.Location = new System.Drawing.Point(0, 0);
            topToolStrip.Name = "topToolStrip";
            topToolStrip.RenderMode = System.Windows.Forms.ToolStripRenderMode.System;
            topToolStrip.Size = new System.Drawing.Size(851, 25);
            topToolStrip.TabIndex = 2;
            topToolStrip.Text = "toolStrip1";
            // 
            // IndexToolStripLabel
            // 
            IndexToolStripLabel.Name = "IndexToolStripLabel";
            IndexToolStripLabel.Size = new System.Drawing.Size(39, 22);
            IndexToolStripLabel.Text = "Index:";
            // 
            // searchByIdToolStripTextBox
            // 
            searchByIdToolStripTextBox.Name = "searchByIdToolStripTextBox";
            searchByIdToolStripTextBox.Size = new System.Drawing.Size(60, 25);
            searchByIdToolStripTextBox.ToolTipText = "Go to index";
            searchByIdToolStripTextBox.KeyDown += SearchByIdToolStripTextBox_KeyDown;
            // 
            // NameToolStripLabel
            // 
            NameToolStripLabel.Name = "NameToolStripLabel";
            NameToolStripLabel.Size = new System.Drawing.Size(42, 22);
            NameToolStripLabel.Text = "Name:";
            // 
            // searchByNameToolStripTextBox
            // 
            searchByNameToolStripTextBox.Name = "searchByNameToolStripTextBox";
            searchByNameToolStripTextBox.Size = new System.Drawing.Size(120, 25);
            searchByNameToolStripTextBox.ToolTipText = "Find by name";
            searchByNameToolStripTextBox.KeyDown += SearchByNameToolStripTextBox_KeyDown;
            searchByNameToolStripTextBox.TextChanged += SearchByNameToolStripTextBox_TextChanged;
            // 
            // findNextToolStripButton
            // 
            findNextToolStripButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            findNextToolStripButton.Name = "findNextToolStripButton";
            findNextToolStripButton.Size = new System.Drawing.Size(60, 22);
            findNextToolStripButton.Text = "Find next";
            findNextToolStripButton.ToolTipText = "Find next";
            findNextToolStripButton.Click += FindNextToolStripButton_Click;
            // 
            // filterByNameToolStripButton
            // 
            filterByNameToolStripButton.CheckOnClick = true;
            filterByNameToolStripButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            filterByNameToolStripButton.Name = "filterByNameToolStripButton";
            filterByNameToolStripButton.Size = new System.Drawing.Size(37, 22);
            filterByNameToolStripButton.Text = "Filter";
            filterByNameToolStripButton.ToolTipText = "Show only sounds whose name contains the name text";
            filterByNameToolStripButton.CheckedChanged += FilterByNameToolStripButton_CheckedChanged;
            // 
            // toolStripSeparator1
            // 
            toolStripSeparator1.Name = "toolStripSeparator1";
            toolStripSeparator1.Size = new System.Drawing.Size(6, 25);
            // 
            // playToolStripButton
            // 
            playToolStripButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            playToolStripButton.Enabled = false;
            playToolStripButton.Name = "playToolStripButton";
            playToolStripButton.Size = new System.Drawing.Size(33, 22);
            playToolStripButton.Text = "Play";
            playToolStripButton.ToolTipText = "Play";
            playToolStripButton.Click += OnClickPlay;
            // 
            // stopToolStripButton
            // 
            stopToolStripButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            stopToolStripButton.Enabled = false;
            stopToolStripButton.Name = "stopToolStripButton";
            stopToolStripButton.Size = new System.Drawing.Size(35, 22);
            stopToolStripButton.Text = "Stop";
            stopToolStripButton.ToolTipText = "Stop";
            stopToolStripButton.Click += OnClickStop;
            // 
            // toolStripSeparator2
            // 
            toolStripSeparator2.Name = "toolStripSeparator2";
            toolStripSeparator2.Size = new System.Drawing.Size(6, 25);
            // 
            // showFreeSlotsToolStripButton
            // 
            showFreeSlotsToolStripButton.CheckOnClick = true;
            showFreeSlotsToolStripButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            showFreeSlotsToolStripButton.Name = "showFreeSlotsToolStripButton";
            showFreeSlotsToolStripButton.Size = new System.Drawing.Size(94, 22);
            showFreeSlotsToolStripButton.Text = "Show Free Slots";
            showFreeSlotsToolStripButton.ToolTipText = "Show Free Slots";
            showFreeSlotsToolStripButton.Click += ShowFreeSlotsClick;
            // 
            // nameSortToolStripButton
            // 
            nameSortToolStripButton.CheckOnClick = true;
            nameSortToolStripButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            nameSortToolStripButton.Name = "nameSortToolStripButton";
            nameSortToolStripButton.Size = new System.Drawing.Size(80, 22);
            nameSortToolStripButton.Text = "Sort by Name";
            nameSortToolStripButton.ToolTipText = "Show the name before the id";
            nameSortToolStripButton.Click += OnChangeSort;
            // 
            // miscToolStripDropDownButton
            // 
            miscToolStripDropDownButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            miscToolStripDropDownButton.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] { exportAllToolStripMenuItem, exportSoundListCsvToolStripMenuItem, toolStripSeparator3, includeSoundIdToolStripMenuItem });
            miscToolStripDropDownButton.ImageTransparentColor = System.Drawing.Color.Magenta;
            miscToolStripDropDownButton.Name = "miscToolStripDropDownButton";
            miscToolStripDropDownButton.Size = new System.Drawing.Size(45, 22);
            miscToolStripDropDownButton.Text = "Misc";
            // 
            // exportAllToolStripMenuItem
            // 
            exportAllToolStripMenuItem.Name = "exportAllToolStripMenuItem";
            exportAllToolStripMenuItem.Size = new System.Drawing.Size(275, 22);
            exportAllToolStripMenuItem.Text = "Export All";
            exportAllToolStripMenuItem.Click += ExportAllSoundsToolStripMenuItem_Click;
            // 
            // exportSoundListCsvToolStripMenuItem
            // 
            exportSoundListCsvToolStripMenuItem.Name = "exportSoundListCsvToolStripMenuItem";
            exportSoundListCsvToolStripMenuItem.Size = new System.Drawing.Size(275, 22);
            exportSoundListCsvToolStripMenuItem.Text = "Export Sound List to CSV";
            exportSoundListCsvToolStripMenuItem.Click += OnClickExportSoundListCsv;
            // 
            // toolStripSeparator3
            // 
            toolStripSeparator3.Name = "toolStripSeparator3";
            toolStripSeparator3.Size = new System.Drawing.Size(272, 6);
            // 
            // includeSoundIdToolStripMenuItem
            // 
            includeSoundIdToolStripMenuItem.CheckOnClick = true;
            includeSoundIdToolStripMenuItem.Name = "includeSoundIdToolStripMenuItem";
            includeSoundIdToolStripMenuItem.Size = new System.Drawing.Size(275, 22);
            includeSoundIdToolStripMenuItem.Text = "Export with Sound ID in File Name";
            // 
            // saveToolStripButton
            // 
            saveToolStripButton.Alignment = System.Windows.Forms.ToolStripItemAlignment.Right;
            saveToolStripButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            saveToolStripButton.Name = "saveToolStripButton";
            saveToolStripButton.Size = new System.Drawing.Size(35, 22);
            saveToolStripButton.Text = "Save";
            saveToolStripButton.ToolTipText = "Save";
            saveToolStripButton.Click += OnClickSave;
            // 
            // SoundsControl
            // 
            AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            Controls.Add(listView);
            Controls.Add(statusStripSounds);
            Controls.Add(topToolStrip);
            DoubleBuffered = true;
            Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            Name = "SoundsControl";
            Size = new System.Drawing.Size(851, 699);
            Load += OnLoad;
            cmStripSounds.ResumeLayout(false);
            statusStripSounds.ResumeLayout(false);
            statusStripSounds.PerformLayout();
            topToolStrip.ResumeLayout(false);
            topToolStrip.PerformLayout();
            ResumeLayout(false);
            PerformLayout();
        }

        #endregion

        private System.Windows.Forms.ContextMenuStrip cmStripSounds;
        private System.Windows.Forms.ToolStripMenuItem extractSoundToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem nextFreeSlotToolStripMenuItem;
        private System.Windows.Forms.ToolStripProgressBar playing;
        private System.Windows.Forms.ToolStripMenuItem playSoundToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem renameToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem removeSoundToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem replaceToolStripMenuItem;
        private System.Windows.Forms.StatusStrip statusStripSounds;
        private System.Windows.Forms.ToolStripStatusLabel IDLabel;
        private System.Windows.Forms.ToolStripStatusLabel NameLabel;
        private System.Windows.Forms.ToolStripStatusLabel LengthLabel;
        private System.Windows.Forms.ToolStripStatusLabel MessageLabel;
        private System.Windows.Forms.ListView listView;
        private System.Windows.Forms.ColumnHeader listViewColumn;
        private System.Windows.Forms.ToolStripSeparator tsSeparator1;
        private System.Windows.Forms.ToolStripSeparator tsSeparator2;
        private System.Windows.Forms.ToolStrip topToolStrip;
        private System.Windows.Forms.ToolStripLabel IndexToolStripLabel;
        private System.Windows.Forms.ToolStripTextBox searchByIdToolStripTextBox;
        private System.Windows.Forms.ToolStripLabel NameToolStripLabel;
        private System.Windows.Forms.ToolStripTextBox searchByNameToolStripTextBox;
        private System.Windows.Forms.ToolStripButton findNextToolStripButton;
        private System.Windows.Forms.ToolStripButton filterByNameToolStripButton;
        private System.Windows.Forms.ToolStripSeparator toolStripSeparator1;
        private System.Windows.Forms.ToolStripButton playToolStripButton;
        private System.Windows.Forms.ToolStripButton stopToolStripButton;
        private System.Windows.Forms.ToolStripSeparator toolStripSeparator2;
        private System.Windows.Forms.ToolStripButton showFreeSlotsToolStripButton;
        private System.Windows.Forms.ToolStripButton nameSortToolStripButton;
        private System.Windows.Forms.ToolStripDropDownButton miscToolStripDropDownButton;
        private System.Windows.Forms.ToolStripMenuItem exportAllToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem exportSoundListCsvToolStripMenuItem;
        private System.Windows.Forms.ToolStripSeparator toolStripSeparator3;
        private System.Windows.Forms.ToolStripMenuItem includeSoundIdToolStripMenuItem;
        private System.Windows.Forms.ToolStripButton saveToolStripButton;
    }
}
