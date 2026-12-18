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
using System.Collections.Generic;
using System.IO;

namespace Ultima.Tests.Fixtures
{
    /// <summary>
    /// Synthetic art: land and static entry encoders, and art.mul / artidx.mul builders in the shape
    /// <see cref="Ultima.Art.ArtStore.Save"/> writes, so a loaded fixture saves back to the same bytes.
    /// </summary>
    public static class ArtFixture
    {
        /// <summary>Slot count of an index that makes the SDK take the High Seas (new) layouts.</summary>
        public const int HighSeasSlots = 0x13FDC;

        /// <summary>Slot count of an index that keeps the old layouts.</summary>
        public const int ClassicSlots = 0x4100;

        /// <summary>Static art entries start at this slot, after the 0x4000 land tiles.</summary>
        public const int StaticBase = 0x4000;

        /// <summary>Land tile art is 1012 words: two triangular halves of 506 pixels.</summary>
        public const int LandWords = 1012;

        /// <summary>
        /// Distinct raw land words (bit 15 clear, as stored) for the given seed.
        /// </summary>
        public static ushort[] LandRaw(int seed)
        {
            ushort[] words = new ushort[LandWords];
            for (int i = 0; i < words.Length; ++i)
            {
                words[i] = (ushort)(((i * 31) + (seed * 977) + 1) & 0x7FFF);
            }

            return words;
        }

        public static byte[] EncodeLand(ushort[] raw)
        {
            byte[] bytes = new byte[raw.Length * 2];
            Buffer.BlockCopy(raw, 0, bytes, 0, bytes.Length);
            return bytes;
        }

        /// <summary>
        /// The 44x44 pixels the decoder must produce for <paramref name="raw"/>: the words fill a
        /// diamond top to bottom, each opaque (bit 15 set), the corners stay transparent.
        /// </summary>
        public static ushort[] LandPixels(ushort[] raw)
        {
            ushort[] pixels = new ushort[44 * 44];
            int next = 0;
            for (int y = 0; y < 44; ++y)
            {
                int offset;
                int run;
                if (y < 22)
                {
                    offset = 21 - y;
                    run = 2 + (2 * y);
                }
                else
                {
                    offset = y - 22;
                    run = 44 - (2 * (y - 22));
                }

                for (int i = 0; i < run; ++i)
                {
                    pixels[(y * 44) + offset + i] = (ushort)(raw[next++] | 0x8000);
                }
            }

            return pixels;
        }

        /// <summary>
        /// Encodes a static from 1555 pixels (bit 15 set = opaque, transparent pixels are skipped) the
        /// way <see cref="Ultima.Art.ArtStore.Save"/> does: header 1234, width, height, a row offset table, then per row
        /// (skip, run, colors...) runs ended by (0, 0). Colors are stored with bit 15 flipped.
        /// </summary>
        public static byte[] EncodeStatic(int width, int height, ushort[] pixels)
        {
            List<ushort> data = new List<ushort>();
            ushort[] rowOffsets = new ushort[height];

            for (int y = 0; y < height; ++y)
            {
                rowOffsets[y] = (ushort)data.Count;
                int x = 0;
                while (true)
                {
                    int start = x;
                    while (start < width && (pixels[(y * width) + start] & 0x8000) == 0)
                    {
                        ++start;
                    }

                    if (start >= width)
                    {
                        break;
                    }

                    int end = start + 1;
                    while (end < width && (pixels[(y * width) + end] & 0x8000) != 0)
                    {
                        ++end;
                    }

                    data.Add((ushort)(start - x));
                    data.Add((ushort)(end - start));
                    for (int i = start; i < end; ++i)
                    {
                        data.Add((ushort)(pixels[(y * width) + i] ^ 0x8000));
                    }

                    x = end;
                }

                data.Add(0);
                data.Add(0);
            }

            MemoryStream ms = new MemoryStream();
            using (BinaryWriter w = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                w.Write(1234);
                w.Write((short)width);
                w.Write((short)height);
                foreach (ushort offset in rowOffsets)
                {
                    w.Write(offset);
                }

                foreach (ushort word in data)
                {
                    w.Write(word);
                }
            }

            return ms.ToArray();
        }

        /// <summary>
        /// A 5x4 static with transparent gaps, runs of several pixels, a one pixel run at the right
        /// edge and a fully transparent row. Opaque pixels derive from <paramref name="seed"/>.
        /// </summary>
        public static ushort[] StaticPixels(int seed)
        {
            ushort[] pixels = new ushort[5 * 4];
            int[][] opaque =
            {
                new[] { 0, 1, 3 },
                Array.Empty<int>(),
                new[] { 1, 2, 3, 4 },
                new[] { 4 }
            };

            for (int y = 0; y < 4; ++y)
            {
                foreach (int x in opaque[y])
                {
                    pixels[(y * 5) + x] = (ushort)(0x8000 | ((((y * 5) + x + 1 + (seed * 50)) * 13) & 0x7FFF));
                }
            }

            return pixels;
        }

        public const int StaticWidth = 5;
        public const int StaticHeight = 4;

        /// <summary>
        /// An art idx/mul as <see cref="Ultima.Art.ArtStore.Save"/> writes it: <paramref name="slotCount"/> rows, an
        /// unused slot is (-1, 0, -1), a used one has extra 0. Keys of <paramref name="entries"/> are slots
        /// (static id + <see cref="StaticBase"/>).
        /// </summary>
        public static (byte[] Index, byte[] Data) Build(int slotCount, IReadOnlyDictionary<int, byte[]> entries)
        {
            MulEntry[] slots = new MulEntry[slotCount];
            foreach (KeyValuePair<int, byte[]> pair in entries)
            {
                slots[pair.Key] = new MulEntry(pair.Value);
            }

            return MulFixture.Build(slots, -1, 0, -1);
        }

        /// <summary>
        /// Writes only an art index of <paramref name="slotCount"/> unused slots and an empty art.mul.
        /// The index length alone decides the tiledata and multi layouts.
        /// </summary>
        public static void WriteIndexOnly(SyntheticDirectory directory, int slotCount)
        {
            (byte[] index, byte[] data) = Build(slotCount, new Dictionary<int, byte[]>());
            directory.Write("artidx.mul", index);
            directory.Write("art.mul", data);
        }
    }
}
