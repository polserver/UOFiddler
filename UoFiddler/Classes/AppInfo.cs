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
    /// Facts about the application build: its version and the GitHub repository updates and issues go to.
    /// </summary>
    public static class AppInfo
    {
        public const string RepositoryOwner = "polserver";
        public const string RepositoryName = "UOFiddler";

        public static Version Version => typeof(AppInfo).Assembly.GetName().Version;
    }
}
