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
using Ultima.Gdi;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;

namespace UoFiddler.Controls.Forms
{
    public partial class FontTextForm : Form
    {
        private readonly UltimaClient _client;
        private readonly AppSettings _appSettings;
        private readonly int _type;
        private readonly int _font;

        public FontTextForm(UltimaClient client, int type, int font, AppSettings appSettings)
        {
            ArgumentNullException.ThrowIfNull(appSettings);

            _appSettings = appSettings;

            InitializeComponent();
            Icon = AppIcon.Get();
            TopMost = true;
            _client = client;
            _type = type;
            _font = font;
            pictureBox1.BackColor = _appSettings.DarkMode ? Color.LightGray : Color.White;
            Text = _type == 1
                ? $"Unicode Font: {font}"
                : $"ASCII Font: {font}";
            Disposed += (_, _) => pictureBox1.Image?.Dispose();
        }

        private void OnTextChange(object sender, EventArgs e)
        {
            // Both return a new bitmap per call: dispose the one it replaces.
            Image old = pictureBox1.Image;
            pictureBox1.Image = _type == 1
                ? _client.UnicodeFonts.WriteText(_font, textBox1.Text).ToBitmap()
                : _client.AsciiFonts.DrawText(_font, textBox1.Text).ToBitmap();
            old?.Dispose();
        }
    }
}
