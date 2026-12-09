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
    /// Opens client installs.
    /// </summary>
    public interface IUltimaClientFactory
    {
        /// <summary>
        /// A client of <paramref name="files"/>; default options when <paramref name="options"/> is null.
        /// The caller owns and disposes it.
        /// </summary>
        UltimaClient Create(ClientFiles files, ClientOptions options = null);
    }
}
