using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Ultima.Helpers;

namespace Ultima
{
    /// <summary>
    /// The art of <see cref="UltimaClient.Default"/> (see <see cref="ArtStore"/>), plus the art codecs,
    /// which need no client.
    /// </summary>
    public static class Art
    {
        /// <inheritdoc cref="IArtStore.Modified"/>
        public static bool Modified
        {
            get => UltimaClient.Default.Art.Modified;
            set => UltimaClient.Default.Art.Modified = value;
        }

        /// <summary>
        /// Override the LRU cap for the Art read cache. Lower values bound
        /// the working set on memory-constrained machines at the cost of
        /// more re-decodes during long browsing sessions.
        /// </summary>
        public static void SetCacheCapacity(int capacity)
        {
            UltimaClient.Default.Art.SetCacheCapacity(capacity);
        }

        /// <summary>
        /// Validates if a static bitmap will fit within the MUL format limits by computing
        /// the exact encoded size. The format uses 16-bit lookup table offsets, limiting total
        /// encoded data to 65,535 ushorts. A pixel is considered opaque when its alpha bit
        /// (0x8000) is set in 16bppArgb1555 — callers that want pure-black/white treated as
        /// transparent must run the bitmap through Utils.ConvertBmp first (mirrors the save path).
        /// Per-row encoded cost: 2 ushorts header per opaque run + 1 ushort per opaque pixel + 2 end markers.
        /// </summary>
        /// <param name="bmp">The bitmap to validate</param>
        /// <param name="estimatedSize">Encoded size in ushorts (output)</param>
        /// <returns>True if the image fits, false if it exceeds limits</returns>
        public static unsafe bool ValidateStaticSize(Bitmap bmp, out int estimatedSize)
        {
            estimatedSize = 0;
            if (bmp == null || bmp.Width <= 0 || bmp.Height <= 0)
            {
                return true;
            }

            BitmapData bd = bmp.LockBits(
                new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format16bppArgb1555);

            int total = 0;
            try
            {
                ushort* line = (ushort*)bd.Scan0;
                int delta = bd.Stride >> 1;

                for (int y = 0; y < bmp.Height; ++y, line += delta)
                {
                    ushort* cur = line;
                    int x = 0;
                    while (x < bmp.Width)
                    {
                        while (x < bmp.Width && (cur[x] & 0x8000) == 0)
                        {
                            ++x;
                        }
                        if (x >= bmp.Width)
                        {
                            break;
                        }

                        int runStart = x;
                        while (x < bmp.Width && (cur[x] & 0x8000) != 0)
                        {
                            ++x;
                        }
                        total += 2 + (x - runStart);
                    }
                    total += 2;
                }
            }
            finally
            {
                bmp.UnlockBits(bd);
            }

            estimatedSize = total;

            const int maxUshorts = 65535;
            return estimatedSize <= maxUshorts;
        }

        public static int GetMaxItemId()
        {
            return UltimaClient.Default.Art.GetMaxItemId();
        }

        public static bool IsUOAHS()
        {
            return UltimaClient.Default.Art.IsUOAHS();
        }

        public static ushort GetLegalItemId(int itemId, bool checkMaxId = true)
        {
            return UltimaClient.Default.Art.GetLegalItemId(itemId, checkMaxId);
        }

        public static int GetIdxLength()
        {
            return UltimaClient.Default.Art.GetIdxLength();
        }

        /// <summary>
        /// ReReads Art.mul
        /// </summary>
        public static void Reload()
        {
            UltimaClient.Default.Art.Reload();
        }

        /// <inheritdoc cref="ArtStore.ReplaceStatic"/>
        public static void ReplaceStatic(int index, Bitmap bmp)
        {
            UltimaClient.Default.Art.ReplaceStatic(index, bmp);
        }

        /// <inheritdoc cref="ArtStore.ReplaceLand"/>
        public static void ReplaceLand(int index, Bitmap bmp)
        {
            UltimaClient.Default.Art.ReplaceLand(index, bmp);
        }

        public static void RemoveStatic(int index)
        {
            UltimaClient.Default.Art.RemoveStatic(index);
        }

        public static void RemoveLand(int index)
        {
            UltimaClient.Default.Art.RemoveLand(index);
        }

        /// <summary>
        /// Tests if the Static at <paramref name="index"/> was replaced or removed since the art was
        /// loaded or last saved.
        /// </summary>
        public static bool IsStaticModified(int index)
        {
            return UltimaClient.Default.Art.IsStaticModified(index);
        }

        /// <summary>
        /// Tests if the Land tile at <paramref name="index"/> was replaced or removed since the art was
        /// loaded or last saved.
        /// </summary>
        public static bool IsLandModified(int index)
        {
            return UltimaClient.Default.Art.IsLandModified(index);
        }

        /// <summary>
        /// Number of Land tiles and Statics edited since the art was loaded or last saved.
        /// </summary>
        public static int ModifiedCount => UltimaClient.Default.Art.ModifiedCount;

        /// <summary>
        /// Drops every modified mark without touching the edits themselves.
        /// </summary>
        public static void ClearModified()
        {
            UltimaClient.Default.Art.ClearModified();
        }

        /// <summary>
        /// Tests if Static is defined (width and height check)
        /// </summary>
        public static bool IsValidStatic(int index)
        {
            return UltimaClient.Default.Art.IsValidStatic(index);
        }

        /// <summary>
        /// Tests if LandTile is defined
        /// </summary>
        public static bool IsValidLand(int index)
        {
            return UltimaClient.Default.Art.IsValidLand(index);
        }

        /// <summary>
        /// Returns Bitmap of LandTile (with Cache)
        /// </summary>
        public static Bitmap GetLand(int index)
        {
            return UltimaClient.Default.Art.GetLand(index);
        }

        /// <summary>
        /// Returns Bitmap of LandTile (with Cache) and verdata bool
        /// </summary>
        public static Bitmap GetLand(int index, out bool patched)
        {
            return UltimaClient.Default.Art.GetLand(index, out patched);
        }

        // ReSharper disable once UnusedMember.Global
        public static byte[] GetRawLand(int index)
        {
            return UltimaClient.Default.Art.GetRawLand(index);
        }

        /// <summary>
        /// Returns Bitmap of Static (with Cache)
        /// </summary>
        public static Bitmap GetStatic(int index, bool checkMaxId = true)
        {
            return UltimaClient.Default.Art.GetStatic(index, checkMaxId);
        }

        /// <summary>
        /// Returns Bitmap of Static (with Cache) and verdata bool
        /// </summary>
        public static Bitmap GetStatic(int index, out bool patched, bool checkMaxId = true)
        {
            return UltimaClient.Default.Art.GetStatic(index, out patched, checkMaxId);
        }

        // ReSharper disable once UnusedMember.Global
        public static byte[] GetRawStatic(int index)
        {
            return UltimaClient.Default.Art.GetRawStatic(index);
        }

        /// <inheritdoc cref="ArtStore.TryGetStaticPixels"/>
        public static bool TryGetStaticPixels(int index, Span<ushort> destination, out int width, out int height, out bool patched, bool checkMaxId = true)
        {
            return UltimaClient.Default.Art.TryGetStaticPixels(index, destination, out width, out height, out patched, checkMaxId);
        }

        /// <inheritdoc cref="ArtStore.TryGetLandPixels"/>
        public static bool TryGetLandPixels(int index, Span<ushort> destination, out bool patched)
        {
            return UltimaClient.Default.Art.TryGetLandPixels(index, destination, out patched);
        }

        /// <inheritdoc cref="ArtStore.TryGetStaticDimensions"/>
        public static bool TryGetStaticDimensions(int index, out int width, out int height, bool checkMaxId = true)
        {
            return UltimaClient.Default.Art.TryGetStaticDimensions(index, out width, out height, checkMaxId);
        }

        public static unsafe void Measure(Bitmap bmp, out int xMin, out int yMin, out int xMax, out int yMax)
        {
            xMin = yMin = 0;
            xMax = yMax = -1;

            if (bmp == null || bmp.Width <= 0 || bmp.Height <= 0)
            {
                return;
            }

            BitmapData bd = bmp.LockBits(
                new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format16bppArgb1555);

            int delta = (bd.Stride >> 1) - bd.Width;
            int lineDelta = bd.Stride >> 1;

            ushort* pBuffer = (ushort*)bd.Scan0;
            ushort* pLineEnd = pBuffer + bd.Width;
            ushort* pEnd = pBuffer + (bd.Height * lineDelta);

            bool foundPixel = false;

            int x = 0, y = 0;

            while (pBuffer < pEnd)
            {
                while (pBuffer < pLineEnd)
                {
                    ushort c = *pBuffer++;

                    if ((c & 0x8000) != 0)
                    {
                        if (!foundPixel)
                        {
                            foundPixel = true;
                            xMin = xMax = x;
                            yMin = yMax = y;
                        }
                        else
                        {
                            if (x < xMin)
                            {
                                xMin = x;
                            }

                            if (y < yMin)
                            {
                                yMin = y;
                            }

                            if (x > xMax)
                            {
                                xMax = x;
                            }

                            if (y > yMax)
                            {
                                yMax = y;
                            }
                        }
                    }
                    ++x;
                }

                pBuffer += delta;
                pLineEnd += lineDelta;
                ++y;
                x = 0;
            }

            bmp.UnlockBits(bd);
        }

        /// <summary>
        /// Reads the width and height from a static art entry's 8-byte header.
        /// </summary>
        public static bool TryReadStaticSize(ReadOnlySpan<byte> entry, out int width, out int height)
        {
            width = height = 0;
            if (entry.Length < 8)
            {
                return false;
            }

            width = entry[4] | (entry[5] << 8);
            height = entry[6] | (entry[7] << 8);
            return width > 0 && height > 0;
        }

        /// <summary>
        /// Decodes a static art entry, or returns null if it is empty or invalid.
        /// </summary>
        public static unsafe Bitmap DecodeStaticBitmap(ReadOnlySpan<byte> entry)
        {
            if (!TryReadStaticSize(entry, out int width, out int height))
            {
                return null;
            }

            Bitmap bmp = new Bitmap(width, height, PixelFormat.Format16bppArgb1555);
            BitmapData bd = bmp.LockBits(
                new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format16bppArgb1555);

            bool decoded;
            try
            {
                decoded = DecodeStatic(entry, (ushort*)bd.Scan0, width, height, bd.Stride >> 1);
            }
            finally
            {
                bmp.UnlockBits(bd);
            }

            if (!decoded)
            {
                bmp.Dispose();
                return null;
            }

            return bmp;
        }

        /// <summary>
        /// Decodes static art RLE into a 16bpp buffer. A run that would leave its row ends the row;
        /// returns false if a read falls outside <paramref name="entry"/>.
        /// </summary>
        public static unsafe bool DecodeStatic(ReadOnlySpan<byte> entry, ushort* dest, int width, int height, int strideInPixels)
        {
            ReadOnlySpan<ushort> dat = MemoryMarshal.Cast<byte, ushort>(entry);
            int start = 4 + height;
            if (dat.Length < start)
            {
                return false;
            }

            for (int y = 0; y < height; ++y)
            {
                int count = start + dat[4 + y];
                ushort* line = dest + (long)y * strideInPixels;
                int x = 0;

                while (true)
                {
                    if (count + 1 >= dat.Length)
                    {
                        return false;
                    }

                    int xOffset = dat[count];
                    int xRun = dat[count + 1];
                    count += 2;

                    if (xOffset + xRun == 0)
                    {
                        break;
                    }

                    if (xOffset > width - x || xRun > width - x - xOffset)
                    {
                        break;
                    }

                    if (xRun > dat.Length - count)
                    {
                        return false;
                    }

                    x += xOffset;
                    for (int i = 0; i < xRun; ++i)
                    {
                        line[x + i] = (ushort)(dat[count + i] ^ 0x8000);
                    }

                    count += xRun;
                    x += xRun;
                }
            }

            return true;
        }

        /// <summary>
        /// Size of a land tile entry: 1012 16-bit pixels.
        /// </summary>
        public const int LandTileBytes = 2024;

        /// <summary>
        /// Saves mul
        /// </summary>
        /// <param name="path"></param>
        public static void Save(string path)
        {
            UltimaClient.Default.Art.Save(path, FileSaveProgress.Instance);
        }
    }
}
