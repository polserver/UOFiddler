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
    partial class AnimDataControl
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
            splitContainer1 = new System.Windows.Forms.SplitContainer();
            topToolStrip = new System.Windows.Forms.ToolStrip();
            searchByIdToolStripLabel = new System.Windows.Forms.ToolStripLabel();
            searchByIdToolStripTextBox = new System.Windows.Forms.ToolStripTextBox();
            findNextToolStripButton = new System.Windows.Forms.ToolStripButton();
            miscToolStripDropDownButton = new System.Windows.Forms.ToolStripDropDownButton();
            exportToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            importToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            saveToolStripButton = new System.Windows.Forms.ToolStripButton();
            treeView1 = new System.Windows.Forms.TreeView();
            contextMenuStrip1 = new System.Windows.Forms.ContextMenuStrip(components);
            addToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            AddTextBox = new System.Windows.Forms.ToolStripTextBox();
            removeToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            splitContainer2 = new System.Windows.Forms.SplitContainer();
            groupBox1 = new System.Windows.Forms.GroupBox();
            statusStrip1 = new System.Windows.Forms.StatusStrip();
            toolStripDropDownButton1 = new System.Windows.Forms.ToolStripDropDownButton();
            hueToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            animateToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            showFrameBoundsToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            toolStripStatusBaseGraphic = new System.Windows.Forms.ToolStripStatusLabel();
            toolStripStatusGraphic = new System.Windows.Forms.ToolStripStatusLabel();
            toolStripStatusHue = new System.Windows.Forms.ToolStripStatusLabel();
            MessageLabel = new System.Windows.Forms.ToolStripStatusLabel();
            MainPictureBox = new AnimatedPictureBox();
            contextMenuStripMainPictureBox = new System.Windows.Forms.ContextMenuStrip(components);
            exportAnimationToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            exportGifToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            groupBox4 = new System.Windows.Forms.GroupBox();
            button5 = new System.Windows.Forms.Button();
            button2 = new System.Windows.Forms.Button();
            button4 = new System.Windows.Forms.Button();
            checkBoxRelative = new System.Windows.Forms.CheckBox();
            button3 = new System.Windows.Forms.Button();
            textBoxAddFrame = new System.Windows.Forms.TextBox();
            treeViewFrames = new System.Windows.Forms.TreeView();
            groupBox2 = new System.Windows.Forms.GroupBox();
            label2 = new System.Windows.Forms.Label();
            numericUpDownFrameDelay = new System.Windows.Forms.NumericUpDown();
            label1 = new System.Windows.Forms.Label();
            numericUpDownStartDelay = new System.Windows.Forms.NumericUpDown();
            ((System.ComponentModel.ISupportInitialize)splitContainer1).BeginInit();
            splitContainer1.Panel1.SuspendLayout();
            splitContainer1.Panel2.SuspendLayout();
            splitContainer1.SuspendLayout();
            topToolStrip.SuspendLayout();
            contextMenuStrip1.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)splitContainer2).BeginInit();
            splitContainer2.Panel1.SuspendLayout();
            splitContainer2.Panel2.SuspendLayout();
            splitContainer2.SuspendLayout();
            groupBox1.SuspendLayout();
            statusStrip1.SuspendLayout();
            contextMenuStripMainPictureBox.SuspendLayout();
            groupBox4.SuspendLayout();
            groupBox2.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)numericUpDownFrameDelay).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numericUpDownStartDelay).BeginInit();
            SuspendLayout();
            // 
            // splitContainer1
            // 
            splitContainer1.Dock = System.Windows.Forms.DockStyle.Fill;
            splitContainer1.Location = new System.Drawing.Point(0, 25);
            splitContainer1.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            splitContainer1.Name = "splitContainer1";
            // 
            // splitContainer1.Panel1
            //
            splitContainer1.Panel1.Controls.Add(treeView1);
            // 
            // splitContainer1.Panel2
            // 
            splitContainer1.Panel2.Controls.Add(splitContainer2);
            splitContainer1.Size = new System.Drawing.Size(857, 540);
            splitContainer1.SplitterDistance = 235;
            splitContainer1.SplitterWidth = 5;
            splitContainer1.TabIndex = 0;
            //
            // topToolStrip
            //
            topToolStrip.GripStyle = System.Windows.Forms.ToolStripGripStyle.Hidden;
            topToolStrip.Items.AddRange(new System.Windows.Forms.ToolStripItem[] { searchByIdToolStripLabel, searchByIdToolStripTextBox, findNextToolStripButton, toolStripDropDownButton1, miscToolStripDropDownButton, saveToolStripButton });
            topToolStrip.Location = new System.Drawing.Point(0, 0);
            topToolStrip.Name = "topToolStrip";
            topToolStrip.RenderMode = System.Windows.Forms.ToolStripRenderMode.System;
            topToolStrip.Size = new System.Drawing.Size(857, 25);
            topToolStrip.TabIndex = 2;
            //
            // searchByIdToolStripLabel
            //
            searchByIdToolStripLabel.Name = "searchByIdToolStripLabel";
            searchByIdToolStripLabel.Size = new System.Drawing.Size(39, 22);
            searchByIdToolStripLabel.Text = "Index:";
            //
            // searchByIdToolStripTextBox
            //
            searchByIdToolStripTextBox.Name = "searchByIdToolStripTextBox";
            searchByIdToolStripTextBox.Size = new System.Drawing.Size(100, 25);
            searchByIdToolStripTextBox.ToolTipText = "Go to index";
            searchByIdToolStripTextBox.KeyDown += SearchByIdToolStripTextBox_KeyDown;
            searchByIdToolStripTextBox.TextChanged += SearchByIdToolStripTextBox_TextChanged;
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
            // miscToolStripDropDownButton
            // 
            miscToolStripDropDownButton.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            miscToolStripDropDownButton.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] { exportToolStripMenuItem, importToolStripMenuItem });
            miscToolStripDropDownButton.ImageTransparentColor = System.Drawing.Color.Magenta;
            miscToolStripDropDownButton.Name = "miscToolStripDropDownButton";
            miscToolStripDropDownButton.Size = new System.Drawing.Size(45, 22);
            miscToolStripDropDownButton.Text = "Misc";
            // 
            // exportToolStripMenuItem
            // 
            exportToolStripMenuItem.Name = "exportToolStripMenuItem";
            exportToolStripMenuItem.Size = new System.Drawing.Size(180, 22);
            exportToolStripMenuItem.Text = "Export...";
            exportToolStripMenuItem.Click += OnClickExport;
            // 
            // importToolStripMenuItem
            // 
            importToolStripMenuItem.Name = "importToolStripMenuItem";
            importToolStripMenuItem.Size = new System.Drawing.Size(180, 22);
            importToolStripMenuItem.Text = "Import...";
            importToolStripMenuItem.Click += OnClickImport;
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
            // treeView1
            //
            treeView1.ContextMenuStrip = contextMenuStrip1;
            treeView1.Dock = System.Windows.Forms.DockStyle.Fill;
            treeView1.HideSelection = false;
            treeView1.Location = new System.Drawing.Point(0, 0);
            treeView1.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            treeView1.Name = "treeView1";
            treeView1.Size = new System.Drawing.Size(235, 540);
            treeView1.TabIndex = 0;
            treeView1.AfterSelect += AfterNodeSelect;
            treeView1.BeforeExpand += OnBeforeExpand;
            treeView1.NodeMouseClick += OnClickNode;
            // 
            // contextMenuStrip1
            // 
            contextMenuStrip1.Items.AddRange(new System.Windows.Forms.ToolStripItem[] { addToolStripMenuItem, removeToolStripMenuItem });
            contextMenuStrip1.Name = "contextMenuStrip1";
            contextMenuStrip1.Size = new System.Drawing.Size(118, 48);
            contextMenuStrip1.Opening += ContextMenuStrip1_Opening;
            // 
            // addToolStripMenuItem
            // 
            addToolStripMenuItem.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] { AddTextBox });
            addToolStripMenuItem.Name = "addToolStripMenuItem";
            addToolStripMenuItem.Size = new System.Drawing.Size(117, 22);
            addToolStripMenuItem.Text = "Add";
            // 
            // AddTextBox
            // 
            AddTextBox.Name = "AddTextBox";
            AddTextBox.Size = new System.Drawing.Size(100, 23);
            AddTextBox.KeyDown += OnKeyDownAdd;
            AddTextBox.TextChanged += OnTextChangeAdd;
            // 
            // removeToolStripMenuItem
            // 
            removeToolStripMenuItem.Name = "removeToolStripMenuItem";
            removeToolStripMenuItem.Size = new System.Drawing.Size(117, 22);
            removeToolStripMenuItem.Text = "Remove";
            removeToolStripMenuItem.Click += OnClickRemoveAnim;
            // 
            // splitContainer2
            // 
            splitContainer2.Dock = System.Windows.Forms.DockStyle.Fill;
            splitContainer2.FixedPanel = System.Windows.Forms.FixedPanel.Panel2;
            splitContainer2.Location = new System.Drawing.Point(0, 0);
            splitContainer2.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            splitContainer2.Name = "splitContainer2";
            // 
            // splitContainer2.Panel1
            // 
            splitContainer2.Panel1.Controls.Add(groupBox1);
            splitContainer2.Panel1MinSize = 100;
            // 
            // splitContainer2.Panel2
            // 
            splitContainer2.Panel2.Controls.Add(groupBox4);
            splitContainer2.Panel2.Controls.Add(groupBox2);
            splitContainer2.Size = new System.Drawing.Size(617, 540);
            splitContainer2.SplitterDistance = 284;
            splitContainer2.SplitterWidth = 5;
            splitContainer2.TabIndex = 6;
            // 
            // groupBox1
            // 
            groupBox1.Controls.Add(MainPictureBox);
            groupBox1.Dock = System.Windows.Forms.DockStyle.Fill;
            groupBox1.Location = new System.Drawing.Point(0, 0);
            groupBox1.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            groupBox1.Name = "groupBox1";
            groupBox1.Padding = new System.Windows.Forms.Padding(4, 3, 4, 3);
            groupBox1.Size = new System.Drawing.Size(284, 540);
            groupBox1.TabIndex = 1;
            groupBox1.TabStop = false;
            groupBox1.Text = "Preview";
            // 
            // statusStrip1
            // 
            statusStrip1.Items.AddRange(new System.Windows.Forms.ToolStripItem[] { toolStripStatusBaseGraphic, toolStripStatusGraphic, toolStripStatusHue, MessageLabel });
            statusStrip1.Location = new System.Drawing.Point(0, 565);
            statusStrip1.Name = "statusStrip1";
            statusStrip1.Size = new System.Drawing.Size(857, 22);
            statusStrip1.TabIndex = 1;
            statusStrip1.Text = "statusStrip1";
            // 
            // toolStripDropDownButton1
            // 
            toolStripDropDownButton1.DisplayStyle = System.Windows.Forms.ToolStripItemDisplayStyle.Text;
            toolStripDropDownButton1.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] { hueToolStripMenuItem, animateToolStripMenuItem, showFrameBoundsToolStripMenuItem });
            toolStripDropDownButton1.ImageTransparentColor = System.Drawing.Color.Magenta;
            toolStripDropDownButton1.Name = "toolStripDropDownButton1";
            toolStripDropDownButton1.Size = new System.Drawing.Size(62, 20);
            toolStripDropDownButton1.Text = "Settings";
            // 
            // hueToolStripMenuItem
            // 
            hueToolStripMenuItem.Name = "hueToolStripMenuItem";
            hueToolStripMenuItem.Size = new System.Drawing.Size(180, 22);
            hueToolStripMenuItem.Text = "Hue...";
            hueToolStripMenuItem.Click += OnClick_Hue;
            // 
            // animateToolStripMenuItem
            // 
            animateToolStripMenuItem.CheckOnClick = true;
            animateToolStripMenuItem.Name = "animateToolStripMenuItem";
            animateToolStripMenuItem.Size = new System.Drawing.Size(180, 22);
            animateToolStripMenuItem.Text = "Animate";
            animateToolStripMenuItem.Click += OnClickStartStop;
            // 
            // showFrameBoundsToolStripMenuItem
            // 
            showFrameBoundsToolStripMenuItem.Name = "showFrameBoundsToolStripMenuItem";
            showFrameBoundsToolStripMenuItem.Size = new System.Drawing.Size(180, 22);
            showFrameBoundsToolStripMenuItem.Text = "Show Frame Bounds";
            showFrameBoundsToolStripMenuItem.Click += OnClickShowFrameBounds;
            // 
            // toolStripStatusBaseGraphic
            // 
            toolStripStatusBaseGraphic.Name = "toolStripStatusBaseGraphic";
            toolStripStatusBaseGraphic.Size = new System.Drawing.Size(116, 17);
            toolStripStatusBaseGraphic.Text = "Base Graphic: 0x0000 (0)";
            // 
            // toolStripStatusGraphic
            // 
            toolStripStatusGraphic.Name = "toolStripStatusGraphic";
            toolStripStatusGraphic.Size = new System.Drawing.Size(89, 15);
            toolStripStatusGraphic.Text = "Graphic: 0x0000 (0)";
            // 
            // toolStripStatusHue
            // 
            toolStripStatusHue.Name = "toolStripStatusHue";
            toolStripStatusHue.Size = new System.Drawing.Size(41, 15);
            toolStripStatusHue.Text = "Hue: 0";
            // 
            // MessageLabel
            // 
            MessageLabel.Name = "MessageLabel";
            MessageLabel.Size = new System.Drawing.Size(524, 17);
            MessageLabel.Spring = true;
            MessageLabel.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            // 
            // MainPictureBox
            // 
            MainPictureBox.Animate = false;
            MainPictureBox.ContextMenuStrip = contextMenuStripMainPictureBox;
            MainPictureBox.Dock = System.Windows.Forms.DockStyle.Fill;
            MainPictureBox.FrameDelay = 150;
            MainPictureBox.FrameIndex = 0;
            MainPictureBox.Location = new System.Drawing.Point(4, 19);
            MainPictureBox.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            MainPictureBox.Name = "MainPictureBox";
            MainPictureBox.ShowFrameBounds = false;
            MainPictureBox.Size = new System.Drawing.Size(276, 518);
            MainPictureBox.TabIndex = 0;
            MainPictureBox.TabStop = false;
            // 
            // contextMenuStripMainPictureBox
            // 
            contextMenuStripMainPictureBox.Items.AddRange(new System.Windows.Forms.ToolStripItem[] { exportAnimationToolStripMenuItem });
            contextMenuStripMainPictureBox.Name = "contextMenuStripMainPictureBox";
            contextMenuStripMainPictureBox.Size = new System.Drawing.Size(165, 26);
            // 
            // exportAnimationToolStripMenuItem
            // 
            exportAnimationToolStripMenuItem.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] { exportGifToolStripMenuItem });
            exportAnimationToolStripMenuItem.Name = "exportAnimationToolStripMenuItem";
            exportAnimationToolStripMenuItem.Size = new System.Drawing.Size(164, 22);
            exportAnimationToolStripMenuItem.Text = "Export Animation";
            // 
            // exportGifToolStripMenuItem
            // 
            exportGifToolStripMenuItem.Name = "exportGifToolStripMenuItem";
            exportGifToolStripMenuItem.Size = new System.Drawing.Size(100, 22);
            exportGifToolStripMenuItem.Text = "GIF";
            exportGifToolStripMenuItem.Click += OnClick_ExportAsGif;
            // 
            // groupBox4
            // 
            groupBox4.Controls.Add(button5);
            groupBox4.Controls.Add(button2);
            groupBox4.Controls.Add(button4);
            groupBox4.Controls.Add(checkBoxRelative);
            groupBox4.Controls.Add(button3);
            groupBox4.Controls.Add(textBoxAddFrame);
            groupBox4.Controls.Add(treeViewFrames);
            groupBox4.Dock = System.Windows.Forms.DockStyle.Top;
            groupBox4.Location = new System.Drawing.Point(0, 95);
            groupBox4.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            groupBox4.Name = "groupBox4";
            groupBox4.Padding = new System.Windows.Forms.Padding(4, 3, 4, 3);
            groupBox4.Size = new System.Drawing.Size(328, 423);
            groupBox4.TabIndex = 4;
            groupBox4.TabStop = false;
            groupBox4.Text = "Frames";
            // 
            // button5
            // 
            button5.Location = new System.Drawing.Point(108, 385);
            button5.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            button5.Name = "button5";
            button5.Size = new System.Drawing.Size(88, 27);
            button5.TabIndex = 6;
            button5.Text = "Remove";
            button5.UseVisualStyleBackColor = true;
            button5.Click += OnClickRemove;
            // 
            // button2
            // 
            button2.Location = new System.Drawing.Point(14, 385);
            button2.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            button2.Name = "button2";
            button2.Size = new System.Drawing.Size(88, 27);
            button2.TabIndex = 5;
            button2.Text = "Add";
            button2.UseVisualStyleBackColor = true;
            button2.Click += OnClickAdd;
            // 
            // button4
            // 
            button4.Font = new System.Drawing.Font("Microsoft Sans Serif", 7F);
            button4.Location = new System.Drawing.Point(242, 165);
            button4.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            button4.Name = "button4";
            button4.Size = new System.Drawing.Size(26, 36);
            button4.TabIndex = 2;
            button4.Text = "▼";
            button4.UseVisualStyleBackColor = true;
            button4.Click += OnClickFrameDown;
            // 
            // checkBoxRelative
            // 
            checkBoxRelative.AutoSize = true;
            checkBoxRelative.Location = new System.Drawing.Point(108, 358);
            checkBoxRelative.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            checkBoxRelative.Name = "checkBoxRelative";
            checkBoxRelative.Size = new System.Drawing.Size(67, 19);
            checkBoxRelative.TabIndex = 4;
            checkBoxRelative.Text = "Relative";
            checkBoxRelative.UseVisualStyleBackColor = true;
            checkBoxRelative.CheckedChanged += OnCheckChange;
            // 
            // button3
            // 
            button3.Font = new System.Drawing.Font("Microsoft Sans Serif", 7F);
            button3.Location = new System.Drawing.Point(242, 123);
            button3.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            button3.Name = "button3";
            button3.Size = new System.Drawing.Size(26, 36);
            button3.TabIndex = 1;
            button3.Text = "▲";
            button3.UseVisualStyleBackColor = true;
            button3.Click += OnClickFrameUp;
            // 
            // textBoxAddFrame
            // 
            textBoxAddFrame.Location = new System.Drawing.Point(14, 355);
            textBoxAddFrame.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            textBoxAddFrame.Name = "textBoxAddFrame";
            textBoxAddFrame.Size = new System.Drawing.Size(83, 23);
            textBoxAddFrame.TabIndex = 3;
            textBoxAddFrame.TextChanged += OnTextChanged;
            // 
            // treeViewFrames
            // 
            treeViewFrames.HideSelection = false;
            treeViewFrames.Location = new System.Drawing.Point(14, 22);
            treeViewFrames.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            treeViewFrames.Name = "treeViewFrames";
            treeViewFrames.Size = new System.Drawing.Size(220, 326);
            treeViewFrames.TabIndex = 0;
            treeViewFrames.AfterSelect += AfterSelectTreeViewFrames;
            // 
            // groupBox2
            // 
            groupBox2.Controls.Add(label2);
            groupBox2.Controls.Add(numericUpDownFrameDelay);
            groupBox2.Controls.Add(label1);
            groupBox2.Controls.Add(numericUpDownStartDelay);
            groupBox2.Dock = System.Windows.Forms.DockStyle.Top;
            groupBox2.Location = new System.Drawing.Point(0, 0);
            groupBox2.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            groupBox2.Name = "groupBox2";
            groupBox2.Padding = new System.Windows.Forms.Padding(4, 3, 4, 3);
            groupBox2.Size = new System.Drawing.Size(328, 95);
            groupBox2.TabIndex = 2;
            groupBox2.TabStop = false;
            groupBox2.Text = "Data";
            // 
            // label2
            // 
            label2.AutoSize = true;
            label2.Location = new System.Drawing.Point(10, 59);
            label2.Margin = new System.Windows.Forms.Padding(4, 0, 4, 0);
            label2.Name = "label2";
            label2.Size = new System.Drawing.Size(72, 15);
            label2.TabIndex = 3;
            label2.Text = "Frame Delay";
            // 
            // numericUpDownFrameDelay
            // 
            numericUpDownFrameDelay.Location = new System.Drawing.Point(103, 57);
            numericUpDownFrameDelay.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            numericUpDownFrameDelay.Maximum = new decimal(new int[] { 255, 0, 0, 0 });
            numericUpDownFrameDelay.Name = "numericUpDownFrameDelay";
            numericUpDownFrameDelay.Size = new System.Drawing.Size(74, 23);
            numericUpDownFrameDelay.TabIndex = 2;
            numericUpDownFrameDelay.ValueChanged += OnValueChangedFrameDelay;
            // 
            // label1
            // 
            label1.AutoSize = true;
            label1.Location = new System.Drawing.Point(10, 29);
            label1.Margin = new System.Windows.Forms.Padding(4, 0, 4, 0);
            label1.Name = "label1";
            label1.Size = new System.Drawing.Size(63, 15);
            label1.TabIndex = 1;
            label1.Text = "Start Delay";
            // 
            // numericUpDownStartDelay
            // 
            numericUpDownStartDelay.Location = new System.Drawing.Point(103, 27);
            numericUpDownStartDelay.Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            numericUpDownStartDelay.Maximum = new decimal(new int[] { 255, 0, 0, 0 });
            numericUpDownStartDelay.Name = "numericUpDownStartDelay";
            numericUpDownStartDelay.Size = new System.Drawing.Size(74, 23);
            numericUpDownStartDelay.TabIndex = 0;
            numericUpDownStartDelay.ValueChanged += OnValueChangedStartDelay;
            // 
            // AnimDataControl
            // 
            AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            Controls.Add(splitContainer1);
            Controls.Add(statusStrip1);
            Controls.Add(topToolStrip);
            DoubleBuffered = true;
            Margin = new System.Windows.Forms.Padding(4, 3, 4, 3);
            Name = "AnimDataControl";
            Size = new System.Drawing.Size(857, 587);
            Load += OnLoad;
            splitContainer1.Panel1.ResumeLayout(false);
            splitContainer1.Panel1.PerformLayout();
            splitContainer1.Panel2.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)splitContainer1).EndInit();
            splitContainer1.ResumeLayout(false);
            topToolStrip.ResumeLayout(false);
            topToolStrip.PerformLayout();
            contextMenuStrip1.ResumeLayout(false);
            splitContainer2.Panel1.ResumeLayout(false);
            splitContainer2.Panel2.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)splitContainer2).EndInit();
            splitContainer2.ResumeLayout(false);
            groupBox1.ResumeLayout(false);
            groupBox1.PerformLayout();
            statusStrip1.ResumeLayout(false);
            statusStrip1.PerformLayout();
            contextMenuStripMainPictureBox.ResumeLayout(false);
            groupBox4.ResumeLayout(false);
            groupBox4.PerformLayout();
            groupBox2.ResumeLayout(false);
            groupBox2.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)numericUpDownFrameDelay).EndInit();
            ((System.ComponentModel.ISupportInitialize)numericUpDownStartDelay).EndInit();
            ResumeLayout(false);
            PerformLayout();
        }

        #endregion

        private System.Windows.Forms.ToolStripTextBox AddTextBox;
        private System.Windows.Forms.ToolStripMenuItem addToolStripMenuItem;
        private System.Windows.Forms.Button button3;
        private System.Windows.Forms.Button button4;
        private System.Windows.Forms.ContextMenuStrip contextMenuStrip1;
        private System.Windows.Forms.GroupBox groupBox1;
        private System.Windows.Forms.GroupBox groupBox2;
        private System.Windows.Forms.GroupBox groupBox4;
        private System.Windows.Forms.Label label1;
        private System.Windows.Forms.Label label2;
        private System.Windows.Forms.NumericUpDown numericUpDownFrameDelay;
        private System.Windows.Forms.NumericUpDown numericUpDownStartDelay;
        private System.Windows.Forms.ToolStripMenuItem removeToolStripMenuItem;
        private System.Windows.Forms.SplitContainer splitContainer1;
        private System.Windows.Forms.SplitContainer splitContainer2;
        private System.Windows.Forms.TreeView treeView1;
        private System.Windows.Forms.TreeView treeViewFrames;
        private System.Windows.Forms.Button button5;
        private System.Windows.Forms.Button button2;
        private System.Windows.Forms.CheckBox checkBoxRelative;
        private System.Windows.Forms.TextBox textBoxAddFrame;
        private System.Windows.Forms.StatusStrip statusStrip1;
        private System.Windows.Forms.ToolStripStatusLabel toolStripStatusBaseGraphic;
        private System.Windows.Forms.ToolStripStatusLabel toolStripStatusGraphic;
        private System.Windows.Forms.ToolStripStatusLabel toolStripStatusHue;
        private System.Windows.Forms.ToolStripDropDownButton toolStripDropDownButton1;
        private System.Windows.Forms.ToolStripMenuItem animateToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem hueToolStripMenuItem;
        private System.Windows.Forms.ContextMenuStrip contextMenuStripMainPictureBox;
        private System.Windows.Forms.ToolStripMenuItem exportAnimationToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem exportGifToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem showFrameBoundsToolStripMenuItem;
        private AnimatedPictureBox MainPictureBox;
        private System.Windows.Forms.ToolStrip topToolStrip;
        private System.Windows.Forms.ToolStripLabel searchByIdToolStripLabel;
        private System.Windows.Forms.ToolStripTextBox searchByIdToolStripTextBox;
        private System.Windows.Forms.ToolStripButton findNextToolStripButton;
        private System.Windows.Forms.ToolStripDropDownButton miscToolStripDropDownButton;
        private System.Windows.Forms.ToolStripMenuItem exportToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem importToolStripMenuItem;
        private System.Windows.Forms.ToolStripButton saveToolStripButton;
        private System.Windows.Forms.ToolStripStatusLabel MessageLabel;
    }
}
