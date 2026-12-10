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
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;

namespace UoFiddler.Controls.Forms
{
    public partial class MapMarkerForm : Form
    {
        private readonly Action<int, int, int, Color, string> _addOverlayAction;

        private readonly ProfileSettings _settings;

        /// <param name="color">The marker colour to start with; the owner passes the one last picked.</param>
        public MapMarkerForm(Action<int, int, int, Color, string> addOverlayAction, int x, int y, int map,
            ProfileSettings settings, Color color)
        {
            ArgumentNullException.ThrowIfNull(settings);

            _settings = settings;

            InitializeComponent();
            Icon = AppIcon.Get();

            _addOverlayAction = addOverlayAction;

            numericUpDown1.Value = x;
            numericUpDown2.Value = y;

            comboBox1.Items.AddRange(_settings.MapNames);
            comboBox1.SelectedIndex = map;

            pictureBox1.BackColor = color;
        }

        /// <summary>
        /// The marker colour currently picked.
        /// </summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Color MarkerColor => pictureBox1.BackColor;

        private void OnClickColor(object sender, EventArgs e)
        {
            if (colorDialog1.ShowDialog() != DialogResult.Cancel)
            {
                pictureBox1.BackColor = colorDialog1.Color;
            }
        }

        private void OnClickSave(object sender, EventArgs e)
        {
            _addOverlayAction(
                (int)numericUpDown1.Value,
                (int)numericUpDown2.Value,
                comboBox1.SelectedIndex,
                pictureBox1.BackColor,
                textBox1.Text);

            Close();
        }
    }
}
