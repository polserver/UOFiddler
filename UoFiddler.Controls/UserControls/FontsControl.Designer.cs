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
    partial class FontsControl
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
            this.components = new System.ComponentModel.Container();
            this.contextMenuStrip1 = new System.Windows.Forms.ContextMenuStrip(this.components);
            this.writeTextToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.toolStripSeparator1 = new System.Windows.Forms.ToolStripSeparator();
            this.setOffsetsToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.exportCharacterToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.importCharacterToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.FontsToolStrip = new System.Windows.Forms.ToolStrip();
            this.SaveButton = new System.Windows.Forms.ToolStripButton();
            this.splitContainer1 = new System.Windows.Forms.SplitContainer();
            this.splitContainer2 = new System.Windows.Forms.SplitContainer();
            this.treeView = new System.Windows.Forms.TreeView();
            this.LoadUnicodeFontsCheckBox = new System.Windows.Forms.CheckBox();
            this.FontsTileView = new UoFiddler.Controls.UserControls.TileView.TileViewControl();
            this.statusStrip1 = new System.Windows.Forms.StatusStrip();
            this.CharacterLabel = new System.Windows.Forms.ToolStripStatusLabel();
            this.OffsetsLabel = new System.Windows.Forms.ToolStripStatusLabel();
            this.MessageLabel = new System.Windows.Forms.ToolStripStatusLabel();
            this.contextMenuStrip1.SuspendLayout();
            this.FontsToolStrip.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.splitContainer1)).BeginInit();
            this.splitContainer1.Panel1.SuspendLayout();
            this.splitContainer1.Panel2.SuspendLayout();
            this.splitContainer1.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.splitContainer2)).BeginInit();
            this.splitContainer2.Panel1.SuspendLayout();
            this.splitContainer2.Panel2.SuspendLayout();
            this.splitContainer2.SuspendLayout();
            this.statusStrip1.SuspendLayout();
            this.SuspendLayout();
            // 
            // contextMenuStrip1
            // 
            this.contextMenuStrip1.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.writeTextToolStripMenuItem,
            this.toolStripSeparator1,
            this.setOffsetsToolStripMenuItem,
            this.exportCharacterToolStripMenuItem,
            this.importCharacterToolStripMenuItem});
            this.contextMenuStrip1.Name = "contextMenuStrip1";
            this.contextMenuStrip1.Size = new System.Drawing.Size(165, 120);
            // 
            // writeTextToolStripMenuItem
            // 
            this.writeTextToolStripMenuItem.Name = "writeTextToolStripMenuItem";
            this.writeTextToolStripMenuItem.Size = new System.Drawing.Size(164, 22);
            this.writeTextToolStripMenuItem.Text = "Write Text";
            this.writeTextToolStripMenuItem.Click += new System.EventHandler(this.OnClickWriteText);
            // 
            // toolStripSeparator1
            // 
            this.toolStripSeparator1.Name = "toolStripSeparator1";
            this.toolStripSeparator1.Size = new System.Drawing.Size(161, 6);
            // 
            // setOffsetsToolStripMenuItem
            // 
            this.setOffsetsToolStripMenuItem.Name = "setOffsetsToolStripMenuItem";
            this.setOffsetsToolStripMenuItem.Size = new System.Drawing.Size(164, 22);
            this.setOffsetsToolStripMenuItem.Text = "Set Offsets...";
            this.setOffsetsToolStripMenuItem.Click += new System.EventHandler(this.OnClickSetOffsets);
            // 
            // exportCharacterToolStripMenuItem
            // 
            this.exportCharacterToolStripMenuItem.Name = "exportCharacterToolStripMenuItem";
            this.exportCharacterToolStripMenuItem.Size = new System.Drawing.Size(164, 22);
            this.exportCharacterToolStripMenuItem.Text = "Export Character";
            this.exportCharacterToolStripMenuItem.Click += new System.EventHandler(this.OnClickExport);
            // 
            // importCharacterToolStripMenuItem
            // 
            this.importCharacterToolStripMenuItem.Name = "importCharacterToolStripMenuItem";
            this.importCharacterToolStripMenuItem.Size = new System.Drawing.Size(164, 22);
            this.importCharacterToolStripMenuItem.Text = "Import Character...";
            this.importCharacterToolStripMenuItem.Click += new System.EventHandler(this.OnClickImport);
            // 
            // FontsToolStrip
            // 
            this.FontsToolStrip.GripStyle = System.Windows.Forms.ToolStripGripStyle.Hidden;
            this.FontsToolStrip.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.SaveButton});
            this.FontsToolStrip.Location = new System.Drawing.Point(0, 0);
            this.FontsToolStrip.Name = "FontsToolStrip";
            this.FontsToolStrip.RenderMode = System.Windows.Forms.ToolStripRenderMode.System;
            this.FontsToolStrip.Size = new System.Drawing.Size(732, 25);
            this.FontsToolStrip.TabIndex = 2;
            // 
            // SaveButton
            // 
            this.SaveButton.Alignment = System.Windows.Forms.ToolStripItemAlignment.Right;
            this.SaveButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            this.SaveButton.ImageTransparentColor = System.Drawing.Color.Magenta;
            this.SaveButton.Name = "SaveButton";
            this.SaveButton.Size = new System.Drawing.Size(35, 22);
            this.SaveButton.Text = "Save";
            this.SaveButton.ToolTipText = "Save";
            this.SaveButton.Click += new System.EventHandler(this.OnClickSave);
            // 
            // splitContainer1
            // 
            this.splitContainer1.Dock = System.Windows.Forms.DockStyle.Fill;
            this.splitContainer1.FixedPanel = System.Windows.Forms.FixedPanel.Panel1;
            this.splitContainer1.IsSplitterFixed = true;
            this.splitContainer1.Location = new System.Drawing.Point(0, 25);
            this.splitContainer1.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            this.splitContainer1.Name = "splitContainer1";
            // 
            // splitContainer1.Panel1
            // 
            this.splitContainer1.Panel1.Controls.Add(this.splitContainer2);
            // 
            // splitContainer1.Panel2
            // 
            this.splitContainer1.Panel2.Controls.Add(this.FontsTileView);
            this.splitContainer1.Size = new System.Drawing.Size(732, 335);
            this.splitContainer1.SplitterDistance = 150;
            this.splitContainer1.SplitterWidth = 5;
            this.splitContainer1.TabIndex = 1;
            // 
            // splitContainer2
            // 
            this.splitContainer2.Dock = System.Windows.Forms.DockStyle.Fill;
            this.splitContainer2.Location = new System.Drawing.Point(0, 0);
            this.splitContainer2.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            this.splitContainer2.Name = "splitContainer2";
            this.splitContainer2.Orientation = System.Windows.Forms.Orientation.Horizontal;
            // 
            // splitContainer2.Panel1
            // 
            this.splitContainer2.Panel1.Controls.Add(this.treeView);
            // 
            // splitContainer2.Panel2
            // 
            this.splitContainer2.Panel2.Controls.Add(this.LoadUnicodeFontsCheckBox);
            this.splitContainer2.Size = new System.Drawing.Size(150, 335);
            this.splitContainer2.SplitterDistance = 278;
            this.splitContainer2.SplitterWidth = 5;
            this.splitContainer2.TabIndex = 0;
            // 
            // treeView
            // 
            this.treeView.Dock = System.Windows.Forms.DockStyle.Fill;
            this.treeView.HideSelection = false;
            this.treeView.Location = new System.Drawing.Point(0, 0);
            this.treeView.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            this.treeView.Name = "treeView";
            this.treeView.Size = new System.Drawing.Size(150, 278);
            this.treeView.TabIndex = 2;
            this.treeView.AfterSelect += new System.Windows.Forms.TreeViewEventHandler(this.OnSelect);
            // 
            // LoadUnicodeFontsCheckBox
            // 
            this.LoadUnicodeFontsCheckBox.AutoSize = true;
            this.LoadUnicodeFontsCheckBox.Location = new System.Drawing.Point(18, 16);
            this.LoadUnicodeFontsCheckBox.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            this.LoadUnicodeFontsCheckBox.Name = "LoadUnicodeFontsCheckBox";
            this.LoadUnicodeFontsCheckBox.Size = new System.Drawing.Size(131, 19);
            this.LoadUnicodeFontsCheckBox.TabIndex = 0;
            this.LoadUnicodeFontsCheckBox.Text = "Load Unicode Fonts";
            this.LoadUnicodeFontsCheckBox.UseVisualStyleBackColor = true;
            this.LoadUnicodeFontsCheckBox.CheckedChanged += new System.EventHandler(this.LoadUnicodeFontsCheckBox_CheckedChanged);
            // 
            // FontsTileView
            // 
            this.FontsTileView.AutoScroll = true;
            this.FontsTileView.AutoScrollMinSize = new System.Drawing.Size(0, 34);
            this.FontsTileView.BackColor = System.Drawing.Color.White;
            this.FontsTileView.ContextMenuStrip = this.contextMenuStrip1;
            this.FontsTileView.Dock = System.Windows.Forms.DockStyle.Fill;
            this.FontsTileView.FocusIndex = -1;
            this.FontsTileView.Location = new System.Drawing.Point(0, 0);
            this.FontsTileView.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            this.FontsTileView.MultiSelect = false;
            this.FontsTileView.Name = "FontsTileView";
            this.FontsTileView.Size = new System.Drawing.Size(577, 335);
            this.FontsTileView.TabIndex = 8;
            this.FontsTileView.TileBackgroundColor = System.Drawing.SystemColors.Window;
            this.FontsTileView.TileBorderColor = System.Drawing.Color.Gray;
            this.FontsTileView.TileBorderWidth = 1F;
            this.FontsTileView.TileFocusColor = System.Drawing.Color.DarkRed;
            this.FontsTileView.TileHighlightColor = System.Drawing.SystemColors.Highlight;
            this.FontsTileView.TileMargin = new System.Windows.Forms.Padding(2, 2, 0, 0);
            this.FontsTileView.TilePadding = new System.Windows.Forms.Padding(0);
            this.FontsTileView.TileSize = new System.Drawing.Size(30, 30);
            this.FontsTileView.VirtualListSize = 1;
            this.FontsTileView.ItemSelectionChanged += new System.EventHandler<System.Windows.Forms.ListViewItemSelectionChangedEventArgs>(this.FontsTileView_ItemSelectionChanged);
            this.FontsTileView.DrawItem += new System.EventHandler<UoFiddler.Controls.UserControls.TileView.TileViewControl.DrawTileListItemEventArgs>(this.FontsTileView_DrawItem);
            // 
            // statusStrip1
            // 
            this.statusStrip1.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.CharacterLabel,
            this.OffsetsLabel,
            this.MessageLabel});
            this.statusStrip1.Location = new System.Drawing.Point(0, 360);
            this.statusStrip1.Name = "statusStrip1";
            this.statusStrip1.Padding = new System.Windows.Forms.Padding(1, 0, 16, 0);
            this.statusStrip1.Size = new System.Drawing.Size(732, 22);
            this.statusStrip1.TabIndex = 7;
            this.statusStrip1.Text = "statusStrip1";
            // 
            // CharacterLabel
            // 
            this.CharacterLabel.AutoSize = false;
            this.CharacterLabel.Name = "CharacterLabel";
            this.CharacterLabel.Size = new System.Drawing.Size(200, 17);
            this.CharacterLabel.Text = "Character:";
            this.CharacterLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // OffsetsLabel
            // 
            this.OffsetsLabel.AutoSize = false;
            this.OffsetsLabel.Name = "OffsetsLabel";
            this.OffsetsLabel.Size = new System.Drawing.Size(200, 17);
            this.OffsetsLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // MessageLabel
            // 
            this.MessageLabel.Name = "MessageLabel";
            this.MessageLabel.Size = new System.Drawing.Size(314, 17);
            this.MessageLabel.Spring = true;
            this.MessageLabel.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // FontsControl
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.Controls.Add(this.splitContainer1);
            this.Controls.Add(this.statusStrip1);
            this.Controls.Add(this.FontsToolStrip);
            this.DoubleBuffered = true;
            this.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            this.Name = "FontsControl";
            this.Size = new System.Drawing.Size(732, 382);
            this.Load += new System.EventHandler(this.OnLoad);
            this.Resize += new System.EventHandler(this.FontsControl_Resize);
            this.contextMenuStrip1.ResumeLayout(false);
            this.FontsToolStrip.ResumeLayout(false);
            this.FontsToolStrip.PerformLayout();
            this.splitContainer1.Panel1.ResumeLayout(false);
            this.splitContainer1.Panel2.ResumeLayout(false);
            this.splitContainer1.Panel2.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)(this.splitContainer1)).EndInit();
            this.splitContainer1.ResumeLayout(false);
            this.splitContainer2.Panel1.ResumeLayout(false);
            this.splitContainer2.Panel2.ResumeLayout(false);
            this.splitContainer2.Panel2.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)(this.splitContainer2)).EndInit();
            this.splitContainer2.ResumeLayout(false);
            this.statusStrip1.ResumeLayout(false);
            this.statusStrip1.PerformLayout();
            this.ResumeLayout(false);

        }

        #endregion

        private System.Windows.Forms.ContextMenuStrip contextMenuStrip1;
        private System.Windows.Forms.ToolStripMenuItem exportCharacterToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem importCharacterToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem setOffsetsToolStripMenuItem;
        private System.Windows.Forms.ToolStripSeparator toolStripSeparator1;
        private System.Windows.Forms.ToolStripMenuItem writeTextToolStripMenuItem;
        private System.Windows.Forms.SplitContainer splitContainer1;
        private TileView.TileViewControl FontsTileView;
        private System.Windows.Forms.SplitContainer splitContainer2;
        private System.Windows.Forms.TreeView treeView;
        private System.Windows.Forms.CheckBox LoadUnicodeFontsCheckBox;
        private System.Windows.Forms.StatusStrip statusStrip1;
        private System.Windows.Forms.ToolStripStatusLabel CharacterLabel;
        private System.Windows.Forms.ToolStripStatusLabel OffsetsLabel;
        private System.Windows.Forms.ToolStripStatusLabel MessageLabel;
        private System.Windows.Forms.ToolStrip FontsToolStrip;
        private System.Windows.Forms.ToolStripButton SaveButton;
    }
}
