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
    partial class MapReplaceForm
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

        private void InitializeComponent()
        {
            this.components = new System.ComponentModel.Container();
            this.panelOptions = new System.Windows.Forms.Panel();
            this.groupBoxSource = new System.Windows.Forms.GroupBox();
            this.labelFolder = new System.Windows.Forms.Label();
            this.textBoxFolder = new System.Windows.Forms.TextBox();
            this.buttonBrowse = new System.Windows.Forms.Button();
            this.labelMap = new System.Windows.Forms.Label();
            this.comboBoxMapID = new System.Windows.Forms.ComboBox();
            this.labelDetected = new System.Windows.Forms.Label();
            this.labelSizeWarning = new System.Windows.Forms.Label();
            this.groupBoxWhat = new System.Windows.Forms.GroupBox();
            this.checkBoxMap = new System.Windows.Forms.CheckBox();
            this.labelMapFormat = new System.Windows.Forms.Label();
            this.comboBoxMapFormat = new System.Windows.Forms.ComboBox();
            this.checkBoxStatics = new System.Windows.Forms.CheckBox();
            this.RemoveDupl = new System.Windows.Forms.CheckBox();
            this.checkBoxDuplicatesHue = new System.Windows.Forms.CheckBox();
            this.groupBoxFrom = new System.Windows.Forms.GroupBox();
            this.label1 = new System.Windows.Forms.Label();
            this.numericUpDownX1 = new System.Windows.Forms.NumericUpDown();
            this.label2 = new System.Windows.Forms.Label();
            this.numericUpDownY1 = new System.Windows.Forms.NumericUpDown();
            this.label3 = new System.Windows.Forms.Label();
            this.numericUpDownX2 = new System.Windows.Forms.NumericUpDown();
            this.label4 = new System.Windows.Forms.Label();
            this.numericUpDownY2 = new System.Windows.Forms.NumericUpDown();
            this.groupBoxTo = new System.Windows.Forms.GroupBox();
            this.label6 = new System.Windows.Forms.Label();
            this.numericUpDownToX1 = new System.Windows.Forms.NumericUpDown();
            this.label7 = new System.Windows.Forms.Label();
            this.numericUpDownToY1 = new System.Windows.Forms.NumericUpDown();
            this.labelZAdjust = new System.Windows.Forms.Label();
            this.numericUpDownZ = new System.Windows.Forms.NumericUpDown();
            this.checkBoxZClamp = new System.Windows.Forms.CheckBox();
            this.labelZRange = new System.Windows.Forms.Label();
            this.textBoxPreview = new System.Windows.Forms.TextBox();
            this.tableLayoutPreview = new System.Windows.Forms.TableLayoutPanel();
            this.panelSourceHeader = new System.Windows.Forms.Panel();
            this.labelSourcePreview = new System.Windows.Forms.Label();
            this.buttonSourceFitRegion = new System.Windows.Forms.Button();
            this.buttonSourceWholeMap = new System.Windows.Forms.Button();
            this.previewSource = new UoFiddler.Controls.UserControls.MapRegionPreview();
            this.labelSourceHover = new System.Windows.Forms.Label();
            this.panelTargetHeader = new System.Windows.Forms.Panel();
            this.labelTargetPreview = new System.Windows.Forms.Label();
            this.buttonTargetFitRegion = new System.Windows.Forms.Button();
            this.buttonTargetWholeMap = new System.Windows.Forms.Button();
            this.previewTarget = new UoFiddler.Controls.UserControls.MapRegionPreview();
            this.labelTargetHover = new System.Windows.Forms.Label();
            this.panelPreviewOptions = new System.Windows.Forms.Panel();
            this.checkBoxPreviewStatics = new System.Windows.Forms.CheckBox();
            this.checkBoxPreviewOverlay = new System.Windows.Forms.CheckBox();
            this.labelHint = new System.Windows.Forms.Label();
            this.panelBottom = new System.Windows.Forms.Panel();
            this.progressBar1 = new System.Windows.Forms.ProgressBar();
            this.labelStatus = new System.Windows.Forms.Label();
            this.buttonCopy = new System.Windows.Forms.Button();
            this.buttonCancel = new System.Windows.Forms.Button();
            this.buttonClose = new System.Windows.Forms.Button();
            this.worker = new System.ComponentModel.BackgroundWorker();
            this.components.Add(this.worker);
            this.panelOptions.SuspendLayout();
            this.groupBoxSource.SuspendLayout();
            this.groupBoxWhat.SuspendLayout();
            this.groupBoxFrom.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.numericUpDownX1)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numericUpDownY1)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numericUpDownX2)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numericUpDownY2)).BeginInit();
            this.groupBoxTo.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.numericUpDownToX1)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numericUpDownToY1)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numericUpDownZ)).BeginInit();
            this.tableLayoutPreview.SuspendLayout();
            this.panelSourceHeader.SuspendLayout();
            this.panelTargetHeader.SuspendLayout();
            this.panelPreviewOptions.SuspendLayout();
            this.panelBottom.SuspendLayout();
            this.SuspendLayout();
            //
            // panelOptions
            //
            this.panelOptions.AutoScroll = true;
            this.panelOptions.Controls.Add(this.groupBoxSource);
            this.panelOptions.Controls.Add(this.groupBoxWhat);
            this.panelOptions.Controls.Add(this.groupBoxFrom);
            this.panelOptions.Controls.Add(this.groupBoxTo);
            this.panelOptions.Controls.Add(this.textBoxPreview);
            this.panelOptions.Dock = System.Windows.Forms.DockStyle.Left;
            this.panelOptions.Location = new System.Drawing.Point(0, 0);
            this.panelOptions.Name = "panelOptions";
            this.panelOptions.Size = new System.Drawing.Size(340, 656);
            this.panelOptions.TabIndex = 0;
            //
            // groupBoxSource
            //
            this.groupBoxSource.Controls.Add(this.labelFolder);
            this.groupBoxSource.Controls.Add(this.textBoxFolder);
            this.groupBoxSource.Controls.Add(this.buttonBrowse);
            this.groupBoxSource.Controls.Add(this.labelMap);
            this.groupBoxSource.Controls.Add(this.comboBoxMapID);
            this.groupBoxSource.Controls.Add(this.labelDetected);
            this.groupBoxSource.Controls.Add(this.labelSizeWarning);
            this.groupBoxSource.Location = new System.Drawing.Point(10, 8);
            this.groupBoxSource.Name = "groupBoxSource";
            this.groupBoxSource.Size = new System.Drawing.Size(310, 162);
            this.groupBoxSource.TabIndex = 0;
            this.groupBoxSource.TabStop = false;
            this.groupBoxSource.Text = "Copy from";
            //
            // labelFolder
            //
            this.labelFolder.Location = new System.Drawing.Point(10, 26);
            this.labelFolder.Name = "labelFolder";
            this.labelFolder.Size = new System.Drawing.Size(46, 17);
            this.labelFolder.TabIndex = 0;
            this.labelFolder.Text = "Folder:";
            //
            // textBoxFolder
            //
            this.textBoxFolder.Location = new System.Drawing.Point(60, 23);
            this.textBoxFolder.Name = "textBoxFolder";
            this.textBoxFolder.Size = new System.Drawing.Size(158, 23);
            this.textBoxFolder.TabIndex = 1;
            //
            // buttonBrowse
            //
            this.buttonBrowse.Location = new System.Drawing.Point(224, 22);
            this.buttonBrowse.Name = "buttonBrowse";
            this.buttonBrowse.Size = new System.Drawing.Size(76, 25);
            this.buttonBrowse.TabIndex = 2;
            this.buttonBrowse.Text = "Browse...";
            this.buttonBrowse.UseVisualStyleBackColor = true;
            this.buttonBrowse.Click += new System.EventHandler(this.OnClickBrowse);
            //
            // labelMap
            //
            this.labelMap.Location = new System.Drawing.Point(10, 58);
            this.labelMap.Name = "labelMap";
            this.labelMap.Size = new System.Drawing.Size(46, 17);
            this.labelMap.TabIndex = 3;
            this.labelMap.Text = "Map:";
            //
            // comboBoxMapID
            //
            this.comboBoxMapID.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.comboBoxMapID.Location = new System.Drawing.Point(60, 55);
            this.comboBoxMapID.Name = "comboBoxMapID";
            this.comboBoxMapID.Size = new System.Drawing.Size(240, 23);
            this.comboBoxMapID.TabIndex = 4;
            this.comboBoxMapID.SelectedIndexChanged += new System.EventHandler(this.OnSourceMapChanged);
            //
            // labelDetected
            //
            this.labelDetected.AutoEllipsis = true;
            this.labelDetected.Location = new System.Drawing.Point(10, 86);
            this.labelDetected.Name = "labelDetected";
            this.labelDetected.Size = new System.Drawing.Size(290, 17);
            this.labelDetected.TabIndex = 5;
            //
            // labelSizeWarning
            //
            this.labelSizeWarning.Location = new System.Drawing.Point(10, 106);
            this.labelSizeWarning.Name = "labelSizeWarning";
            this.labelSizeWarning.Size = new System.Drawing.Size(290, 50);
            this.labelSizeWarning.TabIndex = 6;
            //
            // groupBoxWhat
            //
            this.groupBoxWhat.Controls.Add(this.checkBoxMap);
            this.groupBoxWhat.Controls.Add(this.labelMapFormat);
            this.groupBoxWhat.Controls.Add(this.comboBoxMapFormat);
            this.groupBoxWhat.Controls.Add(this.checkBoxStatics);
            this.groupBoxWhat.Controls.Add(this.RemoveDupl);
            this.groupBoxWhat.Controls.Add(this.checkBoxDuplicatesHue);
            this.groupBoxWhat.Location = new System.Drawing.Point(10, 176);
            this.groupBoxWhat.Name = "groupBoxWhat";
            this.groupBoxWhat.Size = new System.Drawing.Size(310, 130);
            this.groupBoxWhat.TabIndex = 1;
            this.groupBoxWhat.TabStop = false;
            this.groupBoxWhat.Text = "Copy";
            //
            // checkBoxMap
            //
            this.checkBoxMap.Location = new System.Drawing.Point(12, 22);
            this.checkBoxMap.Name = "checkBoxMap";
            this.checkBoxMap.Size = new System.Drawing.Size(70, 21);
            this.checkBoxMap.TabIndex = 0;
            this.checkBoxMap.Text = "Map";
            this.checkBoxMap.UseVisualStyleBackColor = true;
            this.checkBoxMap.CheckedChanged += new System.EventHandler(this.OnOptionChanged);
            //
            // labelMapFormat
            //
            this.labelMapFormat.Location = new System.Drawing.Point(88, 25);
            this.labelMapFormat.Name = "labelMapFormat";
            this.labelMapFormat.Size = new System.Drawing.Size(80, 17);
            this.labelMapFormat.TabIndex = 1;
            this.labelMapFormat.Text = "written as:";
            //
            // comboBoxMapFormat
            //
            this.comboBoxMapFormat.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.comboBoxMapFormat.Location = new System.Drawing.Point(30, 47);
            this.comboBoxMapFormat.Name = "comboBoxMapFormat";
            this.comboBoxMapFormat.Size = new System.Drawing.Size(270, 23);
            this.comboBoxMapFormat.TabIndex = 2;
            //
            // checkBoxStatics
            //
            this.checkBoxStatics.Location = new System.Drawing.Point(12, 78);
            this.checkBoxStatics.Name = "checkBoxStatics";
            this.checkBoxStatics.Size = new System.Drawing.Size(70, 21);
            this.checkBoxStatics.TabIndex = 3;
            this.checkBoxStatics.Text = "Statics";
            this.checkBoxStatics.UseVisualStyleBackColor = true;
            this.checkBoxStatics.CheckedChanged += new System.EventHandler(this.OnOptionChanged);
            //
            // RemoveDupl
            //
            this.RemoveDupl.Location = new System.Drawing.Point(88, 78);
            this.RemoveDupl.Name = "RemoveDupl";
            this.RemoveDupl.Size = new System.Drawing.Size(212, 21);
            this.RemoveDupl.TabIndex = 4;
            this.RemoveDupl.Text = "remove duplicates";
            this.RemoveDupl.UseVisualStyleBackColor = true;
            this.RemoveDupl.CheckedChanged += new System.EventHandler(this.OnOptionChanged);
            //
            // checkBoxDuplicatesHue
            //
            this.checkBoxDuplicatesHue.Location = new System.Drawing.Point(106, 101);
            this.checkBoxDuplicatesHue.Name = "checkBoxDuplicatesHue";
            this.checkBoxDuplicatesHue.Size = new System.Drawing.Size(194, 21);
            this.checkBoxDuplicatesHue.TabIndex = 5;
            this.checkBoxDuplicatesHue.Text = "comparing hue too (legacy)";
            this.checkBoxDuplicatesHue.UseVisualStyleBackColor = true;
            //
            // groupBoxFrom
            //
            this.groupBoxFrom.Controls.Add(this.label1);
            this.groupBoxFrom.Controls.Add(this.numericUpDownX1);
            this.groupBoxFrom.Controls.Add(this.label2);
            this.groupBoxFrom.Controls.Add(this.numericUpDownY1);
            this.groupBoxFrom.Controls.Add(this.label3);
            this.groupBoxFrom.Controls.Add(this.numericUpDownX2);
            this.groupBoxFrom.Controls.Add(this.label4);
            this.groupBoxFrom.Controls.Add(this.numericUpDownY2);
            this.groupBoxFrom.Location = new System.Drawing.Point(10, 312);
            this.groupBoxFrom.Name = "groupBoxFrom";
            this.groupBoxFrom.Size = new System.Drawing.Size(310, 86);
            this.groupBoxFrom.TabIndex = 2;
            this.groupBoxFrom.TabStop = false;
            this.groupBoxFrom.Text = "From region, in source map tiles";
            //
            // label1
            //
            this.label1.Location = new System.Drawing.Point(12, 26);
            this.label1.Name = "label1";
            this.label1.Size = new System.Drawing.Size(24, 17);
            this.label1.TabIndex = 0;
            this.label1.Text = "X1";
            //
            // numericUpDownX1
            //
            this.numericUpDownX1.Increment = new decimal(new int[] { 8, 0, 0, 0 });
            this.numericUpDownX1.Location = new System.Drawing.Point(40, 23);
            this.numericUpDownX1.Name = "numericUpDownX1";
            this.numericUpDownX1.Size = new System.Drawing.Size(70, 23);
            this.numericUpDownX1.TabIndex = 1;
            this.numericUpDownX1.ValueChanged += new System.EventHandler(this.OnRegionChanged);
            //
            // label2
            //
            this.label2.Location = new System.Drawing.Point(124, 26);
            this.label2.Name = "label2";
            this.label2.Size = new System.Drawing.Size(24, 17);
            this.label2.TabIndex = 2;
            this.label2.Text = "Y1";
            //
            // numericUpDownY1
            //
            this.numericUpDownY1.Increment = new decimal(new int[] { 8, 0, 0, 0 });
            this.numericUpDownY1.Location = new System.Drawing.Point(152, 23);
            this.numericUpDownY1.Name = "numericUpDownY1";
            this.numericUpDownY1.Size = new System.Drawing.Size(70, 23);
            this.numericUpDownY1.TabIndex = 3;
            this.numericUpDownY1.ValueChanged += new System.EventHandler(this.OnRegionChanged);
            //
            // label3
            //
            this.label3.Location = new System.Drawing.Point(12, 55);
            this.label3.Name = "label3";
            this.label3.Size = new System.Drawing.Size(24, 17);
            this.label3.TabIndex = 4;
            this.label3.Text = "X2";
            //
            // numericUpDownX2
            //
            this.numericUpDownX2.Increment = new decimal(new int[] { 8, 0, 0, 0 });
            this.numericUpDownX2.Location = new System.Drawing.Point(40, 52);
            this.numericUpDownX2.Name = "numericUpDownX2";
            this.numericUpDownX2.Size = new System.Drawing.Size(70, 23);
            this.numericUpDownX2.TabIndex = 5;
            this.numericUpDownX2.ValueChanged += new System.EventHandler(this.OnRegionChanged);
            //
            // label4
            //
            this.label4.Location = new System.Drawing.Point(124, 55);
            this.label4.Name = "label4";
            this.label4.Size = new System.Drawing.Size(24, 17);
            this.label4.TabIndex = 6;
            this.label4.Text = "Y2";
            //
            // numericUpDownY2
            //
            this.numericUpDownY2.Increment = new decimal(new int[] { 8, 0, 0, 0 });
            this.numericUpDownY2.Location = new System.Drawing.Point(152, 52);
            this.numericUpDownY2.Name = "numericUpDownY2";
            this.numericUpDownY2.Size = new System.Drawing.Size(70, 23);
            this.numericUpDownY2.TabIndex = 7;
            this.numericUpDownY2.ValueChanged += new System.EventHandler(this.OnRegionChanged);
            //
            // groupBoxTo
            //
            this.groupBoxTo.Controls.Add(this.label6);
            this.groupBoxTo.Controls.Add(this.numericUpDownToX1);
            this.groupBoxTo.Controls.Add(this.label7);
            this.groupBoxTo.Controls.Add(this.numericUpDownToY1);
            this.groupBoxTo.Controls.Add(this.labelZAdjust);
            this.groupBoxTo.Controls.Add(this.numericUpDownZ);
            this.groupBoxTo.Controls.Add(this.checkBoxZClamp);
            this.groupBoxTo.Controls.Add(this.labelZRange);
            this.groupBoxTo.Location = new System.Drawing.Point(10, 404);
            this.groupBoxTo.Name = "groupBoxTo";
            this.groupBoxTo.Size = new System.Drawing.Size(310, 160);
            this.groupBoxTo.TabIndex = 3;
            this.groupBoxTo.TabStop = false;
            this.groupBoxTo.Text = "To position, in this map\'s tiles";
            //
            // label6
            //
            this.label6.Location = new System.Drawing.Point(12, 26);
            this.label6.Name = "label6";
            this.label6.Size = new System.Drawing.Size(24, 17);
            this.label6.TabIndex = 0;
            this.label6.Text = "X";
            //
            // numericUpDownToX1
            //
            this.numericUpDownToX1.Increment = new decimal(new int[] { 8, 0, 0, 0 });
            this.numericUpDownToX1.Location = new System.Drawing.Point(40, 23);
            this.numericUpDownToX1.Name = "numericUpDownToX1";
            this.numericUpDownToX1.Size = new System.Drawing.Size(70, 23);
            this.numericUpDownToX1.TabIndex = 1;
            this.numericUpDownToX1.ValueChanged += new System.EventHandler(this.OnRegionChanged);
            //
            // label7
            //
            this.label7.Location = new System.Drawing.Point(124, 26);
            this.label7.Name = "label7";
            this.label7.Size = new System.Drawing.Size(24, 17);
            this.label7.TabIndex = 2;
            this.label7.Text = "Y";
            //
            // numericUpDownToY1
            //
            this.numericUpDownToY1.Increment = new decimal(new int[] { 8, 0, 0, 0 });
            this.numericUpDownToY1.Location = new System.Drawing.Point(152, 23);
            this.numericUpDownToY1.Name = "numericUpDownToY1";
            this.numericUpDownToY1.Size = new System.Drawing.Size(70, 23);
            this.numericUpDownToY1.TabIndex = 3;
            this.numericUpDownToY1.ValueChanged += new System.EventHandler(this.OnRegionChanged);
            //
            // labelZAdjust
            //
            this.labelZAdjust.Location = new System.Drawing.Point(12, 55);
            this.labelZAdjust.Name = "labelZAdjust";
            this.labelZAdjust.Size = new System.Drawing.Size(60, 17);
            this.labelZAdjust.TabIndex = 4;
            this.labelZAdjust.Text = "Z adjust";
            //
            // numericUpDownZ
            //
            this.numericUpDownZ.Location = new System.Drawing.Point(76, 52);
            this.numericUpDownZ.Maximum = new decimal(new int[] { 255, 0, 0, 0 });
            this.numericUpDownZ.Minimum = new decimal(new int[] { 255, 0, 0, -2147483648 });
            this.numericUpDownZ.Name = "numericUpDownZ";
            this.numericUpDownZ.Size = new System.Drawing.Size(70, 23);
            this.numericUpDownZ.TabIndex = 5;
            this.numericUpDownZ.ValueChanged += new System.EventHandler(this.OnRegionChanged);
            //
            // checkBoxZClamp
            //
            this.checkBoxZClamp.Location = new System.Drawing.Point(12, 80);
            this.checkBoxZClamp.Name = "checkBoxZClamp";
            this.checkBoxZClamp.Size = new System.Drawing.Size(288, 21);
            this.checkBoxZClamp.TabIndex = 6;
            this.checkBoxZClamp.Text = "hold what passes the limit";
            this.checkBoxZClamp.UseVisualStyleBackColor = true;
            this.checkBoxZClamp.CheckedChanged += new System.EventHandler(this.OnRegionChanged);
            //
            // labelZRange
            //
            this.labelZRange.Location = new System.Drawing.Point(12, 106);
            this.labelZRange.Name = "labelZRange";
            this.labelZRange.Size = new System.Drawing.Size(288, 48);
            this.labelZRange.TabIndex = 7;
            //
            // textBoxPreview
            //
            this.textBoxPreview.BackColor = System.Drawing.SystemColors.Control;
            this.textBoxPreview.BorderStyle = System.Windows.Forms.BorderStyle.None;
            this.textBoxPreview.Location = new System.Drawing.Point(14, 572);
            this.textBoxPreview.Multiline = true;
            this.textBoxPreview.Name = "textBoxPreview";
            this.textBoxPreview.ReadOnly = true;
            this.textBoxPreview.ScrollBars = System.Windows.Forms.ScrollBars.None;
            this.textBoxPreview.Size = new System.Drawing.Size(306, 56);
            this.textBoxPreview.TabIndex = 4;
            this.textBoxPreview.TabStop = false;
            //
            // tableLayoutPreview
            //
            this.tableLayoutPreview.ColumnCount = 2;
            this.tableLayoutPreview.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 50F));
            this.tableLayoutPreview.ColumnStyles.Add(new System.Windows.Forms.ColumnStyle(System.Windows.Forms.SizeType.Percent, 50F));
            this.tableLayoutPreview.Controls.Add(this.panelSourceHeader, 0, 0);
            this.tableLayoutPreview.Controls.Add(this.previewSource, 0, 1);
            this.tableLayoutPreview.Controls.Add(this.labelSourceHover, 0, 2);
            this.tableLayoutPreview.Controls.Add(this.panelTargetHeader, 1, 0);
            this.tableLayoutPreview.Controls.Add(this.previewTarget, 1, 1);
            this.tableLayoutPreview.Controls.Add(this.labelTargetHover, 1, 2);
            this.tableLayoutPreview.Controls.Add(this.panelPreviewOptions, 0, 3);
            this.tableLayoutPreview.Dock = System.Windows.Forms.DockStyle.Fill;
            this.tableLayoutPreview.Location = new System.Drawing.Point(340, 0);
            this.tableLayoutPreview.Name = "tableLayoutPreview";
            this.tableLayoutPreview.Padding = new System.Windows.Forms.Padding(6, 8, 12, 4);
            this.tableLayoutPreview.RowCount = 4;
            this.tableLayoutPreview.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 32F));
            this.tableLayoutPreview.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Percent, 100F));
            this.tableLayoutPreview.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 22F));
            this.tableLayoutPreview.RowStyles.Add(new System.Windows.Forms.RowStyle(System.Windows.Forms.SizeType.Absolute, 52F));
            this.tableLayoutPreview.Size = new System.Drawing.Size(940, 656);
            this.tableLayoutPreview.TabIndex = 1;
            //
            // panelSourceHeader
            //
            this.panelSourceHeader.Controls.Add(this.labelSourcePreview);
            this.panelSourceHeader.Controls.Add(this.buttonSourceFitRegion);
            this.panelSourceHeader.Controls.Add(this.buttonSourceWholeMap);
            this.panelSourceHeader.Dock = System.Windows.Forms.DockStyle.Fill;
            this.panelSourceHeader.Location = new System.Drawing.Point(9, 8);
            this.panelSourceHeader.Margin = new System.Windows.Forms.Padding(3, 0, 3, 0);
            this.panelSourceHeader.Name = "panelSourceHeader";
            this.panelSourceHeader.Size = new System.Drawing.Size(455, 32);
            this.panelSourceHeader.TabIndex = 0;
            //
            // labelSourcePreview
            //
            this.labelSourcePreview.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left) | System.Windows.Forms.AnchorStyles.Right)));
            this.labelSourcePreview.AutoEllipsis = true;
            this.labelSourcePreview.Location = new System.Drawing.Point(0, 9);
            this.labelSourcePreview.Name = "labelSourcePreview";
            this.labelSourcePreview.Size = new System.Drawing.Size(275, 17);
            this.labelSourcePreview.TabIndex = 0;
            this.labelSourcePreview.Text = "From - drag to choose the region";
            //
            // buttonSourceFitRegion
            //
            this.buttonSourceFitRegion.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
            this.buttonSourceFitRegion.Location = new System.Drawing.Point(281, 3);
            this.buttonSourceFitRegion.Name = "buttonSourceFitRegion";
            this.buttonSourceFitRegion.Size = new System.Drawing.Size(84, 26);
            this.buttonSourceFitRegion.TabIndex = 1;
            this.buttonSourceFitRegion.Text = "Fit region";
            this.buttonSourceFitRegion.UseVisualStyleBackColor = true;
            this.buttonSourceFitRegion.Click += new System.EventHandler(this.OnClickSourceFitRegion);
            //
            // buttonSourceWholeMap
            //
            this.buttonSourceWholeMap.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
            this.buttonSourceWholeMap.Location = new System.Drawing.Point(371, 3);
            this.buttonSourceWholeMap.Name = "buttonSourceWholeMap";
            this.buttonSourceWholeMap.Size = new System.Drawing.Size(84, 26);
            this.buttonSourceWholeMap.TabIndex = 2;
            this.buttonSourceWholeMap.Text = "Whole map";
            this.buttonSourceWholeMap.UseVisualStyleBackColor = true;
            this.buttonSourceWholeMap.Click += new System.EventHandler(this.OnClickSourceWholeMap);
            //
            // previewSource
            //
            this.previewSource.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            this.previewSource.Dock = System.Windows.Forms.DockStyle.Fill;
            this.previewSource.Location = new System.Drawing.Point(9, 43);
            this.previewSource.Name = "previewSource";
            this.previewSource.Size = new System.Drawing.Size(455, 532);
            this.previewSource.TabIndex = 1;
            //
            // labelSourceHover
            //
            this.labelSourceHover.Dock = System.Windows.Forms.DockStyle.Fill;
            this.labelSourceHover.Location = new System.Drawing.Point(9, 578);
            this.labelSourceHover.Margin = new System.Windows.Forms.Padding(3, 0, 3, 0);
            this.labelSourceHover.Name = "labelSourceHover";
            this.labelSourceHover.Size = new System.Drawing.Size(455, 22);
            this.labelSourceHover.TabIndex = 2;
            this.labelSourceHover.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            //
            // panelTargetHeader
            //
            this.panelTargetHeader.Controls.Add(this.labelTargetPreview);
            this.panelTargetHeader.Controls.Add(this.buttonTargetFitRegion);
            this.panelTargetHeader.Controls.Add(this.buttonTargetWholeMap);
            this.panelTargetHeader.Dock = System.Windows.Forms.DockStyle.Fill;
            this.panelTargetHeader.Location = new System.Drawing.Point(470, 8);
            this.panelTargetHeader.Margin = new System.Windows.Forms.Padding(3, 0, 3, 0);
            this.panelTargetHeader.Name = "panelTargetHeader";
            this.panelTargetHeader.Size = new System.Drawing.Size(455, 32);
            this.panelTargetHeader.TabIndex = 3;
            //
            // labelTargetPreview
            //
            this.labelTargetPreview.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left) | System.Windows.Forms.AnchorStyles.Right)));
            this.labelTargetPreview.AutoEllipsis = true;
            this.labelTargetPreview.Location = new System.Drawing.Point(0, 9);
            this.labelTargetPreview.Name = "labelTargetPreview";
            this.labelTargetPreview.Size = new System.Drawing.Size(275, 17);
            this.labelTargetPreview.TabIndex = 0;
            this.labelTargetPreview.Text = "To - drag to place it";
            //
            // buttonTargetFitRegion
            //
            this.buttonTargetFitRegion.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
            this.buttonTargetFitRegion.Location = new System.Drawing.Point(281, 3);
            this.buttonTargetFitRegion.Name = "buttonTargetFitRegion";
            this.buttonTargetFitRegion.Size = new System.Drawing.Size(84, 26);
            this.buttonTargetFitRegion.TabIndex = 1;
            this.buttonTargetFitRegion.Text = "Fit region";
            this.buttonTargetFitRegion.UseVisualStyleBackColor = true;
            this.buttonTargetFitRegion.Click += new System.EventHandler(this.OnClickTargetFitRegion);
            //
            // buttonTargetWholeMap
            //
            this.buttonTargetWholeMap.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
            this.buttonTargetWholeMap.Location = new System.Drawing.Point(371, 3);
            this.buttonTargetWholeMap.Name = "buttonTargetWholeMap";
            this.buttonTargetWholeMap.Size = new System.Drawing.Size(84, 26);
            this.buttonTargetWholeMap.TabIndex = 2;
            this.buttonTargetWholeMap.Text = "Whole map";
            this.buttonTargetWholeMap.UseVisualStyleBackColor = true;
            this.buttonTargetWholeMap.Click += new System.EventHandler(this.OnClickTargetWholeMap);
            //
            // previewTarget
            //
            this.previewTarget.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            this.previewTarget.Dock = System.Windows.Forms.DockStyle.Fill;
            this.previewTarget.Location = new System.Drawing.Point(470, 43);
            this.previewTarget.Name = "previewTarget";
            this.previewTarget.Size = new System.Drawing.Size(455, 532);
            this.previewTarget.TabIndex = 4;
            //
            // labelTargetHover
            //
            this.labelTargetHover.Dock = System.Windows.Forms.DockStyle.Fill;
            this.labelTargetHover.Location = new System.Drawing.Point(470, 578);
            this.labelTargetHover.Margin = new System.Windows.Forms.Padding(3, 0, 3, 0);
            this.labelTargetHover.Name = "labelTargetHover";
            this.labelTargetHover.Size = new System.Drawing.Size(455, 22);
            this.labelTargetHover.TabIndex = 5;
            this.labelTargetHover.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            //
            // panelPreviewOptions
            //
            this.tableLayoutPreview.SetColumnSpan(this.panelPreviewOptions, 2);
            this.panelPreviewOptions.Controls.Add(this.checkBoxPreviewStatics);
            this.panelPreviewOptions.Controls.Add(this.checkBoxPreviewOverlay);
            this.panelPreviewOptions.Controls.Add(this.labelHint);
            this.panelPreviewOptions.Dock = System.Windows.Forms.DockStyle.Fill;
            this.panelPreviewOptions.Location = new System.Drawing.Point(9, 600);
            this.panelPreviewOptions.Margin = new System.Windows.Forms.Padding(3, 0, 3, 0);
            this.panelPreviewOptions.Name = "panelPreviewOptions";
            this.panelPreviewOptions.Size = new System.Drawing.Size(916, 52);
            this.panelPreviewOptions.TabIndex = 6;
            //
            // checkBoxPreviewStatics
            //
            this.checkBoxPreviewStatics.Location = new System.Drawing.Point(0, 4);
            this.checkBoxPreviewStatics.Name = "checkBoxPreviewStatics";
            this.checkBoxPreviewStatics.Size = new System.Drawing.Size(120, 21);
            this.checkBoxPreviewStatics.TabIndex = 0;
            this.checkBoxPreviewStatics.Text = "Show statics";
            this.checkBoxPreviewStatics.UseVisualStyleBackColor = true;
            this.checkBoxPreviewStatics.CheckedChanged += new System.EventHandler(this.OnPreviewOptionChanged);
            //
            // checkBoxPreviewOverlay
            //
            this.checkBoxPreviewOverlay.Location = new System.Drawing.Point(128, 4);
            this.checkBoxPreviewOverlay.Name = "checkBoxPreviewOverlay";
            this.checkBoxPreviewOverlay.Size = new System.Drawing.Size(230, 21);
            this.checkBoxPreviewOverlay.TabIndex = 1;
            this.checkBoxPreviewOverlay.Text = "Show the piece in place";
            this.checkBoxPreviewOverlay.UseVisualStyleBackColor = true;
            this.checkBoxPreviewOverlay.CheckedChanged += new System.EventHandler(this.OnPreviewOptionChanged);
            //
            // labelHint
            //
            this.labelHint.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left) | System.Windows.Forms.AnchorStyles.Right)));
            this.labelHint.AutoEllipsis = true;
            this.labelHint.Location = new System.Drawing.Point(2, 30);
            this.labelHint.Name = "labelHint";
            this.labelHint.Size = new System.Drawing.Size(912, 17);
            this.labelHint.TabIndex = 2;
            this.labelHint.Text = "left drag: draw, move or resize the region  -  right or middle drag: pan  -  wheel: zoom  -  double click: fit";
            //
            // panelBottom
            //
            this.panelBottom.Controls.Add(this.progressBar1);
            this.panelBottom.Controls.Add(this.labelStatus);
            this.panelBottom.Controls.Add(this.buttonCopy);
            this.panelBottom.Controls.Add(this.buttonCancel);
            this.panelBottom.Controls.Add(this.buttonClose);
            this.panelBottom.Dock = System.Windows.Forms.DockStyle.Bottom;
            this.panelBottom.Location = new System.Drawing.Point(0, 656);
            this.panelBottom.Name = "panelBottom";
            this.panelBottom.Size = new System.Drawing.Size(1280, 64);
            this.panelBottom.TabIndex = 2;
            //
            // progressBar1
            //
            this.progressBar1.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left) | System.Windows.Forms.AnchorStyles.Right)));
            this.progressBar1.Location = new System.Drawing.Point(12, 10);
            this.progressBar1.Name = "progressBar1";
            this.progressBar1.Size = new System.Drawing.Size(996, 18);
            this.progressBar1.TabIndex = 0;
            //
            // labelStatus
            //
            this.labelStatus.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left) | System.Windows.Forms.AnchorStyles.Right)));
            this.labelStatus.AutoEllipsis = true;
            this.labelStatus.Location = new System.Drawing.Point(12, 34);
            this.labelStatus.Name = "labelStatus";
            this.labelStatus.Size = new System.Drawing.Size(996, 17);
            this.labelStatus.TabIndex = 1;
            //
            // buttonCopy
            //
            this.buttonCopy.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
            this.buttonCopy.Location = new System.Drawing.Point(1020, 18);
            this.buttonCopy.Name = "buttonCopy";
            this.buttonCopy.Size = new System.Drawing.Size(80, 28);
            this.buttonCopy.TabIndex = 2;
            this.buttonCopy.Text = "Copy";
            this.buttonCopy.UseVisualStyleBackColor = true;
            this.buttonCopy.Click += new System.EventHandler(this.OnClickCopy);
            //
            // buttonCancel
            //
            this.buttonCancel.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
            this.buttonCancel.Enabled = false;
            this.buttonCancel.Location = new System.Drawing.Point(1108, 18);
            this.buttonCancel.Name = "buttonCancel";
            this.buttonCancel.Size = new System.Drawing.Size(72, 28);
            this.buttonCancel.TabIndex = 3;
            this.buttonCancel.Text = "Cancel";
            this.buttonCancel.UseVisualStyleBackColor = true;
            this.buttonCancel.Click += new System.EventHandler(this.OnClickCancel);
            //
            // buttonClose
            //
            this.buttonClose.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right)));
            this.buttonClose.DialogResult = System.Windows.Forms.DialogResult.Cancel;
            this.buttonClose.Location = new System.Drawing.Point(1188, 18);
            this.buttonClose.Name = "buttonClose";
            this.buttonClose.Size = new System.Drawing.Size(80, 28);
            this.buttonClose.TabIndex = 4;
            this.buttonClose.Text = "Close";
            this.buttonClose.UseVisualStyleBackColor = true;
            this.buttonClose.Click += new System.EventHandler(this.OnClickClose);
            //
            // worker
            //
            this.worker.WorkerSupportsCancellation = true;
            this.worker.DoWork += new System.ComponentModel.DoWorkEventHandler(this.OnWorkerDoWork);
            this.worker.RunWorkerCompleted += new System.ComponentModel.RunWorkerCompletedEventHandler(this.OnWorkerCompleted);
            //
            // MapReplaceForm
            //
            this.AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.CancelButton = this.buttonClose;
            this.ClientSize = new System.Drawing.Size(1280, 720);
            this.Controls.Add(this.tableLayoutPreview);
            this.Controls.Add(this.panelOptions);
            this.Controls.Add(this.panelBottom);
            this.DoubleBuffered = true;
            this.FormBorderStyle = System.Windows.Forms.FormBorderStyle.Sizable;
            this.MinimizeBox = false;
            this.MinimumSize = new System.Drawing.Size(960, 600);
            this.Name = "MapReplaceForm";
            this.ShowInTaskbar = false;
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterParent;
            this.Text = "Map and Statics Copy";
            this.panelOptions.ResumeLayout(false);
            this.panelOptions.PerformLayout();
            this.groupBoxSource.ResumeLayout(false);
            this.groupBoxSource.PerformLayout();
            this.groupBoxWhat.ResumeLayout(false);
            this.groupBoxFrom.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.numericUpDownX1)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numericUpDownY1)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numericUpDownX2)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numericUpDownY2)).EndInit();
            this.groupBoxTo.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.numericUpDownToX1)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numericUpDownToY1)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numericUpDownZ)).EndInit();
            this.tableLayoutPreview.ResumeLayout(false);
            this.panelSourceHeader.ResumeLayout(false);
            this.panelTargetHeader.ResumeLayout(false);
            this.panelPreviewOptions.ResumeLayout(false);
            this.panelBottom.ResumeLayout(false);
            this.ResumeLayout(false);

        }

        #endregion

        private System.ComponentModel.BackgroundWorker worker;
        private System.Windows.Forms.Panel panelOptions;
        private System.Windows.Forms.Panel panelBottom;
        private System.Windows.Forms.TableLayoutPanel tableLayoutPreview;
        private System.Windows.Forms.Panel panelSourceHeader;
        private System.Windows.Forms.Panel panelTargetHeader;
        private System.Windows.Forms.Panel panelPreviewOptions;
        private System.Windows.Forms.Button buttonSourceFitRegion;
        private System.Windows.Forms.Button buttonSourceWholeMap;
        private System.Windows.Forms.Button buttonTargetFitRegion;
        private System.Windows.Forms.Button buttonTargetWholeMap;
        private System.Windows.Forms.Label labelSourceHover;
        private System.Windows.Forms.Label labelTargetHover;
        private System.Windows.Forms.Label labelHint;
        private System.Windows.Forms.Button buttonBrowse;
        private System.Windows.Forms.Button buttonCancel;
        private System.Windows.Forms.Button buttonClose;
        private System.Windows.Forms.Button buttonCopy;
        private System.Windows.Forms.CheckBox RemoveDupl;
        private System.Windows.Forms.CheckBox checkBoxDuplicatesHue;
        private System.Windows.Forms.CheckBox checkBoxMap;
        private System.Windows.Forms.CheckBox checkBoxStatics;
        private System.Windows.Forms.ComboBox comboBoxMapFormat;
        private System.Windows.Forms.ComboBox comboBoxMapID;
        private System.Windows.Forms.GroupBox groupBoxFrom;
        private System.Windows.Forms.Label labelZAdjust;
        private System.Windows.Forms.NumericUpDown numericUpDownZ;
        private System.Windows.Forms.CheckBox checkBoxZClamp;
        private System.Windows.Forms.Label labelZRange;
        private System.Windows.Forms.GroupBox groupBoxSource;
        private System.Windows.Forms.GroupBox groupBoxTo;
        private System.Windows.Forms.GroupBox groupBoxWhat;
        private System.Windows.Forms.Label label1;
        private System.Windows.Forms.Label label2;
        private System.Windows.Forms.Label label3;
        private System.Windows.Forms.Label label4;
        private System.Windows.Forms.Label label6;
        private System.Windows.Forms.Label label7;
        private System.Windows.Forms.Label labelDetected;
        private System.Windows.Forms.Label labelFolder;
        private System.Windows.Forms.Label labelMap;
        private System.Windows.Forms.Label labelMapFormat;
        private System.Windows.Forms.Label labelSizeWarning;
        private System.Windows.Forms.Label labelStatus;
        private System.Windows.Forms.NumericUpDown numericUpDownToX1;
        private System.Windows.Forms.NumericUpDown numericUpDownToY1;
        private System.Windows.Forms.NumericUpDown numericUpDownX1;
        private System.Windows.Forms.NumericUpDown numericUpDownX2;
        private System.Windows.Forms.NumericUpDown numericUpDownY1;
        private System.Windows.Forms.NumericUpDown numericUpDownY2;
        private System.Windows.Forms.ProgressBar progressBar1;
        private System.Windows.Forms.TextBox textBoxFolder;
        private System.Windows.Forms.CheckBox checkBoxPreviewOverlay;
        private System.Windows.Forms.CheckBox checkBoxPreviewStatics;
        private System.Windows.Forms.Label labelSourcePreview;
        private System.Windows.Forms.Label labelTargetPreview;
        private System.Windows.Forms.TextBox textBoxPreview;
        private UoFiddler.Controls.UserControls.MapRegionPreview previewSource;
        private UoFiddler.Controls.UserControls.MapRegionPreview previewTarget;
    }
}
