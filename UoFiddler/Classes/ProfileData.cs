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
    /// What <see cref="IProfileStore.Load"/> read from a profile: the session's settings and the settings the
    /// session's client is built from.
    /// </summary>
    public sealed class ProfileData
    {
        public ProfileData(ProfileSettings settings, ProfileClientSettings client)
        {
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(client);

            Settings = settings;
            Client = client;
        }

        public ProfileSettings Settings { get; }

        public ProfileClientSettings Client { get; }
    }
}
