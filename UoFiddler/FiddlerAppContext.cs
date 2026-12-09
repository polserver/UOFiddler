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
using Ultima;
using UoFiddler.Classes;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.UserControls;
using UoFiddler.Forms;
using Ultima.Helpers;

namespace UoFiddler
{
    /// <summary>
    /// Runs the application: settings, the profile dialog, then one profile session. A session is a service
    /// scope opened for the chosen profile; it holds the profile's settings, the client, the tabs, the plugins
    /// and <see cref="MainForm"/>, and is saved and disposed when the application exits.
    /// </summary>
    internal sealed class FiddlerAppContext : ApplicationContext
    {
        private readonly IServiceProvider _services;
        private readonly ILogger<FiddlerAppContext> _logger;
        private readonly AppSettings _appSettings;
        private readonly IProfileStore _profileStore;
        private IServiceScope _session;

        internal FiddlerAppContext(IServiceProvider services)
        {
            AppLog.Initialize(services.GetRequiredService<ILoggerFactory>());
            _services = services;
            _logger = services.GetRequiredService<ILogger<FiddlerAppContext>>();
            _appSettings = services.GetRequiredService<AppSettings>();
            _profileStore = services.GetRequiredService<IProfileStore>();

            Application.SetHighDpiMode(HighDpiMode.SystemAware);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            _appSettings.Load();

            // TEMPORARY: the Options bridge reads the app settings before a session exists.
            Options.Bind(services.GetRequiredService<AppPaths>(), _appSettings);

            if (_appSettings.DarkMode)
            {
                Application.SetColorMode(SystemColorMode.Dark);
            }
            Application.ApplicationExit += OnApplicationExit;

            services.GetRequiredService<AppDataBootstrapper>().Run();

            if (!ChooseProfile(out string profileName, out string sourceProfileName))
            {
                _logger.LogInformation("No profile loaded... exiting");
                return;
            }

            ProfileSettings settings = OpenSession(profileName, sourceProfileName);

            if (settings.UpdateCheckOnStart)
            {
                _logger.LogInformation("Update check. Current version is {Version}", AppInfo.Version);
                UpdateRunner.RunAsync(AppInfo.RepositoryOwner, AppInfo.RepositoryName, AppInfo.Version, false).GetAwaiter().GetResult();
            }

            ShowMainForm();
        }

        /// <summary>
        /// Shows the profile dialog. False when it was cancelled.
        /// </summary>
        private bool ChooseProfile(out string profileName, out string sourceProfileName)
        {
            _logger.LogInformation("Starting loading profile form...");
            using LoadProfileForm profile = _services.GetRequiredService<LoadProfileForm>();
            profile.TopMost = true;
            DialogResult result = profile.ShowDialog();

            profileName = profile.ProfileName;
            sourceProfileName = profile.SourceProfileName;
            return result != DialogResult.Cancel && profileName != null;
        }

        /// <summary>
        /// Reads <paramref name="sourceProfileName"/> and opens a session scope for the profile
        /// <paramref name="profileName"/> with it; its client is built from the profile when first resolved.
        /// </summary>
        private ProfileSettings OpenSession(string profileName, string sourceProfileName)
        {
            ProfileData data = _profileStore.Load(sourceProfileName);
            data.Settings.ApplyThemeDefaults(_appSettings.DarkMode);

            _session = _services.CreateScope();
            _session.ServiceProvider.GetRequiredService<ProfileSession>().Open(profileName, data);
            return data.Settings;
        }

        private void ShowMainForm()
        {
            _logger.LogInformation("Starting main form...");
            string profileName = _session.ServiceProvider.GetRequiredService<ProfileSession>().ProfileName;
            MainForm = _session.ServiceProvider.GetRequiredService<MainForm>();
            MainForm.Text = $"{Application.ProductName} (Profile: {profileName.Replace("Options_", "").Replace(".xml", "")})";
            MainForm.Show();
        }

        /// <summary>
        /// Saves the profile and the map overlays, then disposes the session with its client.
        /// </summary>
        private void CloseSession()
        {
            if (_session == null)
            {
                return;
            }

            ProfileSession session = _session.ServiceProvider.GetRequiredService<ProfileSession>();
            _profileStore.Save(session.ProfileName, session.Settings, _session.ServiceProvider.GetRequiredService<UltimaClient>());
            MapControl.SaveMapOverlays();

            _session.Dispose();
            _session = null;
        }

        private void OnApplicationExit(object sender, EventArgs e)
        {
            CloseSession();
            _logger.LogInformation("UOFiddler - Application exit");
        }
    }
}
