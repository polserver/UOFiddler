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
using SkiaSharp;
using Ultima.Imaging;

namespace Ultima.Skia
{
    /// <summary>
    /// Conversions between <see cref="UoImage"/> and SkiaSharp <see cref="SKBitmap"/>. Skia bitmaps are always
    /// <see cref="SKColorType.Bgra8888"/> with <see cref="SKAlphaType.Unpremul"/>, so a round trip keeps every value.
    /// On Linux the consumer adds a SkiaSharp native-assets package (e.g. SkiaSharp.NativeAssets.Linux.NoDependencies).
    /// </summary>
    public static class UoImageSkiaExtensions
    {
        /// <summary>
        /// New bitmap the caller owns, or null for a null or empty image. 1555 and 555 channels are expanded as
        /// (c &lt;&lt; 3) | (c &gt;&gt; 2), like <see cref="UoImage.DrawImage"/> and GDI+. <see cref="UoPixelFormat.Argb1555"/>:
        /// bit 15 set gives alpha 0xFF, clear gives alpha 0 with the channels still expanded (what GDI+ gives).
        /// <see cref="UoPixelFormat.Rgb555"/>: bit 15 is ignored, alpha 0xFF. <see cref="UoPixelFormat.Indexed8"/>:
        /// each index through the palette. <see cref="UoPixelFormat.Argb32"/>: copied as is.
        /// </summary>
        public static SKBitmap ToSKBitmap(this UoImage image)
        {
            if (image == null || image.Width == 0 || image.Height == 0)
            {
                return null;
            }

            SKBitmap bitmap = new SKBitmap(new SKImageInfo(image.Width, image.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul));
            try
            {
                Span<byte> target = bitmap.GetPixelSpan();
                int rowBytes = bitmap.RowBytes;
                for (int y = 0; y < image.Height; ++y)
                {
                    Span<uint> row = MemoryMarshal.Cast<byte, uint>(target.Slice(y * rowBytes, image.Width * 4));
                    WriteRow(image, y, row);
                }

                bitmap.NotifyPixelsChanged();
                return bitmap;
            }
            catch
            {
                bitmap.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Reads the bitmap in <paramref name="format"/>; Skia converts other color types to unpremultiplied
        /// BGRA first. <see cref="UoPixelFormat.Argb1555"/>: alpha of 0x80 or more sets 0x8000, channels &gt;&gt; 3.
        /// <see cref="UoPixelFormat.Rgb555"/>: channels &gt;&gt; 3, bit 15 clear. <see cref="UoPixelFormat.Argb32"/>: exact.
        /// A bitmap with <see cref="SKAlphaType.Opaque"/> reads as alpha 0xFF whatever its alpha bytes hold.
        /// <see cref="UoPixelFormat.Indexed8"/> is not supported: Skia has no indexed bitmaps.
        /// </summary>
        public static UoImage ToUoImage(this SKBitmap bitmap, UoPixelFormat format)
        {
            if (bitmap == null)
            {
                return null;
            }

            if (format == UoPixelFormat.Indexed8)
            {
                throw new NotSupportedException("Skia has no indexed bitmaps.");
            }

            SKBitmap converted = null;
            SKBitmap source = bitmap;
            try
            {
                if (bitmap.ColorType != SKColorType.Bgra8888 || bitmap.AlphaType == SKAlphaType.Premul)
                {
                    converted = new SKBitmap(new SKImageInfo(bitmap.Width, bitmap.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul));
                    using SKPixmap from = bitmap.PeekPixels();
                    using SKPixmap to = converted.PeekPixels();
                    if (from == null || to == null || !from.ReadPixels(to))
                    {
                        throw new NotSupportedException($"Cannot convert a {bitmap.ColorType} bitmap.");
                    }

                    source = converted;
                }

                // An opaque bitmap's alpha bytes are undefined: read every pixel as alpha 0xFF.
                uint alphaMask = bitmap.AlphaType == SKAlphaType.Opaque ? 0xFF000000u : 0u;
                UoImage image = new UoImage(source.Width, source.Height, format);
                ReadOnlySpan<byte> pixels = source.GetPixelSpan();
                int rowBytes = source.RowBytes;
                for (int y = 0; y < image.Height; ++y)
                {
                    ReadOnlySpan<uint> row = MemoryMarshal.Cast<byte, uint>(pixels.Slice(y * rowBytes, image.Width * 4));
                    ReadRow(row, image, y, alphaMask);
                }

                return image;
            }
            finally
            {
                converted?.Dispose();
            }
        }

        private static void WriteRow(UoImage image, int y, Span<uint> row)
        {
            int start = y * image.Width;
            switch (image.Format)
            {
                case UoPixelFormat.Argb1555:
                {
                    ReadOnlySpan<ushort> source = image.Pixels16.Slice(start, image.Width);
                    for (int x = 0; x < row.Length; ++x)
                    {
                        uint alpha = (source[x] & 0x8000) != 0 ? 0xFF000000u : 0u;
                        row[x] = alpha | Expand555(source[x]);
                    }

                    break;
                }
                case UoPixelFormat.Rgb555:
                {
                    ReadOnlySpan<ushort> source = image.Pixels16.Slice(start, image.Width);
                    for (int x = 0; x < row.Length; ++x)
                    {
                        row[x] = 0xFF000000u | Expand555(source[x]);
                    }

                    break;
                }
                case UoPixelFormat.Indexed8:
                {
                    ReadOnlySpan<byte> source = image.Bytes.Slice(start, image.Width);
                    uint[] palette = image.Palette;
                    for (int x = 0; x < row.Length; ++x)
                    {
                        row[x] = palette[source[x]];
                    }

                    break;
                }
                case UoPixelFormat.Argb32:
                    image.Pixels32.Slice(start, image.Width).CopyTo(row);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(image));
            }
        }

        private static void ReadRow(ReadOnlySpan<uint> row, UoImage image, int y, uint alphaMask)
        {
            int start = y * image.Width;
            switch (image.Format)
            {
                case UoPixelFormat.Argb1555:
                case UoPixelFormat.Rgb555:
                {
                    bool alpha = image.Format == UoPixelFormat.Argb1555;
                    Span<ushort> target = image.GetWritablePixels16().Slice(start, image.Width);
                    for (int x = 0; x < row.Length; ++x)
                    {
                        uint c = row[x] | alphaMask;
                        uint value = (((c >> 19) & 0x1F) << 10) | (((c >> 11) & 0x1F) << 5) | ((c >> 3) & 0x1F);
                        if (alpha && (c >> 24) >= 0x80)
                        {
                            value |= 0x8000;
                        }

                        target[x] = (ushort)value;
                    }

                    break;
                }
                case UoPixelFormat.Argb32:
                {
                    Span<uint> target = image.GetWritablePixels32().Slice(start, image.Width);
                    row.CopyTo(target);
                    if (alphaMask != 0)
                    {
                        for (int x = 0; x < target.Length; ++x)
                        {
                            target[x] |= alphaMask;
                        }
                    }

                    break;
                }
                default:
                    throw new ArgumentOutOfRangeException(nameof(image));
            }
        }

        /// <summary>The 555 channels of <paramref name="c"/> as 0x00RRGGBB, each expanded as (c &lt;&lt; 3) | (c &gt;&gt; 2).</summary>
        private static uint Expand555(uint c)
        {
            uint r = (c >> 10) & 0x1F;
            uint g = (c >> 5) & 0x1F;
            uint b = c & 0x1F;
            r = (r << 3) | (r >> 2);
            g = (g << 3) | (g >> 2);
            b = (b << 3) | (b >> 2);
            return (r << 16) | (g << 8) | b;
        }
    }
}
