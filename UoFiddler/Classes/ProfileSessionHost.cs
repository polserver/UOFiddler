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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Ultima;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;

namespace UoFiddler.Classes
{
    /// <summary>
    /// Opens, closes and switches the profile session: one service scope of the root provider, opened for a
    /// profile and saved and disposed when it closes. At most one session is open at a time.
    /// </summary>
    public sealed class ProfileSessionHost
    {
        private readonly IServiceProvider _services;
        private readonly IProfileStore _profileStore;
        private readonly AppSettings _appSettings;
        private readonly ILogger<ProfileSessionHost> _log;
        private IServiceScope _scope;

        /// <param name="services">The root provider the session scopes are created from.</param>
        public ProfileSessionHost(IServiceProvider services, IProfileStore profileStore, AppSettings appSettings,
            ILogger<ProfileSessionHost> logger)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(profileStore);
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(logger);

            _services = services;
            _profileStore = profileStore;
            _appSettings = appSettings;
            _log = logger;
        }

        public bool IsOpen => _scope != null;

        /// <summary>
        /// The open session's services.
        /// </summary>
        public IServiceProvider Services => (_scope ?? throw NotOpen()).ServiceProvider;

        /// <summary>
        /// The profile file the open session is saved as.
        /// </summary>
        public string ProfileName => Services.GetRequiredService<ProfileSession>().ProfileName;

        /// <summary>
        /// Reads the chosen profile and opens a session scope for it; its client is built from the profile when
        /// first resolved.
        /// </summary>
        public ProfileSettings Open(ProfileChoice choice)
        {
            ArgumentNullException.ThrowIfNull(choice);

            if (_scope != null)
            {
                throw new InvalidOperationException($"A session is already open on {ProfileName}.");
            }

            ProfileData data = _profileStore.Load(choice.SourceProfileName);
            data.Settings.ApplyThemeDefaults(_appSettings.DarkMode);

            IServiceScope scope = _services.CreateScope();
            try
            {
                scope.ServiceProvider.GetRequiredService<ProfileSession>().Open(choice.ProfileName, data);
            }
            catch
            {
                scope.Dispose();
                throw;
            }

            _scope = scope;
            _log.LogInformation("Profile session opened: {ProfileName}", choice.ProfileName);
            return data.Settings;
        }

        /// <summary>
        /// Saves the profile and the map overlays, then disposes the session with its client. Returns the
        /// closed profile's file name, or null when no session was open.
        /// </summary>
        public string Close()
        {
            if (_scope == null)
            {
                return null;
            }

            IServiceScope scope = _scope;
            _scope = null;

            try
            {
                ProfileSession session = scope.ServiceProvider.GetRequiredService<ProfileSession>();

                // The profile's paths come from the client: a session whose client failed to open keeps its file.
                if (!session.ClientFailed)
                {
                    try
                    {
                        _profileStore.Save(session.ProfileName, session.Settings,
                            scope.ServiceProvider.GetRequiredService<UltimaClient>());
                    }
                    catch (Exception ex)
                    {
                        _log.LogError(ex, "Saving profile {ProfileName} failed", session.ProfileName);
                    }
                }
                else
                {
                    _log.LogWarning("Profile {ProfileName} not saved: its client failed to open", session.ProfileName);
                }

                try
                {
                    scope.ServiceProvider.GetRequiredService<MapOverlayStore>().Save();
                }
                catch (Exception ex)
                {
                    _log.LogError(ex, "Saving the map overlays failed");
                }

                _log.LogInformation("Profile session closed: {ProfileName}", session.ProfileName);
                return session.ProfileName;
            }
            finally
            {
                scope.Dispose();
            }
        }

        /// <summary>
        /// Closes the open session, then opens the profile <paramref name="chooseProfile"/> returns, or the closed
        /// profile again when it returns null. The chooser runs after the old session was saved, so it sees a
        /// profile the session created.
        /// </summary>
        public ProfileSettings Switch(Func<ProfileChoice> chooseProfile)
        {
            ArgumentNullException.ThrowIfNull(chooseProfile);

            string closed = Close() ?? throw NotOpen();

            ProfileChoice choice = chooseProfile();
            if (choice == null)
            {
                _log.LogInformation("Profile switch cancelled, reopening {ProfileName}", closed);
                choice = new ProfileChoice(closed, closed);
            }

            return Open(choice);
        }

        private static InvalidOperationException NotOpen()
        {
            return new InvalidOperationException("No profile session is open.");
        }
    }
}
