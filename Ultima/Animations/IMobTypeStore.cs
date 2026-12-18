/***************************************************************************
 *
 * $Author: UOFiddler Contributors
 *
 * "THE BEER-WARE LICENSE"
 * As long as you retain this notice you can do whatever you want with
 * this stuff. If we meet some day, and you think this stuff is worth it,
 * you can buy me a beer in return.
 *
 ***************************************************************************/

using System.Collections.Generic;

namespace Ultima.Animations
{
    /// <summary>
    /// The mobtypes.txt of one client: each listed body's category and flags.
    /// </summary>
    public interface IMobTypeStore
    {
        /// <summary>
        /// True when mobtypes.txt was read and listed at least one body.
        /// </summary>
        bool IsLoaded { get; }

        /// <summary>
        /// Re-reads mobtypes.txt.
        /// </summary>
        void Reload();

        bool TryGet(int body, out MobType type, out uint flags);

        /// <summary>
        /// The category of <paramref name="body"/>, or <see cref="MobType.Monster"/> when it is not listed.
        /// </summary>
        MobType GetTypeOrDefault(int body);

        /// <summary>
        /// The flags of <paramref name="body"/>, or 0 when it is not listed.
        /// </summary>
        uint GetFlags(int body);

        /// <summary>
        /// The listed bodies. A live view: it changes on <see cref="Reload"/>.
        /// </summary>
        IEnumerable<int> GetDefinedBodies();
    }
}
