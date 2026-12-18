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
    partial class HuesControl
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
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(HuesControl));
            contextMenuStrip1 = new System.Windows.Forms.ContextMenuStrip(components);
            replaceToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            ReplaceText = new System.Windows.Forms.ToolStripTextBox();
            exportToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            importToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            HuesTopMenuToolStrip = new System.Windows.Forms.ToolStrip();
            HueIndexToolStripLabel = new System.Windows.Forms.ToolStripLabel();
            HueIndexToolStripTextBox = new System.Windows.Forms.ToolStripTextBox();
            HueNameToolStripLabel = new System.Windows.Forms.ToolStripLabel();
            HueNameToolStripTextBox = new System.Windows.Forms.ToolStripTextBox();
            SearchNameToolStripButton = new System.Windows.Forms.ToolStripButton();
            FilterByNameToolStripButton = new System.Windows.Forms.ToolStripButton();
            ToolStripSeparator = new System.Windows.Forms.ToolStripSeparator();
            IndexOffsetButton = new System.Windows.Forms.ToolStripButton();
            MiscToolStripDropDownButton = new System.Windows.Forms.ToolStripDropDownButton();
            exportAllHueNamesListToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            SaveButton = new System.Windows.Forms.ToolStripButton();
            StatusStrip = new System.Windows.Forms.StatusStrip();
            IndexLabel = new System.Windows.Forms.ToolStripStatusLabel();
            NameLabel = new System.Windows.Forms.ToolStripStatusLabel();
            MessageLabel = new System.Windows.Forms.ToolStripStatusLabel();
            panel = new System.Windows.Forms.Panel();
            vScrollBar = new System.Windows.Forms.VScrollBar();
            pictureBox = new System.Windows.Forms.PictureBox();
            contextMenuStrip1.SuspendLayout();
            HuesTopMenuToolStrip.SuspendLayout();
            StatusStrip.SuspendLayout();
            panel.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)pictureBox).BeginInit();
            SuspendLayout();
            // 
            // contextMenuStrip1
            // 
            contextMenuStrip1.Items.AddRange(new System.Windows.Forms.ToolStripItem[] { replaceToolStripMenuItem, exportToolStripMenuItem, importToolStripMenuItem });
            contextMenuStrip1.Name = "contextMenuStrip1";
            contextMenuStrip1.Size = new System.Drawing.Size(181, 92);
            // 
            // replaceToolStripMenuItem
            // 
            replaceToolStripMenuItem.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] { ReplaceText });
            replaceToolStripMenuItem.Name = "replaceToolStripMenuItem";
            replaceToolStripMenuItem.Size = new System.Drawing.Size(180, 22);
            replaceToolStripMenuItem.Text = "Replace";
            // 
            // ReplaceText
            // 
            ReplaceText.Name = "ReplaceText";
            ReplaceText.Size = new System.Drawing.Size(100, 23);
            ReplaceText.KeyDown += OnKeyDownReplace;
            ReplaceText.TextChanged += OnTextChangedReplace;
            // 
            // exportToolStripMenuItem
            // 
            exportToolStripMenuItem.Name = "exportToolStripMenuItem";
            exportToolStripMenuItem.Size = new System.Drawing.Size(180, 22);
            exportToolStripMenuItem.Text = "Export";
            exportToolStripMenuItem.Click += OnExport;
            // 
            // importToolStripMenuItem
            // 
            importToolStripMenuItem.Name = "importToolStripMenuItem";
            importToolStripMenuItem.Size = new System.Drawing.Size(180, 22);
            importToolStripMenuItem.Text = "Import...";
            importToolStripMenuItem.Click += OnImport;
            // 
            // HuesTopMenuToolStrip
            // 
            HuesTopMenuToolStrip.GripStyle = System.Windows.Forms.ToolStripGripStyle.Hidden;
            HuesTopMenuToolStrip.Items.AddRange(new System.Windows.Forms.ToolStripItem[] { HueIndexToolStripLabel, HueIndexToolStripTextBox, HueNameToolStripLabel, HueNameToolStripTextBox, SearchNameToolStripButton, FilterByNameToolStripButton, ToolStripSeparator, IndexOffsetButton, MiscToolStripDropDownButton, SaveButton });
            HuesTopMenuToolStrip.Location = new System.Drawing.Point(0, 0);
            HuesTopMenuToolStrip.Name = "HuesTopMenuToolStrip";
            HuesTopMenuToolStrip.RenderMode = System.Windows.Forms.ToolStripRenderMode.System;
            HuesTopMenuToolStrip.Size = new System.Drawing.Size(742, 25);
            HuesTopMenuToolStrip.TabIndex = 5;
            // 
            // HueIndexToolStripLabel
            // 
            HueIndexToolStripLabel.Name = "HueIndexToolStripLabel";
            HueIndexToolStripLabel.Size = new System.Drawing.Size(39, 22);
            HueIndexToolStripLabel.Text = "Index:";
            // 
            // HueIndexToolStripTextBox
            // 
            HueIndexToolStripTextBox.Name = "HueIndexToolStripTextBox";
            HueIndexToolStripTextBox.Size = new System.Drawing.Size(100, 25);
            HueIndexToolStripTextBox.ToolTipText = "Go to index";
            HueIndexToolStripTextBox.KeyDown += HueIndexToolStripTextBox_KeyDown;
            HueIndexToolStripTextBox.TextChanged += HueIndexToolStripTextBox_TextChanged;
            // 
            // HueNameToolStripLabel
            // 
            HueNameToolStripLabel.Name = "HueNameToolStripLabel";
            HueNameToolStripLabel.Size = new System.Drawing.Size(42, 22);
            HueNameToolStripLabel.Text = "Name:";
            // 
            // HueNameToolStripTextBox
            // 
            HueNameToolStripTextBox.Name = "HueNameToolStripTextBox";
            HueNameToolStripTextBox.Size = new System.Drawing.Size(100, 25);
            HueNameToolStripTextBox.ToolTipText = "Find by name";
            HueNameToolStripTextBox.KeyUp += HueNameToolStripTextBox_KeyUp;
            // 
            // SearchNameToolStripButton
            // 
            SearchNameToolStripButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            SearchNameToolStripButton.Image = (System.Drawing.Image)resources.GetObject("SearchNameToolStripButton.Image");
            SearchNameToolStripButton.ImageTransparentColor = System.Drawing.Color.Magenta;
            SearchNameToolStripButton.Name = "SearchNameToolStripButton";
            SearchNameToolStripButton.Size = new System.Drawing.Size(60, 22);
            SearchNameToolStripButton.Text = "Find next";
            SearchNameToolStripButton.ToolTipText = "Find next";
            SearchNameToolStripButton.Click += SearchNameToolStripButton_Click;
            //
            // FilterByNameToolStripButton
            //
            FilterByNameToolStripButton.CheckOnClick = true;
            FilterByNameToolStripButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            FilterByNameToolStripButton.Name = "FilterByNameToolStripButton";
            FilterByNameToolStripButton.Size = new System.Drawing.Size(37, 22);
            FilterByNameToolStripButton.Text = "Filter";
            FilterByNameToolStripButton.ToolTipText = "Show only entries whose name matches";
            FilterByNameToolStripButton.CheckedChanged += FilterByNameToolStripButton_CheckedChanged;
            // 
            // ToolStripSeparator
            // 
            ToolStripSeparator.Name = "ToolStripSeparator";
            ToolStripSeparator.Size = new System.Drawing.Size(6, 25);
            // 
            // IndexOffsetButton
            // 
            IndexOffsetButton.Checked = true;
            IndexOffsetButton.CheckOnClick = true;
            IndexOffsetButton.CheckState = System.Windows.Forms.CheckState.Checked;
            IndexOffsetButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            IndexOffsetButton.ImageTransparentColor = System.Drawing.Color.Magenta;
            IndexOffsetButton.Name = "IndexOffsetButton";
            IndexOffsetButton.Size = new System.Drawing.Size(138, 22);
            IndexOffsetButton.Text = "Show In-Game Numbers";
            IndexOffsetButton.ToolTipText = "Show the index as it is seen in game or as it is in the file";
            IndexOffsetButton.CheckedChanged += IndexOffsetButton_CheckedChanged;
            // 
            // MiscToolStripDropDownButton
            // 
            MiscToolStripDropDownButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            MiscToolStripDropDownButton.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] { exportAllHueNamesListToolStripMenuItem });
            MiscToolStripDropDownButton.ImageTransparentColor = System.Drawing.Color.Magenta;
            MiscToolStripDropDownButton.Margin = new System.Windows.Forms.Padding(0, 1, 20, 2);
            MiscToolStripDropDownButton.Name = "MiscToolStripDropDownButton";
            MiscToolStripDropDownButton.Size = new System.Drawing.Size(45, 22);
            MiscToolStripDropDownButton.Text = "Misc";
            // 
            // exportAllHueNamesListToolStripMenuItem
            // 
            exportAllHueNamesListToolStripMenuItem.Name = "exportAllHueNamesListToolStripMenuItem";
            exportAllHueNamesListToolStripMenuItem.Size = new System.Drawing.Size(185, 22);
            exportAllHueNamesListToolStripMenuItem.Text = "Export Hue Names List";
            exportAllHueNamesListToolStripMenuItem.Click += ExportAllHueNamesListToolStripMenuItem_Click;
            // 
            // SaveButton
            // 
            SaveButton.Alignment = System.Windows.Forms.ToolStripItemAlignment.Right;
            SaveButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            SaveButton.ImageTransparentColor = System.Drawing.Color.Magenta;
            SaveButton.Name = "SaveButton";
            SaveButton.Size = new System.Drawing.Size(35, 22);
            SaveButton.Text = "Save";
            SaveButton.ToolTipText = "Save";
            SaveButton.Click += OnClickSave;
            // 
            // StatusStrip
            // 
            StatusStrip.Items.AddRange(new System.Windows.Forms.ToolStripItem[] { IndexLabel, NameLabel, MessageLabel });
            StatusStrip.Location = new System.Drawing.Point(0, 370);
            StatusStrip.Name = "StatusStrip";
            StatusStrip.Size = new System.Drawing.Size(742, 22);
            StatusStrip.TabIndex = 0;
            StatusStrip.Text = "StatusStrip";
            // 
            // IndexLabel
            // 
            IndexLabel.AutoSize = false;
            IndexLabel.Name = "IndexLabel";
            IndexLabel.Size = new System.Drawing.Size(120, 17);
            IndexLabel.Text = "Index:";
            IndexLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // NameLabel
            // 
            NameLabel.AutoSize = false;
            NameLabel.Name = "NameLabel";
            NameLabel.Size = new System.Drawing.Size(200, 17);
            NameLabel.Text = "Name:";
            NameLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // MessageLabel
            // 
            MessageLabel.Name = "MessageLabel";
            MessageLabel.Size = new System.Drawing.Size(407, 17);
            MessageLabel.Spring = true;
            MessageLabel.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // panel
            // 
            panel.AutoScroll = true;
            panel.Controls.Add(vScrollBar);
            panel.Controls.Add(pictureBox);
            panel.Dock = System.Windows.Forms.DockStyle.Fill;
            panel.Location = new System.Drawing.Point(0, 25);
            panel.Name = "panel";
            panel.Size = new System.Drawing.Size(742, 345);
            panel.TabIndex = 9;
            // 
            // vScrollBar
            // 
            vScrollBar.Dock = System.Windows.Forms.DockStyle.Right;
            vScrollBar.Location = new System.Drawing.Point(725, 0);
            vScrollBar.Name = "vScrollBar";
            vScrollBar.Size = new System.Drawing.Size(17, 345);
            vScrollBar.TabIndex = 4;
            vScrollBar.Scroll += OnScroll;
            // 
            // pictureBox
            // 
            pictureBox.ContextMenuStrip = contextMenuStrip1;
            pictureBox.Dock = System.Windows.Forms.DockStyle.Fill;
            pictureBox.Location = new System.Drawing.Point(0, 0);
            pictureBox.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            pictureBox.Name = "pictureBox";
            pictureBox.Size = new System.Drawing.Size(742, 345);
            pictureBox.TabIndex = 3;
            pictureBox.TabStop = false;
            pictureBox.SizeChanged += OnResize;
            pictureBox.Paint += OnPaint;
            pictureBox.MouseClick += OnMouseClick;
            pictureBox.MouseDoubleClick += OnMouseDoubleClick;
            // 
            // HuesControl
            // 
            AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            Controls.Add(panel);
            Controls.Add(StatusStrip);
            Controls.Add(HuesTopMenuToolStrip);
            DoubleBuffered = true;
            ForeColor = System.Drawing.SystemColors.ControlText;
            Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            Name = "HuesControl";
            Size = new System.Drawing.Size(742, 392);
            Load += OnLoad;
            contextMenuStrip1.ResumeLayout(false);
            HuesTopMenuToolStrip.ResumeLayout(false);
            HuesTopMenuToolStrip.PerformLayout();
            StatusStrip.ResumeLayout(false);
            StatusStrip.PerformLayout();
            panel.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)pictureBox).EndInit();
            ResumeLayout(false);
            PerformLayout();
        }

        #endregion

        private System.Windows.Forms.ContextMenuStrip contextMenuStrip1;
        private System.Windows.Forms.ToolStripMenuItem exportToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem importToolStripMenuItem;
        private System.Windows.Forms.ToolStripTextBox ReplaceText;
        private System.Windows.Forms.ToolStripMenuItem replaceToolStripMenuItem;
        private System.Windows.Forms.VScrollBar vScrollBar;
        private System.Windows.Forms.PictureBox pictureBox;
        private System.Windows.Forms.ToolStrip HuesTopMenuToolStrip;
        private System.Windows.Forms.ToolStripLabel HueIndexToolStripLabel;
        private System.Windows.Forms.ToolStripTextBox HueIndexToolStripTextBox;
        private System.Windows.Forms.ToolStripLabel HueNameToolStripLabel;
        private System.Windows.Forms.ToolStripTextBox HueNameToolStripTextBox;
        private System.Windows.Forms.ToolStripButton SearchNameToolStripButton;
        private System.Windows.Forms.ToolStripButton FilterByNameToolStripButton;
        private System.Windows.Forms.ToolStripMenuItem exportAllHueNamesListToolStripMenuItem;
        private System.Windows.Forms.ToolStripSeparator ToolStripSeparator;
        private System.Windows.Forms.ToolStripButton IndexOffsetButton;
        private System.Windows.Forms.ToolStripDropDownButton MiscToolStripDropDownButton;
        private System.Windows.Forms.ToolStripButton SaveButton;
        private System.Windows.Forms.StatusStrip StatusStrip;
        private System.Windows.Forms.ToolStripStatusLabel IndexLabel;
        private System.Windows.Forms.ToolStripStatusLabel NameLabel;
        private System.Windows.Forms.ToolStripStatusLabel MessageLabel;
        private System.Windows.Forms.Panel panel;
    }
}
