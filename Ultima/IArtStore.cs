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
using System.Drawing;

namespace Ultima
{
    /// <summary>
    /// The land tiles and statics of one client, with unsaved edits. Land ids are masked to 0x3FFF;
    /// static ids are checked against <see cref="GetMaxItemId"/> unless told not to.
    /// </summary>
    public interface IArtStore
    {
        /// <summary>
        /// Set by every replace or remove, cleared by <see cref="Reload"/>. The host may clear it too.
        /// </summary>
        bool Modified { get; set; }

        /// <summary>
        /// Number of Land tiles and Statics edited since the art was loaded or last saved.
        /// </summary>
        int ModifiedCount { get; }

        void SetCacheCapacity(int capacity);

        int GetMaxItemId();

        /// <summary>
        /// True when the art index has the High Seas length, which also selects the tiledata layout.
        /// </summary>
        bool IsUOAHS();

        ushort GetLegalItemId(int itemId, bool checkMaxId = true);

        int GetIdxLength();

        void Reload();

        void ReplaceStatic(int index, Bitmap bmp);

        void ReplaceLand(int index, Bitmap bmp);

        void RemoveStatic(int index);

        void RemoveLand(int index);

        bool IsStaticModified(int index);

        bool IsLandModified(int index);

        /// <summary>
        /// True when the Static is replaced or removed in memory, saved since or not: the pixel reads
        /// (<see cref="TryGetStaticPixels"/>) decode the file and do not see it.
        /// </summary>
        bool IsStaticEditedInMemory(int index, bool checkMaxId = true);

        /// <summary>
        /// True when the Land tile is replaced or removed in memory, saved since or not: the pixel reads
        /// (<see cref="TryGetLandPixels"/>) decode the file and do not see it.
        /// </summary>
        bool IsLandEditedInMemory(int index);

        void ClearModified();

        bool IsValidStatic(int index);

        /// <summary>
        /// <see cref="IsValidStatic"/> for every item id from 0 to <see cref="GetMaxItemId"/>, indexed by id,
        /// read in one pass.
        /// </summary>
        bool[] GetValidStatics();

        bool IsValidLand(int index);

        Bitmap GetLand(int index);

        Bitmap GetLand(int index, out bool patched);

        byte[] GetRawLand(int index);

        Bitmap GetStatic(int index, bool checkMaxId = true);

        Bitmap GetStatic(int index, out bool patched, bool checkMaxId = true);

        byte[] GetRawStatic(int index);

        bool TryGetStaticPixels(int index, Span<ushort> destination, out int width, out int height, out bool patched, bool checkMaxId = true);

        bool TryGetLandPixels(int index, Span<ushort> destination, out bool patched);

        bool TryGetStaticDimensions(int index, out int width, out int height, bool checkMaxId = true);

        /// <summary>
        /// Writes artidx.mul and art.mul into <paramref name="path"/>, reporting the running count to
        /// <paramref name="progress"/> as each entry is written.
        /// </summary>
        void Save(string path, IProgress<int> progress = null);
    }
}
