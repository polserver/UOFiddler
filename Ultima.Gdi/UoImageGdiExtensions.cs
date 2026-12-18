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
using System.Buffers;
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
        private static readonly ConditionalWeakTable<UoImage, SharedBitmap> _sharedBitmaps = new();

        // Palette last written by CopyTo, so a repaint with the same palette skips the GDI+ palette round trip.
        private static readonly ConditionalWeakTable<Bitmap, uint[]> _copiedPalettes = new();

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

            // A losing racer's holder is never published and frees its bitmap from its finalizer.
            return _sharedBitmaps.GetValue(image, static key => new SharedBitmap(key.ToBitmap())).Bitmap;
        }

        /// <summary>
        /// Copies the pixels (and palette) into <paramref name="target"/>, which must match in size and format.
        /// An indexed target's palette is only rewritten when it differs from the one the last call wrote.
        /// </summary>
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
                if (!_copiedPalettes.TryGetValue(target, out uint[] copied) || !copied.AsSpan().SequenceEqual(image.Palette))
                {
                    SetPalette(target, image.Palette);
                    _copiedPalettes.AddOrUpdate(target, (uint[])image.Palette.Clone());
                }
            }

            CopyPixels(image, target);
        }

        /// <summary>
        /// Reads the bitmap in <paramref name="format"/>; GDI converts between the non-indexed formats.
        /// <see cref="UoPixelFormat.Indexed8"/> needs a <see cref="PixelFormat.Format8bppIndexed"/> source.
        /// </summary>
        public static UoImage ToUoImage(this Bitmap bitmap, UoPixelFormat format)
        {
            if (bitmap == null)
            {
                return null;
            }

            PixelFormat gdiFormat = format.ToGdiPixelFormat();
            if (format == UoPixelFormat.Indexed8 && bitmap.PixelFormat != PixelFormat.Format8bppIndexed)
            {
                throw new ArgumentException("An indexed image needs an 8 bpp indexed source bitmap.", nameof(bitmap));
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
            byte[] row = ArrayPool<byte>.Shared.Rent(image.Stride);
            try
            {
                Span<byte> destination = image.GetWritableBytes();
                for (int y = 0; y < image.Height; ++y)
                {
                    Marshal.Copy(data.Scan0 + (y * data.Stride), row, 0, image.Stride);
                    row.AsSpan(0, image.Stride).CopyTo(destination.Slice(y * image.Stride, image.Stride));
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(row);
                bitmap.UnlockBits(data);
            }

            return image;
        }

        private static void CopyPixels(UoImage image, Bitmap bitmap)
        {
            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, image.Width, image.Height), ImageLockMode.WriteOnly, bitmap.PixelFormat);
            byte[] row = ArrayPool<byte>.Shared.Rent(image.Stride);
            try
            {
                ReadOnlySpan<byte> source = image.Bytes;
                for (int y = 0; y < image.Height; ++y)
                {
                    source.Slice(y * image.Stride, image.Stride).CopyTo(row);
                    Marshal.Copy(row, 0, data.Scan0 + (y * data.Stride), image.Stride);
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(row);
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

        /// <summary>
        /// Owns a shared bitmap for as long as its image lives. GDI+ memory is invisible to the GC, so the holder
        /// reports it as memory pressure: evicted images are then collected, and their bitmaps freed, in step with
        /// how much native memory they hold rather than only when managed memory runs low.
        /// </summary>
        private sealed class SharedBitmap
        {
            private readonly long _bytes;

            public SharedBitmap(Bitmap bitmap)
            {
                Bitmap = bitmap;
                _bytes = (long)bitmap.Width * bitmap.Height * Image.GetPixelFormatSize(bitmap.PixelFormat) / 8;
                GC.AddMemoryPressure(_bytes);
            }

            public Bitmap Bitmap { get; }

            ~SharedBitmap()
            {
                Bitmap.Dispose();
                GC.RemoveMemoryPressure(_bytes);
            }
        }
    }
}
