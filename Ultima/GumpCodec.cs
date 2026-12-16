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

namespace Ultima
{
    /// <summary>
    /// The pixel format of gumps.mul entries, which needs no client.
    /// </summary>
    public static class GumpCodec
    {
        /// <summary>
        /// Decodes gump RLE into a 16bpp buffer, clipping runs to their row. Returns false if a row
        /// offset or run falls outside <paramref name="src"/>.
        /// </summary>
        public static unsafe bool DecodeRle(ReadOnlySpan<byte> src, ushort* dest, int width, int height, int strideInPixels)
        {
            ReadOnlySpan<int> lookup = MemoryMarshal.Cast<byte, int>(src);
            ReadOnlySpan<ushort> dat = MemoryMarshal.Cast<byte, ushort>(src);
            if (lookup.Length < height)
            {
                return false;
            }

            for (int y = 0; y < height; ++y)
            {
                long start = (long)lookup[y] * 2;
                if (start < 0 || start >= dat.Length)
                {
                    return false;
                }

                int count = (int)start;
                ushort* line = dest + (long)y * strideInPixels;
                int x = 0;

                while (x < width)
                {
                    if (count + 1 >= dat.Length)
                    {
                        return false;
                    }

                    ushort color = dat[count];
                    int run = Math.Min(dat[count + 1], width - x);
                    count += 2;

                    if (color != 0)
                    {
                        new Span<ushort>(line + x, run).Fill((ushort)(color ^ 0x8000));
                    }

                    x += run;
                }
            }

            return true;
        }

        /// <summary>
        /// True when <see cref="DecodeRle"/> would decode <paramref name="src"/> at this size: the same
        /// walk, without writing any pixels.
        /// </summary>
        internal static bool IsDecodableRle(ReadOnlySpan<byte> src, int width, int height)
        {
            ReadOnlySpan<int> lookup = MemoryMarshal.Cast<byte, int>(src);
            ReadOnlySpan<ushort> dat = MemoryMarshal.Cast<byte, ushort>(src);
            if (lookup.Length < height)
            {
                return false;
            }

            for (int y = 0; y < height; ++y)
            {
                long start = (long)lookup[y] * 2;
                if (start < 0 || start >= dat.Length)
                {
                    return false;
                }

                int count = (int)start;
                int x = 0;

                while (x < width)
                {
                    if (count + 1 >= dat.Length)
                    {
                        return false;
                    }

                    x += Math.Min(dat[count + 1], width - x);
                    count += 2;
                }
            }

            return true;
        }
    }
}
