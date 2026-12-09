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

namespace Ultima
{
    /// <summary>
    /// The animation data of one client install (animdata.mul).
    /// </summary>
    public interface IAnimdataStore
    {
        Dictionary<int, Animdata.AnimdataEntry> AnimData { get; set; }

        /// <summary>
        /// Entry slots in the loaded file, 8 per chunk. The last chunk can be short.
        /// </summary>
        int SlotCount { get; }

        /// <summary>
        /// Reads animdata.mul and fills <see cref="AnimData"/>
        /// </summary>
        void Initialize();

        /// <summary>
        /// Gets Animation <see cref="Animdata.AnimdataEntry"/>
        /// </summary>
        Animdata.AnimdataEntry GetAnimData(int id);

        void Save(string path);
    }
}
