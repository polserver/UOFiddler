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
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using UoFiddler.Classes;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Forms;

namespace UoFiddler
{
    /// <summary>
    /// Runs the application: settings, the profile dialog, then profile sessions. A session is a service scope
    /// opened for the chosen profile (<see cref="ProfileSessionHost"/>); it holds the profile's settings, the
    /// client, the tabs, the plugins and <see cref="MainForm"/>, and is saved and disposed when the user switches
    /// profile or the application exits.
    /// </summary>
    internal sealed class FiddlerAppContext : ApplicationContext
    {
        private readonly IServiceProvider _services;
        private readonly ILogger<FiddlerAppContext> _logger;
        private readonly AppSettings _appSettings;
        private readonly ProfileSessionHost _sessions;

        internal FiddlerAppContext(IServiceProvider services)
        {
            _services = services;
            _logger = services.GetRequiredService<ILogger<FiddlerAppContext>>();
            _appSettings = services.GetRequiredService<AppSettings>();
            _sessions = new ProfileSessionHost(services, services.GetRequiredService<IProfileStore>(), _appSettings,
                services.GetRequiredService<ILogger<ProfileSessionHost>>());

            Application.SetHighDpiMode(HighDpiMode.SystemAware);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            _appSettings.Load();

            // Fixed for the run: a profile switch keeps the theme the application started with.
            if (_appSettings.DarkMode)
            {
                Application.SetColorMode(SystemColorMode.Dark);
            }
            Application.ApplicationExit += OnApplicationExit;

            services.GetRequiredService<AppDataBootstrapper>().Run();

            ProfileChoice choice = ChooseProfile();
            if (choice == null)
            {
                _logger.LogInformation("No profile loaded... exiting");
                return;
            }

            ProfileSettings settings = _sessions.Open(choice);

            MainForm form = ShowMainForm();

            if (settings.UpdateCheckOnStart)
            {
                // Asked once the main form is on screen, without holding it up; the answer is shown over that form,
                // and dropped when the form was closed (a profile switch) before it came.
                form.Shown += OnMainFormShownCheckForUpdate;
            }
        }

        private async void OnMainFormShownCheckForUpdate(object sender, EventArgs e)
        {
            MainForm form = (MainForm)sender;
            form.Shown -= OnMainFormShownCheckForUpdate;

            _logger.LogInformation("Update check. Current version is {Version}", AppInfo.Version);

            // The runner handles and logs its own failures.
            await _services.GetRequiredService<UpdateRunner>().RunAsync(AppInfo.RepositoryOwner, AppInfo.RepositoryName,
                AppInfo.Version, false, form);
        }

        /// <summary>
        /// Shows the profile dialog. Null when it was cancelled.
        /// </summary>
        private ProfileChoice ChooseProfile()
        {
            _logger.LogInformation("Starting loading profile form...");
            using LoadProfileForm profile = _services.GetRequiredService<LoadProfileForm>();
            profile.TopMost = true;
            DialogResult result = profile.ShowDialog();

            if (result == DialogResult.Cancel || profile.ProfileName == null)
            {
                return null;
            }

            return new ProfileChoice(profile.ProfileName, profile.SourceProfileName);
        }

        private MainForm ShowMainForm()
        {
            _logger.LogInformation("Starting main form...");
            MainForm form = _sessions.Services.GetRequiredService<MainForm>();
            form.Text = $"{Application.ProductName} (Profile: {_sessions.ProfileName.Replace("Options_", "").Replace(".xml", "")})";
            form.SwitchProfileRequested += OnSwitchProfileRequested;
            MainForm = form;
            form.Show();
            return form;
        }

        private void OnSwitchProfileRequested(object sender, EventArgs e)
        {
            // Raised from the form's menu click: tear the form down only after that handler has returned.
            ((Control)sender).BeginInvoke(new Action(SwitchProfile));
        }

        /// <summary>
        /// Closes the main form and its session as an exit would, without ending the application, then opens the
        /// profile chosen in the profile dialog (the same one again when the dialog is cancelled).
        /// </summary>
        private void SwitchProfile()
        {
            Form oldForm = MainForm;
            if (oldForm == null)
            {
                return;
            }

            _logger.LogInformation("Switching profile from {ProfileName}", _sessions.ProfileName);

            // Closing the context's main form ends the message loop; a form that is not the main form does not.
            MainForm = null;
            oldForm.Close();
            if (!oldForm.IsDisposed)
            {
                _logger.LogInformation("Profile switch cancelled while closing the main form");
                MainForm = oldForm;
                return;
            }

            try
            {
                _sessions.Switch(ChooseProfile);
                ShowMainForm();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Profile switch failed");
                MessageBox.Show($"Opening the profile failed:\r\n{ex.Message}", "Switch Profile",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);

                // Without a main form nothing would end the message loop.
                ExitThread();
            }
        }

        private void OnApplicationExit(object sender, EventArgs e)
        {
            _sessions.Close();
            _logger.LogInformation("UOFiddler - Application exit");
        }
    }
}
