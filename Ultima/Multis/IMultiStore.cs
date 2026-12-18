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

namespace Ultima.Multis
{
    /// <summary>
    /// The multis of one client, with unsaved edits. A list the store returns draws and measures with
    /// that client's art and tile data.
    /// </summary>
    public interface IMultiStore
    {
        /// <summary>
        /// ReReads multi.mul, dropping the edits.
        /// </summary>
        void Reload();

        /// <summary>
        /// Gets <see cref="MultiComponentList"/> of multi; <see cref="MultiComponentList.Empty"/> when out of range or missing.
        /// </summary>
        MultiComponentList GetComponents(int index);

        /// <summary>
        /// True where <see cref="GetComponents"/> returns a list other than <see cref="MultiComponentList.Empty"/>,
        /// judged from the index for a multi not read yet, so nothing is parsed or cached.
        /// </summary>
        bool HasComponents(int index);

        MultiComponentList Load(int index);

        void Remove(int index);

        void Add(int index, MultiComponentList comp);

        /// <summary>
        /// Item ids a WSC import marks as dynamic (flags 0); null for none.
        /// </summary>
        HashSet<ushort> DynamicItemIds { get; set; }

        MultiComponentList ImportFromFile(int index, string fileName, MultiImportType type);

        MultiComponentList LoadFromFile(string fileName, MultiImportType type);

        List<MultiComponentList> LoadFromCache(string fileName);

        List<object[]> LoadFromDesigner(string fileName);

        bool HasUopFile { get; }

        /// <summary>
        /// Forgets the MultiCollection.uop multis; they are read again on next use.
        /// </summary>
        void ReloadUop();

        MultiComponentList GetUopComponents(int index);

        void Save(string path);
    }
}
