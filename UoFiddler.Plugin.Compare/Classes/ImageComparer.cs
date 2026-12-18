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
using System.IO;
using Ultima.Art;
using Ultima.Imaging;


namespace UoFiddler.Plugin.Compare.Classes
{
    /// <summary>
    /// Tells whether two images are the same: missing on both sides counts as the same, missing on one
    /// side or a different size as different, otherwise the pixels decide. Art from the files is compared
    /// as decoded 16-bit pixels, art edited in memory by its image's pixels.
    /// </summary>
    internal sealed class ImageComparer
    {
        // A static bigger than this is compared through its images.
        private const int MaxPixels = 1 << 24;

        private ushort[] _first = new ushort[44 * 44];
        private ushort[] _second = new ushort[44 * 44];

        /// <summary>
        /// Compares static <paramref name="id"/> of two art stores. A null store has no such static.
        /// <paramref name="getFirst"/> and <paramref name="getSecond"/> fetch the images when a static
        /// is edited in memory.
        /// </summary>
        public bool SameStatic(ArtStore first, bool firstCheckMaxId, ArtStore second, bool secondCheckMaxId, int id,
            Func<UoImage> getFirst, Func<UoImage> getSecond)
        {
            if ((first?.IsStaticEditedInMemory(id, firstCheckMaxId) ?? false)
                || (second?.IsStaticEditedInMemory(id, secondCheckMaxId) ?? false))
            {
                return SameImages(getFirst(), getSecond());
            }

            if (!TryReadStatic(first, firstCheckMaxId, id, ref _first, out bool firstFound, out int width1, out int height1)
                || !TryReadStatic(second, secondCheckMaxId, id, ref _second, out bool secondFound, out int width2, out int height2))
            {
                return SameImages(getFirst(), getSecond());
            }

            if (!firstFound || !secondFound)
            {
                return firstFound == secondFound;
            }

            if (width1 != width2 || height1 != height2)
            {
                return false;
            }

            int count = width1 * height1;
            return _first.AsSpan(0, count).SequenceEqual(_second.AsSpan(0, count));
        }

        /// <summary>
        /// Compares land tile <paramref name="id"/> of two art stores. A null store has no such tile.
        /// </summary>
        public bool SameLand(ArtStore first, ArtStore second, int id, Func<UoImage> getFirst, Func<UoImage> getSecond)
        {
            if ((first?.IsLandEditedInMemory(id) ?? false) || (second?.IsLandEditedInMemory(id) ?? false))
            {
                return SameImages(getFirst(), getSecond());
            }

            bool firstFound = TryReadLand(first, id, _first);
            bool secondFound = TryReadLand(second, id, _second);
            if (!firstFound || !secondFound)
            {
                return firstFound == secondFound;
            }

            return _first.AsSpan(0, 44 * 44).SequenceEqual(_second.AsSpan(0, 44 * 44));
        }

        /// <summary>
        /// Compares two images, either of which may be null, by size, format and pixels.
        /// </summary>
        public static bool SameImages(UoImage first, UoImage second)
        {
            if (first == null || second == null)
            {
                return first == null && second == null;
            }

            return first.Width == second.Width && first.Height == second.Height && first.Format == second.Format
                && first.Bytes.SequenceEqual(second.Bytes);
        }

        /// <summary>
        /// Decodes a static into <paramref name="buffer"/> as <see cref="ArtStore.GetStatic(int, bool)"/>
        /// would: <paramref name="found"/> is false where that returns null. Returns false for a static too
        /// big for the buffer, which the caller compares through images.

        /// </summary>
        private static bool TryReadStatic(ArtStore art, bool checkMaxId, int id, ref ushort[] buffer, out bool found, out int width, out int height)
        {
            found = false;
            width = 0;
            height = 0;
            if (art == null)
            {
                return true;
            }

            try
            {
                if (!art.TryGetStaticDimensions(id, out width, out height, checkMaxId))
                {
                    return true;
                }

                long count = (long)width * height;
                if (count > MaxPixels)
                {
                    return false;
                }

                if (buffer.Length < count)
                {
                    buffer = new ushort[count];
                }

                // The decoder writes only the runs: the rest stays transparent black, as in a new bitmap.
                Span<ushort> pixels = buffer.AsSpan(0, (int)count);
                pixels.Clear();
                found = art.TryGetStaticPixels(id, pixels, out width, out height, out _, checkMaxId);
                return true;
            }
            catch (EndOfStreamException)
            {
                found = false;
                return true;
            }
        }

        private static bool TryReadLand(ArtStore art, int id, ushort[] buffer)
        {
            if (art == null)
            {
                return false;
            }

            try
            {
                return art.TryGetLandPixels(id, buffer, out _);
            }
            catch (EndOfStreamException)
            {
                return false;
            }
        }
    }
}
