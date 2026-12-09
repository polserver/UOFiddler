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
using System.IO;
using System.Windows.Forms;
using Microsoft.Extensions.Logging;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Forms
{
    /// <summary>
    /// Chooses the profile to open, or names a new one based on an existing profile. It only chooses: the
    /// caller loads <see cref="SourceProfileName"/> and opens the session under <see cref="ProfileName"/>.
    /// </summary>
    public partial class LoadProfileForm : Form
    {
        private readonly string[] _profiles;
        private readonly ILogger<LoadProfileForm> _log;

        public LoadProfileForm(ILogger<LoadProfileForm> logger)
        {
            _log = logger;
            InitializeComponent();

            Icon = Options.GetFiddlerIcon();
            _profiles = GetProfiles();
            _log.LogInformation("Found profiles: {Profiles}", _profiles);

            foreach (string profile in _profiles)
            {
                string name = profile.Substring(8);
                comboBoxLoad.Items.Add(name);
                comboBoxBasedOn.Items.Add(name);
            }

            comboBoxLoad.SelectedIndex = 0;
            comboBoxBasedOn.SelectedIndex = 0;
        }

        /// <summary>
        /// The file name of the chosen profile, e.g. <c>Options_default.xml</c>; null until one was chosen.
        /// For a new profile it is the new file, which is written when the session is saved.
        /// </summary>
        public string ProfileName { get; private set; }

        /// <summary>
        /// The profile file the settings are read from: <see cref="ProfileName"/>, or the profile a new one is
        /// based on.
        /// </summary>
        public string SourceProfileName { get; private set; }

        private static string[] GetProfiles()
        {
            string[] files = Directory.GetFiles(Options.AppDataPath, "Options_*.xml", SearchOption.TopDirectoryOnly);

            for (int i = 0; i < files.Length; i++)
            {
                string[] path = files[i].Split(Path.DirectorySeparatorChar);
                files[i] = path[path.Length - 1];
                files[i] = files[i].Substring(0, files[i].Length - 4);
            }

            return files;
        }

        private void OnClickLoad(object sender, EventArgs e)
        {
            LoadSelectedProfile();
        }

        private void LoadSelectedProfile()
        {
            if (comboBoxLoad.SelectedIndex == -1)
            {
                return;
            }

            ProfileName = $"{_profiles[comboBoxLoad.SelectedIndex]}.xml";
            SourceProfileName = ProfileName;
            _log.LogInformation("Loading profile: {ProfileName}", ProfileName);

            // The Enter key path closes the form without a button, so set the result here.
            DialogResult = DialogResult.OK;
            Close();
        }

        private void OnClickCreate(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(textBoxCreate.Text))
            {
                MessageBox.Show("Profile name is missing", "New Profile", MessageBoxButtons.OK, MessageBoxIcon.Error);

                // Keep the dialog open: there is no profile to open yet.
                DialogResult = DialogResult.None;
                return;
            }

            ProfileName = $"Options_{textBoxCreate.Text}.xml";
            SourceProfileName = $"{_profiles[comboBoxBasedOn.SelectedIndex]}.xml";
            _log.LogInformation("Creating profile: {ProfileName}", ProfileName);

            Close();
        }

        private void ComboBoxLoad_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                LoadSelectedProfile();
            }
        }

        private void ComboBoxLoad_SelectedIndexChanged(object sender, EventArgs e)
        {
            button1.Enabled = comboBoxLoad.SelectedIndex != -1;
        }

        private void ComboBoxLoad_KeyUp(object sender, KeyEventArgs e)
        {
            button1.Enabled = comboBoxLoad.SelectedIndex != -1;
        }
    }
}
