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
using UoFiddler.Controls.Classes.Settings;

namespace UoFiddler.Classes
{
    /// <summary>
    /// The profile one service scope was opened for. <see cref="Open"/> is called once, right after the scope
    /// is created and before anything else is resolved from it; the session's <see cref="ProfileSettings"/> is
    /// <see cref="Settings"/> and its client is built from <see cref="ClientSettings"/>.
    /// </summary>
    public sealed class ProfileSession
    {
        private string _profileName;
        private ProfileData _data;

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

        /// <summary>
        /// True when building the session's client threw (a bad root path, no install found). Closing such a
        /// session leaves the profile file as it is instead of building the client again to save it.
        /// </summary>
        public bool ClientFailed { get; private set; }

        /// <summary>
        /// Records that building the session's client threw.
        /// </summary>
        public void MarkClientFailed()
        {
            ClientFailed = true;
        }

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
        }

        private static InvalidOperationException NotOpen()
        {
            return new InvalidOperationException("The profile session has not been opened.");
        }
    }
}
