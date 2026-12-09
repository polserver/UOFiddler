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

namespace UoFiddler.Classes
{
    /// <summary>
    /// A profile chosen in the profile dialog.
    /// </summary>
    /// <param name="ProfileName">The profile file the session is saved as, e.g. <c>Options_default.xml</c>.</param>
    /// <param name="SourceProfileName">The profile file the settings are read from: <paramref name="ProfileName"/>,
    /// or the profile a new one is based on.</param>
    public sealed record ProfileChoice(string ProfileName, string SourceProfileName);
}
