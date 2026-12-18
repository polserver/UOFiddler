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

namespace Ultima.Animations
{
    /// <summary>
    /// The body.def entries of one client: bodies the client draws with another body (and hue).
    /// </summary>
    public interface IBodyTableStore
    {
        /// <summary>
        /// Entries by body; <see cref="BodyTableEntry.OldId"/> is the body drawn instead. Empty when the
        /// client has no body.def.
        /// </summary>
        Dictionary<int, BodyTableEntry> Entries { get; }

        /// <summary>
        /// Re-reads body.def.
        /// </summary>
        void Initialize();
    }
}
