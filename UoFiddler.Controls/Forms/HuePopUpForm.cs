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
using System.Drawing;
using System.Windows.Forms;
using Ultima;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.UserControls;

namespace UoFiddler.Controls.Forms
{
    public partial class HuePopUpForm : Form
    {
        private readonly HuesControl _control;
        private readonly Action<int> _changeHueAction;

        /// <param name="client">The client whose hues are listed.</param>
        public HuePopUpForm(UltimaClient client, Action<int> changeHueAction, int hue, AppPaths paths,
            AppSettings appSettings, ProfileSettings settings, FileChangeTracker changes, AppEvents events)
        {
            InitializeComponent();

            // Created here rather than in the designer: it needs the client.
            _control = new HuesControl(client, paths, appSettings, settings, changes, events)
            {
                Dock = DockStyle.Fill,
                ForeColor = SystemColors.ControlText,
                Location = new Point(0, 0),
                Margin = new Padding(5, 3, 5, 3),
                Name = "control",
                Padding = new Padding(1),
                Size = new Size(614, 314),
                TabIndex = 1
            };
            SuspendLayout();
            Controls.Add(_control);
            _control.BringToFront();
            ResumeLayout(true);

            Icon = AppIcon.Get();

            _control.HuesEditable = false;

            _changeHueAction = changeHueAction;

            if ((hue & 0x8000) != 0)
            {
                hue ^= 0x8000;
                HueOnlyGray.Checked = true;
            }

            if (hue != 0)
            {
                _control.Selected = hue;
            }
        }

        private void Click_OK(object sender, EventArgs e)
        {
            int selected = _control.Selected;
            if (selected < 0)
            {
                // The name filter hides every hue: nothing to apply
                return;
            }

            if (HueOnlyGray.Checked)
            {
                selected ^= 0x8000;
            }

            _changeHueAction(selected);

            Close();
        }

        private void OnClick_Clear(object sender, EventArgs e)
        {
            _changeHueAction(-1);

            Close();
        }
    }
}