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
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Ultima.Imaging;

namespace Ultima.Gdi
{
    /// <summary>Conversions between <see cref="UoImage"/> and GDI+ <see cref="Bitmap"/>.</summary>
    public static class UoImageGdiExtensions
    {
        private static readonly ConditionalWeakTable<UoImage, Bitmap> _sharedBitmaps = new();

        public static PixelFormat ToGdiPixelFormat(this UoPixelFormat format)
        {
            return format switch
            {
                UoPixelFormat.Argb1555 => PixelFormat.Format16bppArgb1555,
                UoPixelFormat.Rgb555 => PixelFormat.Format16bppRgb555,
                UoPixelFormat.Indexed8 => PixelFormat.Format8bppIndexed,
                UoPixelFormat.Argb32 => PixelFormat.Format32bppArgb,
                _ => throw new ArgumentOutOfRangeException(nameof(format))
            };
        }

        /// <summary>
        /// New bitmap the caller owns. Null in, null out; an empty image (width or height 0) also gives null,
        /// because GDI+ has no zero-size bitmaps.
        /// </summary>
        public static Bitmap ToBitmap(this UoImage image)
        {
            if (image == null || image.Width == 0 || image.Height == 0)
            {
                return null;
            }

            Bitmap bitmap = new Bitmap(image.Width, image.Height, image.Format.ToGdiPixelFormat());
            try
            {
                if (image.Format == UoPixelFormat.Indexed8)
                {
                    SetPalette(bitmap, image.Palette);
                }

                CopyPixels(image, bitmap);
                return bitmap;
            }
            catch
            {
                bitmap.Dispose();
                throw;
            }
        }

        /// <summary>
        /// One bitmap per frozen image instance, shared by every caller; do not dispose it.
        /// For the UI thread only: GDI+ objects are not thread-safe, so background work uses <see cref="ToBitmap"/>.
        /// Null for a null or empty image.
        /// </summary>
        public static Bitmap ToSharedBitmap(this UoImage image)
        {
            if (image == null || image.Width == 0 || image.Height == 0)
            {
                return null;
            }

            if (!image.IsFrozen)
            {
                throw new InvalidOperationException("Only frozen images can have a shared bitmap.");
            }

            return _sharedBitmaps.GetValue(image, static key => key.ToBitmap());
        }

        /// <summary>Copies the pixels (and palette) into <paramref name="target"/>, which must match in size and format.</summary>
        public static void CopyTo(this UoImage image, Bitmap target)
        {
            ArgumentNullException.ThrowIfNull(image);
            ArgumentNullException.ThrowIfNull(target);

            if (target.Width != image.Width || target.Height != image.Height)
            {
                throw new ArgumentException("The bitmap size does not match the image.", nameof(target));
            }

            if (target.PixelFormat != image.Format.ToGdiPixelFormat())
            {
                throw new ArgumentException("The bitmap pixel format does not match the image.", nameof(target));
            }

            if (image.Format == UoPixelFormat.Indexed8)
            {
                SetPalette(target, image.Palette);
            }

            CopyPixels(image, target);
        }

        /// <summary>Reads the bitmap in <paramref name="format"/>; GDI converts when the formats differ.</summary>
        public static UoImage ToUoImage(this Bitmap bitmap, UoPixelFormat format)
        {
            if (bitmap == null)
            {
                return null;
            }

            PixelFormat gdiFormat = format.ToGdiPixelFormat();
            if (format == UoPixelFormat.Indexed8 && (bitmap.PixelFormat & PixelFormat.Indexed) == 0)
            {
                throw new ArgumentException("An indexed image needs an indexed source bitmap.", nameof(bitmap));
            }

            UoImage image = new UoImage(bitmap.Width, bitmap.Height, format);
            if (format == UoPixelFormat.Indexed8)
            {
                Color[] entries = bitmap.Palette.Entries;
                int count = Math.Min(entries.Length, image.Palette.Length);
                for (int i = 0; i < count; ++i)
                {
                    image.Palette[i] = (uint)entries[i].ToArgb();
                }
            }

            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, image.Width, image.Height), ImageLockMode.ReadOnly, gdiFormat);
            try
            {
                Span<byte> destination = image.GetWritableBytes();
                byte[] row = new byte[image.Stride];
                for (int y = 0; y < image.Height; ++y)
                {
                    Marshal.Copy(data.Scan0 + (y * data.Stride), row, 0, row.Length);
                    row.CopyTo(destination.Slice(y * image.Stride, image.Stride));
                }
            }
            finally
            {
                bitmap.UnlockBits(data);
            }

            return image;
        }

        private static void CopyPixels(UoImage image, Bitmap bitmap)
        {
            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, image.Width, image.Height), ImageLockMode.WriteOnly, bitmap.PixelFormat);
            try
            {
                ReadOnlySpan<byte> source = image.Bytes;
                byte[] row = new byte[image.Stride];
                for (int y = 0; y < image.Height; ++y)
                {
                    source.Slice(y * image.Stride, image.Stride).CopyTo(row);
                    Marshal.Copy(row, 0, data.Scan0 + (y * data.Stride), row.Length);
                }
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
        }

        private static void SetPalette(Bitmap bitmap, uint[] palette)
        {
            // GDI+ hands out a copy of the palette: change it and assign it back.
            ColorPalette colorPalette = bitmap.Palette;
            int count = Math.Min(colorPalette.Entries.Length, palette.Length);
            for (int i = 0; i < count; ++i)
            {
                colorPalette.Entries[i] = Color.FromArgb((int)palette[i]);
            }

            bitmap.Palette = colorPalette;
        }
    }
}
