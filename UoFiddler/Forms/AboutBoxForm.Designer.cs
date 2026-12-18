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

namespace UoFiddler.Forms
{
    partial class AboutBoxForm
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(AboutBoxForm));
            panelHeader = new HeaderPanel();
            pictureBoxCorpse = new System.Windows.Forms.PictureBox();
            labelTitle = new System.Windows.Forms.Label();
            labelVersion = new System.Windows.Forms.Label();
            linkLabelHomepage = new System.Windows.Forms.LinkLabel();
            panelContent = new System.Windows.Forms.Panel();
            tabControlAbout = new System.Windows.Forms.TabControl();
            tabPageWhatsNew = new System.Windows.Forms.TabPage();
            richTextBoxWhatsNew = new System.Windows.Forms.RichTextBox();
            tabPageCredits = new System.Windows.Forms.TabPage();
            richTextBoxCredits = new System.Windows.Forms.RichTextBox();
            panelBottom = new System.Windows.Forms.Panel();
            checkBoxFormState = new System.Windows.Forms.CheckBox();
            checkBoxCheckOnStart = new System.Windows.Forms.CheckBox();
            buttonCheckUpdate = new System.Windows.Forms.Button();
            buttonClose = new System.Windows.Forms.Button();
            panelHeader.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)pictureBoxCorpse).BeginInit();
            panelContent.SuspendLayout();
            tabControlAbout.SuspendLayout();
            tabPageWhatsNew.SuspendLayout();
            tabPageCredits.SuspendLayout();
            panelBottom.SuspendLayout();
            SuspendLayout();
            //
            // panelHeader
            //
            panelHeader.BackColor = System.Drawing.Color.FromArgb(50, 41, 26);
            panelHeader.Controls.Add(pictureBoxCorpse);
            panelHeader.Controls.Add(labelTitle);
            panelHeader.Controls.Add(labelVersion);
            panelHeader.Controls.Add(linkLabelHomepage);
            panelHeader.Dock = System.Windows.Forms.DockStyle.Top;
            panelHeader.Location = new System.Drawing.Point(6, 6);
            panelHeader.Name = "panelHeader";
            panelHeader.Size = new System.Drawing.Size(508, 84);
            panelHeader.TabIndex = 0;
            panelHeader.Paint += OnPaintHeader;
            //
            // pictureBoxCorpse
            //
            pictureBoxCorpse.BackColor = System.Drawing.Color.Transparent;
            pictureBoxCorpse.Location = new System.Drawing.Point(12, 10);
            pictureBoxCorpse.Name = "pictureBoxCorpse";
            pictureBoxCorpse.Size = new System.Drawing.Size(64, 64);
            pictureBoxCorpse.SizeMode = System.Windows.Forms.PictureBoxSizeMode.CenterImage;
            pictureBoxCorpse.TabIndex = 0;
            pictureBoxCorpse.TabStop = false;
            pictureBoxCorpse.Click += OnClickCorpse;
            //
            // labelTitle
            //
            labelTitle.AutoSize = true;
            labelTitle.BackColor = System.Drawing.Color.Transparent;
            labelTitle.Font = new System.Drawing.Font("Georgia", 18F, System.Drawing.FontStyle.Bold);
            labelTitle.ForeColor = System.Drawing.Color.FromArgb(233, 199, 123);
            labelTitle.Location = new System.Drawing.Point(86, 8);
            labelTitle.Name = "labelTitle";
            labelTitle.Size = new System.Drawing.Size(150, 29);
            labelTitle.TabIndex = 1;
            labelTitle.Text = "UO Fiddler";
            //
            // labelVersion
            //
            labelVersion.AutoSize = true;
            labelVersion.BackColor = System.Drawing.Color.Transparent;
            labelVersion.ForeColor = System.Drawing.Color.FromArgb(233, 199, 123);
            labelVersion.Location = new System.Drawing.Point(90, 40);
            labelVersion.Name = "labelVersion";
            labelVersion.Size = new System.Drawing.Size(45, 15);
            labelVersion.TabIndex = 2;
            labelVersion.Text = "Version";
            //
            // linkLabelHomepage
            //
            linkLabelHomepage.ActiveLinkColor = System.Drawing.Color.FromArgb(233, 199, 123);
            linkLabelHomepage.AutoSize = true;
            linkLabelHomepage.BackColor = System.Drawing.Color.Transparent;
            linkLabelHomepage.LinkColor = System.Drawing.Color.FromArgb(233, 199, 123);
            linkLabelHomepage.Location = new System.Drawing.Point(90, 58);
            linkLabelHomepage.Name = "linkLabelHomepage";
            linkLabelHomepage.Size = new System.Drawing.Size(139, 15);
            linkLabelHomepage.TabIndex = 3;
            linkLabelHomepage.TabStop = true;
            linkLabelHomepage.Text = "uofiddler.polserver.com";
            linkLabelHomepage.VisitedLinkColor = System.Drawing.Color.FromArgb(233, 199, 123);
            linkLabelHomepage.LinkClicked += OnClickLink;
            //
            // panelContent
            //
            panelContent.Controls.Add(tabControlAbout);
            panelContent.Dock = System.Windows.Forms.DockStyle.Fill;
            panelContent.Location = new System.Drawing.Point(6, 90);
            panelContent.Name = "panelContent";
            panelContent.Padding = new System.Windows.Forms.Padding(8, 8, 8, 0);
            panelContent.Size = new System.Drawing.Size(508, 420);
            panelContent.TabIndex = 1;
            //
            // tabControlAbout
            //
            tabControlAbout.Controls.Add(tabPageWhatsNew);
            tabControlAbout.Controls.Add(tabPageCredits);
            tabControlAbout.Dock = System.Windows.Forms.DockStyle.Fill;
            tabControlAbout.Location = new System.Drawing.Point(8, 8);
            tabControlAbout.Name = "tabControlAbout";
            tabControlAbout.SelectedIndex = 0;
            tabControlAbout.Size = new System.Drawing.Size(492, 412);
            tabControlAbout.TabIndex = 0;
            //
            // tabPageWhatsNew
            //
            tabPageWhatsNew.Controls.Add(richTextBoxWhatsNew);
            tabPageWhatsNew.Location = new System.Drawing.Point(4, 24);
            tabPageWhatsNew.Name = "tabPageWhatsNew";
            tabPageWhatsNew.Padding = new System.Windows.Forms.Padding(3);
            tabPageWhatsNew.Size = new System.Drawing.Size(484, 384);
            tabPageWhatsNew.TabIndex = 0;
            tabPageWhatsNew.Text = "What's New";
            tabPageWhatsNew.UseVisualStyleBackColor = true;
            //
            // richTextBoxWhatsNew
            //
            richTextBoxWhatsNew.BorderStyle = System.Windows.Forms.BorderStyle.None;
            richTextBoxWhatsNew.Dock = System.Windows.Forms.DockStyle.Fill;
            richTextBoxWhatsNew.Location = new System.Drawing.Point(3, 3);
            richTextBoxWhatsNew.Name = "richTextBoxWhatsNew";
            richTextBoxWhatsNew.ReadOnly = true;
            richTextBoxWhatsNew.Size = new System.Drawing.Size(478, 378);
            richTextBoxWhatsNew.TabIndex = 0;
            richTextBoxWhatsNew.Text = resources.GetString("richTextBoxWhatsNew.Text");
            //
            // tabPageCredits
            //
            tabPageCredits.Controls.Add(richTextBoxCredits);
            tabPageCredits.Location = new System.Drawing.Point(4, 24);
            tabPageCredits.Name = "tabPageCredits";
            tabPageCredits.Padding = new System.Windows.Forms.Padding(3);
            tabPageCredits.Size = new System.Drawing.Size(484, 384);
            tabPageCredits.TabIndex = 1;
            tabPageCredits.Text = "Credits";
            tabPageCredits.UseVisualStyleBackColor = true;
            //
            // richTextBoxCredits
            //
            richTextBoxCredits.BorderStyle = System.Windows.Forms.BorderStyle.None;
            richTextBoxCredits.Dock = System.Windows.Forms.DockStyle.Fill;
            richTextBoxCredits.Location = new System.Drawing.Point(3, 3);
            richTextBoxCredits.Name = "richTextBoxCredits";
            richTextBoxCredits.ReadOnly = true;
            richTextBoxCredits.Size = new System.Drawing.Size(478, 378);
            richTextBoxCredits.TabIndex = 0;
            richTextBoxCredits.Text = "";
            //
            // panelBottom
            //
            panelBottom.Controls.Add(checkBoxFormState);
            panelBottom.Controls.Add(checkBoxCheckOnStart);
            panelBottom.Controls.Add(buttonCheckUpdate);
            panelBottom.Controls.Add(buttonClose);
            panelBottom.Dock = System.Windows.Forms.DockStyle.Bottom;
            panelBottom.Location = new System.Drawing.Point(6, 510);
            panelBottom.Name = "panelBottom";
            panelBottom.Size = new System.Drawing.Size(508, 44);
            panelBottom.TabIndex = 2;
            //
            // checkBoxFormState
            //
            checkBoxFormState.AutoSize = true;
            checkBoxFormState.Location = new System.Drawing.Point(10, 13);
            checkBoxFormState.Name = "checkBoxFormState";
            checkBoxFormState.Size = new System.Drawing.Size(112, 19);
            checkBoxFormState.TabIndex = 0;
            checkBoxFormState.Text = "Store form state";
            checkBoxFormState.UseVisualStyleBackColor = true;
            checkBoxFormState.CheckedChanged += OnChangeFormState;
            //
            // checkBoxCheckOnStart
            //
            checkBoxCheckOnStart.AutoSize = true;
            checkBoxCheckOnStart.Location = new System.Drawing.Point(130, 13);
            checkBoxCheckOnStart.Name = "checkBoxCheckOnStart";
            checkBoxCheckOnStart.Size = new System.Drawing.Size(103, 19);
            checkBoxCheckOnStart.TabIndex = 1;
            checkBoxCheckOnStart.Text = "Check on start";
            checkBoxCheckOnStart.UseVisualStyleBackColor = true;
            checkBoxCheckOnStart.CheckedChanged += OnChangeCheck;
            //
            // buttonCheckUpdate
            //
            buttonCheckUpdate.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right;
            buttonCheckUpdate.Location = new System.Drawing.Point(298, 9);
            buttonCheckUpdate.Name = "buttonCheckUpdate";
            buttonCheckUpdate.Size = new System.Drawing.Size(118, 27);
            buttonCheckUpdate.TabIndex = 2;
            buttonCheckUpdate.Text = "Check for Update";
            buttonCheckUpdate.UseVisualStyleBackColor = true;
            buttonCheckUpdate.Click += OnClickUpdate;
            //
            // buttonClose
            //
            buttonClose.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Right;
            buttonClose.Location = new System.Drawing.Point(422, 9);
            buttonClose.Name = "buttonClose";
            buttonClose.Size = new System.Drawing.Size(78, 27);
            buttonClose.TabIndex = 3;
            buttonClose.Text = "Close";
            buttonClose.UseVisualStyleBackColor = true;
            buttonClose.Click += OnClickClose;
            //
            // AboutBoxForm
            //
            AcceptButton = buttonClose;
            AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            CancelButton = buttonClose;
            ClientSize = new System.Drawing.Size(520, 560);
            Controls.Add(panelContent);
            Controls.Add(panelBottom);
            Controls.Add(panelHeader);
            DoubleBuffered = true;
            MaximizeBox = false;
            MinimizeBox = false;
            MinimumSize = new System.Drawing.Size(536, 599);
            Name = "AboutBoxForm";
            Padding = new System.Windows.Forms.Padding(6);
            ShowInTaskbar = false;
            StartPosition = System.Windows.Forms.FormStartPosition.CenterParent;
            Text = "About UO Fiddler";
            panelHeader.ResumeLayout(false);
            panelHeader.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)pictureBoxCorpse).EndInit();
            panelContent.ResumeLayout(false);
            tabControlAbout.ResumeLayout(false);
            tabPageWhatsNew.ResumeLayout(false);
            tabPageCredits.ResumeLayout(false);
            panelBottom.ResumeLayout(false);
            panelBottom.PerformLayout();
            ResumeLayout(false);
        }

        #endregion

        private HeaderPanel panelHeader;
        private System.Windows.Forms.PictureBox pictureBoxCorpse;
        private System.Windows.Forms.Label labelTitle;
        private System.Windows.Forms.Label labelVersion;
        private System.Windows.Forms.LinkLabel linkLabelHomepage;
        private System.Windows.Forms.Panel panelContent;
        private System.Windows.Forms.TabControl tabControlAbout;
        private System.Windows.Forms.TabPage tabPageWhatsNew;
        private System.Windows.Forms.RichTextBox richTextBoxWhatsNew;
        private System.Windows.Forms.TabPage tabPageCredits;
        private System.Windows.Forms.RichTextBox richTextBoxCredits;
        private System.Windows.Forms.Panel panelBottom;
        private System.Windows.Forms.CheckBox checkBoxFormState;
        private System.Windows.Forms.CheckBox checkBoxCheckOnStart;
        private System.Windows.Forms.Button buttonCheckUpdate;
        private System.Windows.Forms.Button buttonClose;
    }
}
