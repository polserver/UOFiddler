using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace Ultima
{
    public sealed class UnicodeFont
    {
        public UnicodeChar[] Chars { get; }

        public UnicodeFont()
        {
            Chars = new UnicodeChar[0x10000];
        }

        /// <summary>
        /// Returns width of text
        /// </summary>
        /// <param name="text"></param>
        /// <returns></returns>
        public int GetWidth(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 0;
            }

            int width = 0;
            foreach (var character in text)
            {
                int c = character % 0x10000;
                width += Chars[c].Width;
                width += Chars[c].XOffset;
            }

            return width;
        }

        /// <summary>
        /// Returns max height of text
        /// </summary>
        /// <param name="text"></param>
        /// <returns></returns>
        public int GetHeight(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 0;
            }

            int height = 0;
            foreach (var character in text)
            {
                int c = character % 0x10000;
                height = Math.Max(height, Chars[c].Height + Chars[c].YOffset);
            }

            return height;
        }
    }

    public sealed class UnicodeChar
    {
        public byte[] Bytes { get; set; }
        public sbyte XOffset { get; set; }
        public sbyte YOffset { get; set; }
        public int Height { get; set; }
        public int Width { get; set; }

        /// <summary>
        /// Gets Bitmap of Char with Background -1
        /// </summary>
        /// <param name="fill"></param>
        /// <returns></returns>
        public unsafe Bitmap GetImage(bool fill = false)
        {
            if ((Width == 0) || (Height == 0))
            {
                return null;
            }

            var bmp = new Bitmap(Width, Height, PixelFormat.Format16bppArgb1555);
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.WriteOnly, PixelFormat.Format16bppArgb1555);
            var line = (ushort*)bd.Scan0;
            int delta = bd.Stride >> 1;
            for (int y = 0; y < Height; ++y, line += delta)
            {
                ushort* cur = line;
                for (int x = 0; x < Width; ++x)
                {
                    if (IsPixelSet(Bytes, Width, x, y))
                    {
                        cur[x] = 0x8000;
                    }
                    else if (fill)
                    {
                        cur[x] = 0xffff;
                    }
                }
            }
            bmp.UnlockBits(bd);

            return bmp;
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
        /// Resets Buffer with Bitmap
        /// </summary>
        /// <param name="bmp"></param>
        public unsafe void SetBuffer(Bitmap bmp)
        {
            Bytes = new byte[bmp.Height * (((bmp.Width - 1) / 8) + 1)];

            XOffset = 0;
            YOffset = 0;

            Width = bmp.Width;
            Height = bmp.Height;

            var bd = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format16bppArgb1555);
            var line = (ushort*)bd.Scan0;
            int delta = bd.Stride >> 1;

            for (int y = 0; y < bmp.Height; ++y, line += delta)
            {
                ushort* cur = line;
                for (int x = 0; x < bmp.Width; ++x)
                {
                    if (cur[x] != 0x8000)
                    {
                        continue;
                    }

                    int offset = (x / 8) + (y * ((bmp.Width + 7) / 8));
                    Bytes[offset] |= (byte)(1 << (7 - (x % 8)));
                }
            }

            bmp.UnlockBits(bd);
        }
    }

    /// <summary>
    /// The unicode fonts of <see cref="UltimaClient.Default"/> (see <see cref="UnicodeFontStore"/>).
    /// </summary>
    public static class UnicodeFonts
    {
        /// <inheritdoc cref="IUnicodeFontStore.Fonts"/>
        public static UnicodeFont[] Fonts => UltimaClient.Default.UnicodeFonts.Fonts;

        /// <summary>
        /// Reads unifont*.mul
        /// </summary>
        public static void Initialize()
        {
            UltimaClient.Default.UnicodeFonts.Initialize();
        }

        /// <summary>
        /// Draws Text with font in Bitmap and returns
        /// </summary>
        public static Bitmap WriteText(int fontId, string text)
        {
            return UltimaClient.Default.UnicodeFonts.WriteText(fontId, text);
        }

        /// <summary>
        /// Saves Font and returns string Filename
        /// </summary>
        public static string Save(string path, int fileType)
        {
            return UltimaClient.Default.UnicodeFonts.Save(path, fileType);
        }
    }
}
