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
    /// The pixel format of gumps.mul entries, which needs no client.
    /// </summary>
    public static class GumpCodec
    {
        /// <summary>
        /// Decodes a gumpart.mul entry, or a verdata gump patch, whose index extra packs the size as
        /// (width &lt;&lt; 16) | height. See <see cref="DecodeBitmap"/>.
        /// </summary>
        public static Bitmap DecodeEntryBitmap(ReadOnlySpan<byte> src, int extra)
        {
            return DecodeBitmap(src, (extra >> 16) & 0xFFFF, extra & 0xFFFF);
        }

        /// <summary>
        /// Decodes uncompressed gump RLE into a new bitmap. Returns null for a size outside 1..0xFFFF or
        /// data that does not decode.
        /// </summary>
        public static unsafe Bitmap DecodeBitmap(ReadOnlySpan<byte> src, int width, int height)
        {
            if (width <= 0 || height <= 0 || width > 0xFFFF || height > 0xFFFF)
            {
                return null;
            }

            Bitmap bmp = new Bitmap(width, height, PixelFormat.Format16bppArgb1555);
            BitmapData bd = bmp.LockBits(
                new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format16bppArgb1555);

            bool decoded;
            try
            {
                decoded = DecodeRle(src, (ushort*)bd.Scan0, width, height, bd.Stride >> 1);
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
