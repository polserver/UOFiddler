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
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;

namespace UoFiddler.Classes
{
    /// <summary>
    /// The profile one service scope was opened for. <see cref="Open"/> is called once, right after the scope
    /// is created and before anything else is resolved from it; the session's <see cref="ProfileSettings"/> is
    /// <see cref="Settings"/> and its client is built from <see cref="ClientSettings"/>.
    /// </summary>
    public sealed class ProfileSession : IDisposable
    {
        private readonly AppPaths _paths;
        private readonly AppSettings _appSettings;
        private readonly FileChangeTracker _changes;
        private string _profileName;
        private ProfileData _data;

        public ProfileSession(AppPaths paths, AppSettings appSettings, FileChangeTracker changes)
        {
            ArgumentNullException.ThrowIfNull(paths);
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(changes);

            _paths = paths;
            _appSettings = appSettings;
            _changes = changes;
        }

        /// <summary>
        /// The profile file name the session is saved as, e.g. <c>Options_default.xml</c>.
        /// </summary>
        public string ProfileName => _profileName ?? throw NotOpen();

        /// <summary>
        /// The session's profile settings.
        /// </summary>
        public ProfileSettings Settings => (_data ?? throw NotOpen()).Settings;

        /// <summary>
        /// The client settings the profile was loaded with.
        /// </summary>
        public ProfileClientSettings ClientSettings => (_data ?? throw NotOpen()).Client;

        /// <param name="profileName">The profile file the session is saved as.</param>
        /// <param name="data">The profile read for the session, possibly from another file (a new profile).</param>
        public void Open(string profileName, ProfileData data)
        {
            ArgumentException.ThrowIfNullOrEmpty(profileName);
            ArgumentNullException.ThrowIfNull(data);

            if (_profileName != null)
            {
                throw new InvalidOperationException($"The session is already open on {_profileName}.");
            }

            _profileName = profileName;
            _data = data;

            // TEMPORARY: until every caller is constructor-injected, the Options bridge forwards to this session.
            Options.Bind(_paths, _appSettings);
            Options.BindSession(data.Settings, _changes);
        }

        public void Dispose()
        {
            if (_data != null)
            {
                Options.Unbind(_data.Settings);
            }
        }

        private static InvalidOperationException NotOpen()
        {
            return new InvalidOperationException("The profile session has not been opened.");
        }
    }
}
