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
using System.Drawing;
using System.Windows.Forms;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Forms
{
    /// <summary>Read-only list of the keys of every tab, grouped.</summary>
    public partial class KeyboardShortcutsForm : Form
    {
        public KeyboardShortcutsForm(IReadOnlyList<ShortcutRow> rows)
        {
            ArgumentNullException.ThrowIfNull(rows);

            InitializeComponent();

            Icon = AppIcon.Get();

            // Group titles are plain bold rows, not ListView groups: the system draws a group header in a fixed
            // dark blue, which cannot be read on the dark mode background. A row takes the list's own colours.
            Font groupFont = new Font(shortcutsListView.Font, FontStyle.Bold);
            Disposed += (_, _) => groupFont.Dispose();

            string currentGroup = null;
            shortcutsListView.BeginUpdate();
            try
            {
                foreach (ShortcutRow row in rows)
                {
                    if (row.Group != currentGroup)
                    {
                        if (currentGroup != null)
                        {
                            shortcutsListView.Items.Add(new ListViewItem(string.Empty));
                        }

                        currentGroup = row.Group;
                        shortcutsListView.Items.Add(new ListViewItem(row.Group) { Font = groupFont });
                    }

                    ListViewItem item = new ListViewItem(row.Keys);
                    item.SubItems.Add(row.Action);
                    shortcutsListView.Items.Add(item);
                }
            }
            finally
            {
                shortcutsListView.EndUpdate();
            }
        }

        // The window is shown non-modally, where a button's DialogResult does not close the form.
        private void OnClickClose(object sender, EventArgs e)
        {
            Close();
        }
    }
}
