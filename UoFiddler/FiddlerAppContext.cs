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
using UoFiddler.Controls.UserControls;
using UoFiddler.Forms;
using Ultima.Helpers;

namespace UoFiddler
{
    internal sealed class FiddlerAppContext : ApplicationContext
    {
        private readonly IServiceProvider _services;
        private readonly ILogger<FiddlerAppContext> _logger;

        internal FiddlerAppContext(IServiceProvider services)
        {
            AppLog.Initialize(services.GetRequiredService<ILoggerFactory>());
            AppServices.Initialize(services);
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

            FiddlerOptions.Startup();

            _logger.LogInformation("Starting loading profile form...");
            DialogResult profileResult;
            using (LoadProfileForm profile = _services.GetRequiredService<LoadProfileForm>())
            {
                profile.TopMost = true;
                profileResult = profile.ShowDialog();
            }

            if (profileResult == DialogResult.Cancel)
            {
                _logger.LogInformation("No profile loaded... exiting");
                return;
            }

            // After the profile set the paths: this opens the client's multi store.
            DynamicItemsConfig.ApplyTo(_services.GetRequiredService<ClientSessions>().Primary);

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

            _logger.LogInformation("Starting main form...");
            MainForm = _services.GetRequiredService<MainForm>();
            MainForm.Text = $"{Application.ProductName} (Profile: {Options.ProfileName.Replace("Options_", "").Replace(".xml", "")})";
            MainForm.Show();
        }

        private void OnApplicationExit(object sender, EventArgs e)
        {
            FiddlerOptions.SaveProfile(_services.GetRequiredService<ClientSessions>().Primary);
            MapControl.SaveMapOverlays();
            _logger.LogInformation("UOFiddler - Application exit");
        }
    }
}
