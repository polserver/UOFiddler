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

namespace Ultima
{
    /// <summary>
    /// Finds the directory of an installed client.
    /// </summary>
    public interface IClientLocator
    {
        /// <summary>
        /// The install directory, or null when none was found.
        /// </summary>
        string FindDirectory();
    }
}
