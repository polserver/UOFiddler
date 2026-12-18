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
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Ultima
{
    /// <summary>
    /// The pixel formats of art.mul entries, which need no client.
    /// </summary>
    public static class ArtCodec
    {
        /// <summary>
        /// Size of a land tile entry: 1012 16-bit pixels.
        /// </summary>
        public const int LandTileBytes = 2024;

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
        /// Decodes a land tile entry into a new 44x44 bitmap, or returns null when
        /// <paramref name="entry"/> is shorter than <see cref="LandTileBytes"/>.
        /// </summary>
        public static unsafe Bitmap DecodeLandBitmap(ReadOnlySpan<byte> entry)
        {
            if (entry.Length < LandTileBytes)
            {
                return null;
            }

            Bitmap bmp = new Bitmap(44, 44, PixelFormat.Format16bppArgb1555);
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, 44, 44), ImageLockMode.WriteOnly, PixelFormat.Format16bppArgb1555);
            try
            {
                fixed (byte* binData = entry)
                {
                    ushort* bdata = (ushort*)binData;
                    int xOffset = 21;
                    int xRun = 2;

                    ushort* line = (ushort*)bd.Scan0;
                    int delta = bd.Stride >> 1;

                    for (int y = 0; y < 22; ++y, --xOffset, xRun += 2, line += delta)
                    {
                        ushort* cur = line + xOffset;
                        ushort* end = cur + xRun;

                        while (cur < end)
                        {
                            *cur++ = (ushort)(*bdata++ | 0x8000);
                        }
                    }

                    xOffset = 0;
                    xRun = 44;

                    for (int y = 0; y < 22; ++y, ++xOffset, xRun -= 2, line += delta)
                    {
                        ushort* cur = line + xOffset;
                        ushort* end = cur + xRun;

                        while (cur < end)
                        {
                            *cur++ = (ushort)(*bdata++ | 0x8000);
                        }
                    }
                }
            }
            finally
            {
                bmp.UnlockBits(bd);
            }

            return bmp;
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
    }
}
