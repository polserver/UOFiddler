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
using Ultima.Helpers;

namespace Ultima
{
    /// <summary>
    /// The gumps of <see cref="UltimaClient.Default"/> (see <see cref="GumpStore"/>), plus the gump
    /// decoder, which needs no client.
    /// </summary>
    [Obsolete("Use UltimaClient.Gumps (IGumpStore) of the client you work with.")]
    public static class Gumps
    {
        /// <inheritdoc cref="IGumpStore.SetCacheCapacity"/>
        public static void SetCacheCapacity(int capacity)
        {
            UltimaClient.Default.Gumps.SetCacheCapacity(capacity);
        }

        /// <inheritdoc cref="IGumpStore.Reload"/>
        public static void Reload()
        {
            UltimaClient.Default.Gumps.Reload();
        }

        public static int GetCount()
        {
            return UltimaClient.Default.Gumps.GetCount();
        }

        public static void ReplaceGump(int index, Bitmap bmp)
        {
            UltimaClient.Default.Gumps.ReplaceGump(index, bmp);
        }

        public static void RemoveGump(int index)
        {
            UltimaClient.Default.Gumps.RemoveGump(index);
        }

        /// <inheritdoc cref="IGumpStore.IsModified"/>
        public static bool IsModified(int index)
        {
            return UltimaClient.Default.Gumps.IsModified(index);
        }

        /// <inheritdoc cref="IGumpStore.IsEditedInMemory"/>
        public static bool IsEditedInMemory(int index)
        {
            return UltimaClient.Default.Gumps.IsEditedInMemory(index);
        }

        /// <inheritdoc cref="IGumpStore.ModifiedCount"/>
        public static int ModifiedCount => UltimaClient.Default.Gumps.ModifiedCount;

        public static void ClearModified()
        {
            UltimaClient.Default.Gumps.ClearModified();
        }

        /// <summary>
        /// Tests if index is defined
        /// </summary>
        public static bool IsValidIndex(int index)
        {
            return UltimaClient.Default.Gumps.IsValidIndex(index);
        }

        public static byte[] GetRawGump(int index, out int width, out int height)
        {
            return UltimaClient.Default.Gumps.GetRawGump(index, out width, out height);
        }

        /// <summary>
        /// Returns Bitmap of index and applies Hue
        /// </summary>
        public static Bitmap GetGump(int index, Hue hue, bool onlyHueGrayPixels, out bool patched)
        {
            return UltimaClient.Default.Gumps.GetGump(index, hue, onlyHueGrayPixels, out patched);
        }

        /// <summary>
        /// Returns Bitmap of index
        /// </summary>
        public static Bitmap GetGump(int index)
        {
            return UltimaClient.Default.Gumps.GetGump(index);
        }

        /// <summary>
        /// Returns Bitmap of index and if verdata patched
        /// </summary>
        public static Bitmap GetGump(int index, out bool patched)
        {
            return UltimaClient.Default.Gumps.GetGump(index, out patched);
        }

        /// <inheritdoc cref="IGumpStore.TryGetGumpPixels"/>
        public static bool TryGetGumpPixels(int index, Span<ushort> destination, out int width, out int height, out bool patched)
        {
            return UltimaClient.Default.Gumps.TryGetGumpPixels(index, destination, out width, out height, out patched);
        }

        /// <summary>
        /// Returns the dimensions of a gump without decoding pixel data.
        /// </summary>
        public static bool TryGetGumpDimensions(int index, out int width, out int height)
        {
            return UltimaClient.Default.Gumps.TryGetGumpDimensions(index, out width, out height);
        }

        public static unsafe bool DecodeRle(ReadOnlySpan<byte> src, ushort* dest, int width, int height, int strideInPixels) => GumpCodec.DecodeRle(src, dest, width, height, strideInPixels);

        /// <inheritdoc cref="IGumpStore.PreloadParallel"/>
        public static void PreloadParallel(int parallelism, Action<int> progressCallback)
        {
            UltimaClient.Default.Gumps.PreloadParallel(parallelism, progressCallback);
        }

        public static void Save(string path)
        {
            UltimaClient.Default.Gumps.Save(path, FileSaveProgress.Instance);
        }
    }
}
