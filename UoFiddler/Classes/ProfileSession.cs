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

namespace UoFiddler.Classes
{
    /// <summary>
    /// The profile one service scope was opened for. <see cref="Open"/> is called once, right after the scope
    /// is created and before anything else is resolved from it; the session's client is built from
    /// <see cref="ClientSettings"/>.
    /// </summary>
    public sealed class ProfileSession
    {
        private string _profileName;
        private ProfileClientSettings _clientSettings;

        /// <summary>
        /// The profile file name, e.g. <c>Options_default.xml</c>.
        /// </summary>
        public string ProfileName => _profileName ?? throw NotOpen();

        /// <summary>
        /// The client settings the profile was loaded with.
        /// </summary>
        public ProfileClientSettings ClientSettings => _clientSettings ?? throw NotOpen();

        public void Open(string profileName, ProfileClientSettings clientSettings)
        {
            ArgumentException.ThrowIfNullOrEmpty(profileName);
            ArgumentNullException.ThrowIfNull(clientSettings);

            if (_profileName != null)
            {
                throw new InvalidOperationException($"The session is already open on {_profileName}.");
            }

            _profileName = profileName;
            _clientSettings = clientSettings;
        }

        private static InvalidOperationException NotOpen()
        {
            return new InvalidOperationException("The profile session has not been opened.");
        }
    }
}
