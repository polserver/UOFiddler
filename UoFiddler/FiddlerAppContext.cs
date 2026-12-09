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
using UoFiddler.Controls.UserControls;
using UoFiddler.Forms;
using Ultima.Helpers;

namespace UoFiddler
{
    /// <summary>
    /// Runs the application: settings, the profile dialog, then one profile session. A session is a service
    /// scope opened for the chosen profile; it holds the client, the tabs, the plugins and <see cref="MainForm"/>,
    /// and is saved and disposed when the application exits.
    /// </summary>
    internal sealed class FiddlerAppContext : ApplicationContext
    {
        private readonly IServiceProvider _services;
        private readonly ILogger<FiddlerAppContext> _logger;
        private IServiceScope _session;

        internal FiddlerAppContext(IServiceProvider services)
        {
            AppLog.Initialize(services.GetRequiredService<ILoggerFactory>());
            _services = services;
            _logger = services.GetRequiredService<ILogger<FiddlerAppContext>>();

            Application.SetHighDpiMode(HighDpiMode.SystemAware);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            AppSettings.Load();
            Options.DarkMode = AppSettings.DarkMode;
            Options.ExportFilenameInHex = AppSettings.ExportFilenameInHex;
            Options.ExportFilenameDecimalPadded = AppSettings.ExportFilenameDecimalPadded;
            if (AppSettings.DarkMode)
            {
                Application.SetColorMode(SystemColorMode.Dark);
            }
            Application.ApplicationExit += OnApplicationExit;

            FiddlerOptions.Startup(services.GetRequiredService<AppPaths>());

            if (!ChooseProfile(out string profileName, out string sourceProfileName))
            {
                _logger.LogInformation("No profile loaded... exiting");
                return;
            }

            OpenSession(profileName, sourceProfileName);

            if (AppSettings.DarkMode)
            {
                if (Options.TileFocusColor.ToArgb() == System.Drawing.Color.DarkRed.ToArgb())
                    Options.TileFocusColor = System.Drawing.Color.Red;
                if (Options.TileSelectionColor.ToArgb() == System.Drawing.Color.DodgerBlue.ToArgb())
                    Options.TileSelectionColor = System.Drawing.Color.MediumTurquoise;
                if (Options.PreviewBackgroundColor.ToArgb() == System.Drawing.Color.White.ToArgb())
                    Options.PreviewBackgroundColor = System.Drawing.Color.FromArgb(32, 32, 32);
            }
            else
            {
                if (Options.TileFocusColor.ToArgb() == System.Drawing.Color.Red.ToArgb())
                    Options.TileFocusColor = System.Drawing.Color.DarkRed;
                if (Options.TileSelectionColor.ToArgb() == System.Drawing.Color.MediumTurquoise.ToArgb())
                    Options.TileSelectionColor = System.Drawing.Color.DodgerBlue;
                if (Options.PreviewBackgroundColor.ToArgb() == System.Drawing.Color.FromArgb(32, 32, 32).ToArgb())
                    Options.PreviewBackgroundColor = System.Drawing.Color.White;
            }

            if (FiddlerOptions.UpdateCheckOnStart)
            {
                _logger.LogInformation("Update check. Current version is {Version}", FiddlerOptions.AppVersion);
                UpdateRunner.RunAsync(FiddlerOptions.RepositoryOwner, FiddlerOptions.RepositoryName, FiddlerOptions.AppVersion, false).GetAwaiter().GetResult();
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
        /// Loads <paramref name="sourceProfileName"/> into the settings and opens a session scope for the profile
        /// <paramref name="profileName"/>; its client is built from the profile when first resolved.
        /// </summary>
        private void OpenSession(string profileName, string sourceProfileName)
        {
            Options.ProfileName = profileName;
            ProfileClientSettings clientSettings = FiddlerOptions.LoadProfile(sourceProfileName);

            _session = _services.CreateScope();
            _session.ServiceProvider.GetRequiredService<ProfileSession>().Open(profileName, clientSettings);
        }

        private void ShowMainForm()
        {
            _logger.LogInformation("Starting main form...");
            MainForm = _session.ServiceProvider.GetRequiredService<MainForm>();
            MainForm.Text = $"{Application.ProductName} (Profile: {Options.ProfileName.Replace("Options_", "").Replace(".xml", "")})";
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

            FiddlerOptions.SaveProfile(_session.ServiceProvider.GetRequiredService<UltimaClient>());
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
