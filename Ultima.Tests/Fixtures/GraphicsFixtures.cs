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
using System.IO;

namespace Ultima.Tests.Fixtures
{
    /// <summary>
    /// Synthetic gump entries. The row encoder writes what <see cref="Ultima.Gumps.GumpStore.Save"/> writes: a table of
    /// one int32 offset per row (in int32 units from the start of the entry), then per row
    /// (color, run) pairs of ushorts where an opaque color is stored with bit 15 flipped and 0 is
    /// transparent.
    /// </summary>
    public static class GumpFixture
    {
        public const int Width = 6;
        public const int Height = 3;

        /// <summary>
        /// 6x3 pixels: a row of runs, a fully transparent row, a row of one color.
        /// Opaque pixels have bit 15 set and are never exactly 0x8000, which would store as transparent.
        /// </summary>
        public static ushort[] Pixels6x3(int seed)
        {
            ushort a = (ushort)(0xFC00 - seed);
            ushort b = (ushort)(0x83E0 + seed);
            ushort c = (ushort)(0x801F + (seed * 2));
            ushort d = (ushort)(0xC210 + seed);

            return new ushort[]
            {
                a, a, b, 0, 0, c,
                0, 0, 0, 0, 0, 0,
                d, d, d, d, d, d
            };
        }

        public static byte[] Encode(int width, int height, ushort[] pixels)
        {
            MemoryStream ms = new MemoryStream();
            using (BinaryWriter w = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                for (int y = 0; y < height; ++y)
                {
                    w.Write(0);
                }

                for (int y = 0; y < height; ++y)
                {
                    int offset = (int)(ms.Position / 4);
                    long rowTable = y * 4;
                    long rowStart = ms.Position;
                    ms.Position = rowTable;
                    w.Write(offset);
                    ms.Position = rowStart;

                    int x = 0;
                    while (x < width)
                    {
                        int run = 1;
                        ushort c = pixels[(y * width) + x];
                        while (x + run < width && pixels[(y * width) + x + run] == c)
                        {
                            ++run;
                        }

                        w.Write(c == 0 ? c : (ushort)(c ^ 0x8000));
                        w.Write((short)run);
                        x += run;
                    }
                }
            }

            return ms.ToArray();
        }

        /// <summary>
        /// The idx extra field of a stored gump: width in the high half, height in the low half.
        /// </summary>
        public static int Extra(int width, int height)
        {
            return (width << 16) + height;
        }

        /// <summary>
        /// A gump idx/mul of <paramref name="slotCount"/> rows; an unused slot is (-1, 0, 0), as
        /// <see cref="Ultima.Gumps.GumpStore.Save"/> writes it.
        /// </summary>
        public static (byte[] Index, byte[] Data) Build(int slotCount, params (int Slot, ushort[] Pixels)[] gumps)
        {
            MulEntry[] slots = new MulEntry[slotCount];
            foreach ((int slot, ushort[] pixels) in gumps)
            {
                slots[slot] = new MulEntry(Encode(Width, Height, pixels), Extra(Width, Height));
            }

            return MulFixture.Build(slots, -1, 0, 0);
        }
    }

    /// <summary>
    /// Synthetic texmaps: 64x64 or 128x128 raw words, decoded as stored ^ 0x8000.
    /// </summary>
    public static class TextureFixture
    {
        /// <summary>
        /// Distinct raw words (bit 15 clear) for a texture of the given size.
        /// </summary>
        public static ushort[] Raw(int size, int seed)
        {
            ushort[] words = new ushort[size * size];
            for (int i = 0; i < words.Length; ++i)
            {
                words[i] = (ushort)(((i * 7) + (seed * 1009) + 1) & 0x7FFF);
            }

            return words;
        }

        public static byte[] Payload(ushort[] raw)
        {
            byte[] bytes = new byte[raw.Length * 2];
            Buffer.BlockCopy(raw, 0, bytes, 0, bytes.Length);
            return bytes;
        }

        public static ushort[] Decoded(ushort[] raw)
        {
            ushort[] pixels = new ushort[raw.Length];
            for (int i = 0; i < raw.Length; ++i)
            {
                pixels[i] = (ushort)(raw[i] ^ 0x8000);
            }

            return pixels;
        }

        /// <summary>
        /// The idx extra of a texture: 0 for 64x64, 1 for 128x128.
        /// </summary>
        public static int Extra(int size)
        {
            return size == 128 ? 1 : 0;
        }
    }

    /// <summary>
    /// Synthetic light.mul entries: one signed byte per pixel, the idx extra packs height and width.
    /// </summary>
    public static class LightFixture
    {
        public static byte[] Payload(sbyte[] values)
        {
            byte[] bytes = new byte[values.Length];
            for (int i = 0; i < values.Length; ++i)
            {
                bytes[i] = (byte)values[i];
            }

            return bytes;
        }

        public static int Extra(int width, int height)
        {
            return (height << 16) | width;
        }

        /// <summary>
        /// The pixel the SDK builds for a light value: the same level in the red, green and blue
        /// channels, 0x1F + value.
        /// </summary>
        public static ushort Pixel(int value)
        {
            int level = 0x1F + value;
            return (ushort)((level << 10) + (level << 5) + level);
        }
    }
}
