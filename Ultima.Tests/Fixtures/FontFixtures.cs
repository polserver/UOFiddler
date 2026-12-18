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

using System.IO;

namespace Ultima.Tests.Fixtures
{
    /// <summary>
    /// Synthetic fonts.mul: ten fonts, each a header byte and 224 characters of (width, height, delimiter,
    /// raw 16 bit pixels). Raw pixels never have bit 15 set and are never 0, so the bitmap pixel
    /// (raw ^ 0x8000) saves back to the same word.
    /// </summary>
    public static class AsciiFontFixture
    {
        public static int Width(int character)
        {
            return 1 + (character % 3);
        }

        public static int Height(int character)
        {
            return 1 + ((character / 3) % 2);
        }

        public static ushort Raw(int seed, int font, int character, int pixel)
        {
            return (ushort)(1 + (((font * 1000) + (character * 13) + (pixel * 3) + (seed * 101)) % 0x7FFE));
        }

        /// <summary>
        /// The bitmap pixels character <paramref name="character"/> of font <paramref name="font"/> reads as.
        /// </summary>
        public static ushort[] Pixels(int seed, int font, int character)
        {
            ushort[] pixels = new ushort[Width(character) * Height(character)];
            for (int i = 0; i < pixels.Length; ++i)
            {
                pixels[i] = (ushort)(Raw(seed, font, character, i) ^ 0x8000);
            }

            return pixels;
        }

        public static byte[] Build(int seed)
        {
            MemoryStream ms = new MemoryStream();
            using (BinaryWriter w = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                for (int font = 0; font < 10; ++font)
                {
                    w.Write((byte)(seed + font));
                    for (int k = 0; k < 224; ++k)
                    {
                        w.Write((byte)Width(k));
                        w.Write((byte)Height(k));
                        w.Write((byte)(k & 0x0F));
                        for (int p = 0; p < Width(k) * Height(k); ++p)
                        {
                            w.Write(Raw(seed, font, k, p));
                        }
                    }
                }
            }

            return ms.ToArray();
        }
    }

    /// <summary>
    /// Synthetic unifont*.mul: an offset per character, a zero word after the table, then each present
    /// character as (x offset, y offset, width, height, bit rows) in character order - the layout
    /// <see cref="Ultima.Fonts.UnicodeFontStore.Save"/> writes.
    /// </summary>
    public static class UnicodeFontFixture
    {
        public static readonly int[] Characters = { 0x41, 0x42, 0x263A };

        public static int Width(int character)
        {
            return 3 + (character % 7);
        }

        public static int Height(int character)
        {
            return 2 + (character % 3);
        }

        public static sbyte XOffset(int seed, int character)
        {
            return (sbyte)(seed - (character % 4));
        }

        public static byte[] Rows(int seed, int character)
        {
            byte[] rows = new byte[Height(character) * (((Width(character) - 1) / 8) + 1)];
            for (int i = 0; i < rows.Length; ++i)
            {
                rows[i] = (byte)(((character * 31) + (i * 17) + (seed * 7)) & 0xFF);
            }

            return rows;
        }

        public static byte[] Build(int seed)
        {
            MemoryStream ms = new MemoryStream();
            using (BinaryWriter w = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                ms.SetLength((0x10000 * 4) + 4);
                ms.Position = (0x10000 * 4) + 4;
                foreach (int c in Characters)
                {
                    int offset = (int)ms.Position;
                    w.Write(XOffset(seed, c));
                    w.Write((sbyte)(c % 5));
                    w.Write((byte)Width(c));
                    w.Write((byte)Height(c));
                    w.Write(Rows(seed, c));

                    long end = ms.Position;
                    ms.Position = c * 4;
                    w.Write(offset);
                    ms.Position = end;
                }
            }

            return ms.ToArray();
        }
    }
}
