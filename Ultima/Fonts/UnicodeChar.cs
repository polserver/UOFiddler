using System;
using Ultima.Imaging;

namespace Ultima.Fonts
{
    public sealed class UnicodeChar
    {
        public byte[] Bytes { get; set; }
        public sbyte XOffset { get; set; }
        public sbyte YOffset { get; set; }
        public int Height { get; set; }
        public int Width { get; set; }

        /// <summary>
        /// Gets the image of the char; unset pixels are transparent, or white when <paramref name="fill"/> is set.
        /// Null for an empty char.
        /// </summary>
        /// <param name="fill"></param>
        /// <returns></returns>
        public UoImage GetImage(bool fill = false)
        {
            if ((Width == 0) || (Height == 0))
            {
                return null;
            }

            UoImage image = new UoImage(Width, Height, UoPixelFormat.Argb1555);
            Span<ushort> pixels = image.GetWritablePixels16();
            for (int y = 0; y < Height; ++y)
            {
                for (int x = 0; x < Width; ++x)
                {
                    if (IsPixelSet(Bytes, Width, x, y))
                    {
                        pixels[(y * Width) + x] = 0x8000;
                    }
                    else if (fill)
                    {
                        pixels[(y * Width) + x] = 0xffff;
                    }
                }
            }

            return image;
        }

        private static bool IsPixelSet(byte[] data, int width, int x, int y)
        {
            int offset = (x / 8) + (y * ((width + 7) / 8));
            if (offset > data.Length)
            {
                return false;
            }

            return (data[offset] & (1 << (7 - (x % 8)))) != 0;
        }

        /// <summary>
        /// Resets Buffer with an Argb1555 image; a pixel counts as set when it is exactly 0x8000.
        /// </summary>
        /// <param name="image"></param>
        public void SetBuffer(UoImage image)
        {
            ArgumentNullException.ThrowIfNull(image);
            if (image.Format != UoPixelFormat.Argb1555)
            {
                throw new ArgumentException("The image must be Argb1555.", nameof(image));
            }

            Bytes = new byte[image.Height * (((image.Width - 1) / 8) + 1)];

            XOffset = 0;
            YOffset = 0;

            Width = image.Width;
            Height = image.Height;

            ReadOnlySpan<ushort> pixels = image.Pixels16;
            for (int y = 0; y < image.Height; ++y)
            {
                for (int x = 0; x < image.Width; ++x)
                {
                    if (pixels[(y * image.Width) + x] != 0x8000)
                    {
                        continue;
                    }

                    int offset = (x / 8) + (y * ((image.Width + 7) / 8));
                    Bytes[offset] |= (byte)(1 << (7 - (x % 8)));
                }
            }
        }
    }
}
