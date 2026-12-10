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
using System.Diagnostics;
using System.Windows.Forms;
using UoFiddler.Classes;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;

namespace UoFiddler.Forms
{
    public partial class AboutBoxForm : Form
    {
        private readonly ProfileSettings _settings;
        private readonly UpdateRunner _updateRunner;

        public AboutBoxForm(ProfileSettings settings, UpdateRunner updateRunner)
        {
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(updateRunner);

            _settings = settings;
            _updateRunner = updateRunner;
            InitializeComponent();
            Icon = AppIcon.Get();

            checkBoxCheckOnStart.Checked = _settings.UpdateCheckOnStart;
            checkBoxFormState.Checked = _settings.StoreFormState;
        }

        private void OnChangeCheck(object sender, EventArgs e)
        {
            _settings.UpdateCheckOnStart = checkBoxCheckOnStart.Checked;
        }

        private async void OnClickUpdate(object sender, EventArgs e)
        {
            await _updateRunner.RunAsync(AppInfo.RepositoryOwner, AppInfo.RepositoryName, AppInfo.Version).ConfigureAwait(false);
        }

        private void OnClickLink(object sender, LinkLabelLinkClickedEventArgs e)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "https://uofiddler.polserver.com/",
                UseShellExecute = true
            });
        }

        private void OnChangeFormState(object sender, EventArgs e)
        {
            _settings.StoreFormState = checkBoxFormState.Checked;
        }
    }
}
