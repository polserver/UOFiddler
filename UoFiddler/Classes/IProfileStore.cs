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

using System.Collections.Generic;
using Ultima;
using UoFiddler.Controls.Classes.Settings;

namespace UoFiddler.Classes
{
    /// <summary>
    /// The profiles of the AppData folder: <c>Options_&lt;name&gt;.xml</c> files, identified by file name.
    /// </summary>
    public interface IProfileStore
    {
        /// <summary>
        /// The file names of the profiles found, e.g. <c>Options_default.xml</c>.
        /// </summary>
        IReadOnlyList<string> ListProfiles();

        /// <summary>
        /// Reads the profile <paramref name="profileName"/> into new settings. A missing or empty profile gives
        /// the defaults.
        /// </summary>
        ProfileData Load(string profileName);

        /// <summary>
        /// Writes <paramref name="settings"/> and the client's settings as the profile <paramref name="profileName"/>.
        /// </summary>
        void Save(string profileName, ProfileSettings settings, UltimaClient client);
    }
}
