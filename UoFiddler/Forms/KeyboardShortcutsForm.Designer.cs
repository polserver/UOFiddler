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
    partial class KeyboardShortcutsForm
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
            shortcutsListView = new System.Windows.Forms.ListView();
            keysColumnHeader = new System.Windows.Forms.ColumnHeader();
            actionColumnHeader = new System.Windows.Forms.ColumnHeader();
            multiEditorLabel = new System.Windows.Forms.Label();
            buttonClose = new System.Windows.Forms.Button();
            SuspendLayout();
            // 
            // shortcutsListView
            // 
            shortcutsListView.Anchor = (System.Windows.Forms.AnchorStyles)(System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left | System.Windows.Forms.AnchorStyles.Right);
            shortcutsListView.Columns.AddRange(new System.Windows.Forms.ColumnHeader[] { keysColumnHeader, actionColumnHeader });
            shortcutsListView.FullRowSelect = true;
            shortcutsListView.HeaderStyle = System.Windows.Forms.ColumnHeaderStyle.Nonclickable;
            shortcutsListView.Location = new System.Drawing.Point(12, 12);
            shortcutsListView.MultiSelect = false;
            shortcutsListView.Name = "shortcutsListView";
            shortcutsListView.Size = new System.Drawing.Size(460, 386);
            shortcutsListView.TabIndex = 0;
            shortcutsListView.UseCompatibleStateImageBehavior = false;
            shortcutsListView.View = System.Windows.Forms.View.Details;
            // 
            // keysColumnHeader
            // 
            keysColumnHeader.Text = "Keys";
            keysColumnHeader.Width = 130;
            // 
            // actionColumnHeader
            // 
            actionColumnHeader.Text = "Action";
            actionColumnHeader.Width = 300;
            // 
            // multiEditorLabel
            // 
            multiEditorLabel.Anchor = (System.Windows.Forms.AnchorStyles)(System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left);
            multiEditorLabel.AutoSize = true;
            multiEditorLabel.Location = new System.Drawing.Point(12, 413);
            multiEditorLabel.Name = "multiEditorLabel";
            multiEditorLabel.Size = new System.Drawing.Size(347, 15);
            multiEditorLabel.TabIndex = 1;
            multiEditorLabel.Text = "The Multi Editor has its own keys: open its tab and press F1.";
            // 
            // buttonClose
            // 
            buttonClose.Anchor = (System.Windows.Forms.AnchorStyles)(System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right);
            buttonClose.DialogResult = System.Windows.Forms.DialogResult.Cancel;
            buttonClose.Location = new System.Drawing.Point(384, 407);
            buttonClose.Name = "buttonClose";
            buttonClose.Size = new System.Drawing.Size(88, 27);
            buttonClose.TabIndex = 2;
            buttonClose.Text = "Close";
            buttonClose.UseVisualStyleBackColor = true;
            buttonClose.Click += OnClickClose;
            // 
            // KeyboardShortcutsForm
            // 
            AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            CancelButton = buttonClose;
            ClientSize = new System.Drawing.Size(484, 446);
            Controls.Add(buttonClose);
            Controls.Add(multiEditorLabel);
            Controls.Add(shortcutsListView);
            MinimumSize = new System.Drawing.Size(500, 400);
            Name = "KeyboardShortcutsForm";
            ShowInTaskbar = false;
            StartPosition = System.Windows.Forms.FormStartPosition.CenterParent;
            Text = "Keyboard Shortcuts";
            ResumeLayout(false);
            PerformLayout();
        }

        #endregion

        private System.Windows.Forms.ListView shortcutsListView;
        private System.Windows.Forms.ColumnHeader keysColumnHeader;
        private System.Windows.Forms.ColumnHeader actionColumnHeader;
        private System.Windows.Forms.Label multiEditorLabel;
        private System.Windows.Forms.Button buttonClose;
    }
}
