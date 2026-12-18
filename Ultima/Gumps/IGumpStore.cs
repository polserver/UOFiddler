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
using Ultima.Hues;
using Ultima.Imaging;

namespace Ultima.Gumps
{
    /// <summary>
    /// The gumps of one client, with unsaved edits.
    /// </summary>
    public interface IGumpStore
    {
        void SetCacheCapacity(int capacity);

        /// <summary>
        /// ReReads gumpart, dropping the edits.
        /// </summary>
        void Reload();

        int GetCount();

        /// <summary>
        /// Replaces a Gump with an Argb1555 image. The store freezes it: the caller gives up write access.
        /// </summary>
        void ReplaceGump(int index, UoImage image);

        void RemoveGump(int index);

        /// <summary>
        /// Tests if the Gump at <paramref name="index"/> was replaced or removed since the gumps were
        /// loaded or last saved.
        /// </summary>
        bool IsModified(int index);

        /// <summary>
        /// True if the gump is replaced or removed in memory, so <see cref="GetRawGump"/> no longer
        /// matches it. Unlike <see cref="IsModified"/>, a save doesn't clear it.
        /// </summary>
        bool IsEditedInMemory(int index);

        /// <summary>
        /// Number of Gumps edited since the gumps were loaded or last saved.
        /// </summary>
        int ModifiedCount { get; }

        void ClearModified();

        bool IsValidIndex(int index);

        byte[] GetRawGump(int index, out int width, out int height);

        /// <summary>
        /// The gump with <paramref name="hue"/> applied: an unfrozen private copy, the cached image stays
        /// untouched. With a null hue, the frozen plain image.
        /// </summary>
        UoImage GetGump(int index, Hue hue, bool onlyHueGrayPixels, out bool patched);

        /// <summary>
        /// The frozen Argb1555 image of a Gump, or null. Edit a <see cref="UoImage.Clone"/>.
        /// </summary>
        UoImage GetGump(int index);

        UoImage GetGump(int index, out bool patched);

        /// <summary>
        /// Decodes a gump into a caller-supplied pixel buffer without using the read cache.
        /// </summary>
        bool TryGetGumpPixels(int index, Span<ushort> destination, out int width, out int height, out bool patched);

        bool TryGetGumpDimensions(int index, out int width, out int height);

        /// <summary>
        /// Preloads all gumps in parallel into the read cache. <paramref name="progressCallback"/> is
        /// invoked from worker threads.
        /// </summary>
        void PreloadParallel(int parallelism, Action<int> progressCallback);

        /// <param name="progress">Told the running count as each entry is written, on the saving thread.</param>
        void Save(string path, IProgress<int> progress = null);
    }
}
