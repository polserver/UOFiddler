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
using System.Runtime.InteropServices;
using Ultima.Imaging;

namespace Ultima.Art
{
    /// <summary>
    /// The pixel formats of art.mul entries, which need no client.
    /// </summary>
    public static class ArtCodec
    {
        /// <summary>
        /// Size of a land tile entry: 1012 16-bit pixels.
        /// </summary>
        internal const int LandTileBytes = 2024;

        /// <summary>
        /// Validates if a static image will fit within the MUL format limits by computing
        /// the exact encoded size. The format uses 16-bit lookup table offsets, limiting total
        /// encoded data to 65,535 ushorts. A pixel is considered opaque when its alpha bit
        /// (0x8000) is set — callers that want pure-black/white treated as
        /// transparent must run the image through Utils.ConvertBmp first (mirrors the save path).
        /// Per-row encoded cost: 2 ushorts header per opaque run + 1 ushort per opaque pixel + 2 end markers.
        /// </summary>
        /// <param name="image">The 16 bit image to validate</param>
        /// <param name="estimatedSize">Encoded size in ushorts (output)</param>
        /// <returns>True if the image fits, false if it exceeds limits</returns>
        public static bool ValidateStaticSize(UoImage image, out int estimatedSize)
        {
            estimatedSize = 0;
            if (image == null || image.Width <= 0 || image.Height <= 0)
            {
                return true;
            }

            ReadOnlySpan<ushort> pixels = image.Pixels16;
            int width = image.Width;
            int total = 0;
            for (int y = 0; y < image.Height; ++y)
            {
                ReadOnlySpan<ushort> cur = pixels.Slice(y * width, width);
                int x = 0;
                while (x < width)
                {
                    while (x < width && (cur[x] & 0x8000) == 0)
                    {
                        ++x;
                    }

                    if (x >= width)
                    {
                        break;
                    }

                    int runStart = x;
                    while (x < width && (cur[x] & 0x8000) != 0)
                    {
                        ++x;
                    }

                    total += 2 + (x - runStart);
                }

                total += 2;
            }

            estimatedSize = total;

            const int maxUshorts = 65535;
            return estimatedSize <= maxUshorts;
        }

        /// <summary>
        /// Bounds of the opaque pixels (0x8000 set) of a 16 bit image; (0, 0, -1, -1) when there are none.
        /// </summary>
        public static void Measure(UoImage image, out int xMin, out int yMin, out int xMax, out int yMax)
        {
            xMin = yMin = 0;
            xMax = yMax = -1;

            if (image == null || image.Width <= 0 || image.Height <= 0)
            {
                return;
            }

            ReadOnlySpan<ushort> pixels = image.Pixels16;
            int width = image.Width;
            bool foundPixel = false;

            for (int y = 0; y < image.Height; ++y)
            {
                ReadOnlySpan<ushort> row = pixels.Slice(y * width, width);
                for (int x = 0; x < width; ++x)
                {
                    if ((row[x] & 0x8000) == 0)
                    {
                        continue;
                    }

                    if (!foundPixel)
                    {
                        foundPixel = true;
                        xMin = xMax = x;
                        yMin = yMax = y;
                        continue;
                    }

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
        }

        /// <summary>
        /// Reads the width and height from a static art entry's 8-byte header.
        /// </summary>
        internal static bool TryReadStaticSize(ReadOnlySpan<byte> entry, out int width, out int height)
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
        /// Decodes a land tile entry into a new 44x44 <see cref="UoPixelFormat.Argb1555"/> image, or returns
        /// null when <paramref name="entry"/> is shorter than <see cref="LandTileBytes"/>.
        /// </summary>
        internal static UoImage DecodeLand(ReadOnlySpan<byte> entry)
        {
            if (entry.Length < LandTileBytes)
            {
                return null;
            }

            UoImage image = new UoImage(44, 44, UoPixelFormat.Argb1555);
            DecodeLand(entry, image.GetWritablePixels16());
            return image;
        }

        /// <summary>
        /// Decodes a land tile entry (at least <see cref="LandTileBytes"/> long) into a 44x44 row-major
        /// buffer; the pixels outside the diamond are left as they are.
        /// </summary>
        internal static void DecodeLand(ReadOnlySpan<byte> entry, Span<ushort> destination)
        {
            ReadOnlySpan<ushort> words = MemoryMarshal.Cast<byte, ushort>(entry.Slice(0, LandTileBytes));
            int w = 0;
            int xOffset = 21;
            int xRun = 2;
            for (int y = 0; y < 22; ++y, --xOffset, xRun += 2)
            {
                Span<ushort> line = destination.Slice((y * 44) + xOffset, xRun);
                for (int x = 0; x < line.Length; ++x)
                {
                    line[x] = (ushort)(words[w++] | 0x8000);
                }
            }

            xOffset = 0;
            xRun = 44;
            for (int y = 22; y < 44; ++y, ++xOffset, xRun -= 2)
            {
                Span<ushort> line = destination.Slice((y * 44) + xOffset, xRun);
                for (int x = 0; x < line.Length; ++x)
                {
                    line[x] = (ushort)(words[w++] | 0x8000);
                }
            }
        }

        /// <summary>
        /// Decodes a static art entry into a new <see cref="UoPixelFormat.Argb1555"/> image, or returns null
        /// if it is empty or invalid.
        /// </summary>
        internal static UoImage DecodeStatic(ReadOnlySpan<byte> entry)
        {
            if (!TryReadStaticSize(entry, out int width, out int height))
            {
                return null;
            }

            UoImage image = new UoImage(width, height, UoPixelFormat.Argb1555);
            return DecodeStatic(entry, image.GetWritablePixels16(), width, height, width) ? image : null;
        }

        /// <summary>
        /// Decodes static art RLE into a cleared 16bpp buffer. A run that would leave its row ends the row;
        /// returns false if a read falls outside <paramref name="entry"/>.
        /// </summary>
        internal static bool DecodeStatic(ReadOnlySpan<byte> entry, Span<ushort> destination, int width, int height, int strideInPixels)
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
                Span<ushort> line = destination.Slice(y * strideInPixels, width);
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
                    ReadOnlySpan<ushort> source = dat.Slice(count, xRun);
                    Span<ushort> target = line.Slice(x, xRun);
                    for (int i = 0; i < source.Length; ++i)
                    {
                        target[i] = (ushort)(source[i] ^ 0x8000);
                    }

                    count += xRun;
                    x += xRun;
                }
            }

            return true;
        }
    }
}
