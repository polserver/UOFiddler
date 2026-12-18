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
using Ultima.Gdi;
using Ultima.Imaging;

namespace Ultima.GoldenTests
{
    /// <summary>
    /// Feeds a bitmap into a <see cref="GoldenHasher"/>: size, pixel format, palette for indexed
    /// formats, then each row's pixels in the bitmap's own format. Stride padding is never read, so the
    /// hash only depends on pixels a caller can see.
    /// </summary>
    public static class BitmapHasher
    {
        public static void Add(GoldenHasher hasher, Bitmap bitmap)
        {
            if (bitmap == null)
            {
                hasher.AddMarker("null-bitmap");
                return;
            }

            int width = bitmap.Width;
            int height = bitmap.Height;
            PixelFormat format = bitmap.PixelFormat;

            hasher.AddMarker("bitmap");
            hasher.Add(width);
            hasher.Add(height);
            hasher.Add((int)format);

            if ((format & PixelFormat.Indexed) != 0)
            {
                Color[] entries = bitmap.Palette.Entries;
                hasher.Add(entries.Length);
                foreach (Color entry in entries)
                {
                    hasher.Add(entry.ToArgb());
                }
            }

            if (width <= 0 || height <= 0)
            {
                return;
            }

            int bitsPerPixel = Image.GetPixelFormatSize(format);
            int rowBytes = ((width * bitsPerPixel) + 7) / 8;
            // Bits past the last pixel of a sub-byte format are padding as well.
            int tailBits = (width * bitsPerPixel) % 8;

            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, format);
            try
            {
                byte[] row = new byte[rowBytes];
                for (int y = 0; y < height; ++y)
                {
                    IntPtr line = data.Scan0 + (y * data.Stride);
                    System.Runtime.InteropServices.Marshal.Copy(line, row, 0, rowBytes);

                    if (tailBits != 0)
                    {
                        // Indexed GDI+ formats store the leftmost pixel in the high bits.
                        row[rowBytes - 1] &= (byte)(0xFF << (8 - tailBits));
                    }

                    hasher.AppendRaw(row);
                }
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
        }

        /// <summary>Emits exactly what the <see cref="Bitmap"/> overload emits for the same pixels in the mapped GDI format.</summary>
        public static void Add(GoldenHasher hasher, UoImage image)
        {
            // The GDI path has no zero-size bitmaps (ToBitmap gives null), so an empty image hashes as null.
            if (image == null || image.Width == 0 || image.Height == 0)
            {
                hasher.AddMarker("null-bitmap");
                return;
            }

            hasher.AddMarker("bitmap");
            hasher.Add(image.Width);
            hasher.Add(image.Height);
            hasher.Add((int)image.Format.ToGdiPixelFormat());

            if (image.Format == UoPixelFormat.Indexed8)
            {
                hasher.Add(image.Palette.Length);
                foreach (uint entry in image.Palette)
                {
                    hasher.Add((int)entry);
                }
            }

            ReadOnlySpan<byte> bytes = image.Bytes;
            for (int y = 0; y < image.Height; ++y)
            {
                hasher.AppendRaw(bytes.Slice(y * image.Stride, image.Stride));
            }
        }
    }
}
