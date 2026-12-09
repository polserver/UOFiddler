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
using System.Text;

namespace Ultima.Tests.Fixtures
{
    /// <summary>
    /// One synthetic hue.
    /// </summary>
    public sealed class HueSpec
    {
        public string Name { get; set; }

        public ushort[] Colors { get; set; }

        public ushort TableStart { get; set; }

        public ushort TableEnd { get; set; }
    }

    /// <summary>
    /// Synthetic hues.mul: blocks of a 4 byte header and 8 hues, each hue 32 colors, table start and
    /// end (ushort) and a 20 byte name.
    /// </summary>
    public static class HueFixture
    {
        public const int BlockSize = 4 + (8 * 88);

        /// <summary>
        /// A hue for <paramref name="index"/> whose colors are all non zero and below 0x8000. The SDK
        /// replaces 0 and anything with bit 15 set by 1 when it loads, so such colors would not save
        /// back to the same bytes.
        /// </summary>
        public static HueSpec Default(int index)
        {
            ushort[] colors = new ushort[32];
            for (int i = 0; i < colors.Length; ++i)
            {
                colors[i] = (ushort)((0x0421 * ((index + i) % 31)) + 1);
            }

            return new HueSpec
            {
                Name = "Hue " + index,
                Colors = colors,
                TableStart = (ushort)(0x0100 + index),
                TableEnd = (ushort)(0x0200 + index)
            };
        }

        public static byte[] Build(int blockCount, Func<int, HueSpec> hue = null)
        {
            hue ??= Default;
            MemoryStream ms = new MemoryStream();
            using (BinaryWriter w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
            {
                int index = 0;
                for (int block = 0; block < blockCount; ++block)
                {
                    w.Write(0x1000 + block);
                    for (int j = 0; j < 8; ++j, ++index)
                    {
                        HueSpec spec = hue(index);
                        foreach (ushort color in spec.Colors)
                        {
                            w.Write(color);
                        }

                        w.Write(spec.TableStart);
                        w.Write(spec.TableEnd);
                        w.Write(NameField(spec.Name));
                    }
                }
            }

            return ms.ToArray();
        }

        public static byte[] NameField(string name)
        {
            byte[] field = new byte[20];
            byte[] bytes = Encoding.Latin1.GetBytes(name);
            Array.Copy(bytes, field, Math.Min(bytes.Length, 20));
            return field;
        }
    }

    /// <summary>
    /// One synthetic land tile.
    /// </summary>
    public sealed class LandSpec
    {
        public ulong Flags { get; set; }

        public ushort TextureId { get; set; }

        public string Name { get; set; }
    }

    /// <summary>
    /// One synthetic item tile.
    /// </summary>
    public sealed class ItemSpec
    {
        public ulong Flags { get; set; }

        public byte Weight { get; set; }

        public byte Quality { get; set; }

        public short MiscData { get; set; }

        public byte Unk2 { get; set; }

        public byte Quantity { get; set; }

        public short Animation { get; set; }

        public byte Unk3 { get; set; }

        public byte Hue { get; set; }

        public byte StackingOffset { get; set; }

        public byte Value { get; set; }

        public byte Height { get; set; }

        public string Name { get; set; }
    }

    /// <summary>
    /// Synthetic tiledata.mul in both layouts: 512 land blocks (4 byte header, 32 tiles) followed by
    /// item blocks. Old tiles carry 32 bit flags (land 26 bytes, item 37), the High Seas layout 64 bit
    /// flags (land 30 bytes, item 41). The SDK picks the layout from the art index length.
    /// </summary>
    public static class TileDataFixture
    {
        public static LandSpec DefaultLand(int index, bool newFormat)
        {
            ulong flags = (ulong)(index % 5) * 0x40;
            if (newFormat && index % 3 == 0)
            {
                flags |= 1UL << 39;
            }

            return new LandSpec
            {
                Flags = flags,
                TextureId = (ushort)(index * 3),
                Name = index % 7 == 0 ? string.Empty : "land_" + index
            };
        }

        public static ItemSpec DefaultItem(int index, bool newFormat)
        {
            ulong flags = 0x200UL | ((ulong)(index % 4) << 6);
            if (newFormat && index % 3 == 0)
            {
                flags |= 1UL << 36;
            }

            return new ItemSpec
            {
                Flags = flags,
                Weight = (byte)(index % 200),
                Quality = (byte)(index % 17),
                MiscData = (short)(index * 5),
                Unk2 = (byte)(index % 3),
                Quantity = (byte)(index % 9),
                Animation = (short)(0x100 + index),
                Unk3 = (byte)(index % 4),
                Hue = (byte)(index % 6),
                StackingOffset = (byte)(index % 8),
                Value = (byte)(index % 50),
                Height = (byte)(index % 30),
                Name = "item_" + index
            };
        }

        public static byte[] Build(
            bool newFormat, int itemBlocks, Func<int, LandSpec> land = null, Func<int, ItemSpec> item = null)
        {
            land ??= i => DefaultLand(i, newFormat);
            item ??= i => DefaultItem(i, newFormat);

            MemoryStream ms = new MemoryStream();
            using (BinaryWriter w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
            {
                for (int i = 0; i < 0x4000; ++i)
                {
                    if ((i & 0x1F) == 0)
                    {
                        w.Write(0x10000 + (i / 32));
                    }

                    LandSpec spec = land(i);
                    WriteFlags(w, newFormat, spec.Flags);
                    w.Write(spec.TextureId);
                    w.Write(NameField(spec.Name));
                }

                for (int i = 0; i < itemBlocks * 32; ++i)
                {
                    if ((i & 0x1F) == 0)
                    {
                        w.Write(0x20000 + (i / 32));
                    }

                    ItemSpec spec = item(i);
                    WriteFlags(w, newFormat, spec.Flags);
                    w.Write(spec.Weight);
                    w.Write(spec.Quality);
                    w.Write(spec.MiscData);
                    w.Write(spec.Unk2);
                    w.Write(spec.Quantity);
                    w.Write(spec.Animation);
                    w.Write(spec.Unk3);
                    w.Write(spec.Hue);
                    w.Write(spec.StackingOffset);
                    w.Write(spec.Value);
                    w.Write(spec.Height);
                    w.Write(NameField(spec.Name));
                }
            }

            return ms.ToArray();
        }

        /// <summary>
        /// Offset in the file of the 20 byte name field of item <paramref name="item"/>.
        /// </summary>
        public static int ItemNameOffset(bool newFormat, int item)
        {
            int landSize = newFormat ? 30 : 26;
            int itemSize = newFormat ? 41 : 37;
            int itemsStart = (512 * 4) + (0x4000 * landSize);
            return itemsStart + (((item / 32) + 1) * 4) + (item * itemSize) + (itemSize - 20);
        }

        public static byte[] NameField(string name)
        {
            byte[] field = new byte[20];
            byte[] bytes = Encoding.UTF8.GetBytes(name);
            Array.Copy(bytes, field, Math.Min(bytes.Length, 20));
            return field;
        }

        private static void WriteFlags(BinaryWriter w, bool newFormat, ulong flags)
        {
            if (newFormat)
            {
                w.Write(flags);
            }
            else
            {
                w.Write((uint)flags);
            }
        }
    }

    /// <summary>
    /// Synthetic radarcol.mul: one ushort per tile, 0x4000 land colors then the item colors.
    /// </summary>
    public static class RadarColFixture
    {
        public static ushort Color(int index)
        {
            return (ushort)((index * 7) + 5);
        }

        public static byte[] Build(int count)
        {
            byte[] bytes = new byte[count * 2];
            for (int i = 0; i < count; ++i)
            {
                BitConverter.GetBytes(Color(i)).CopyTo(bytes, i * 2);
            }

            return bytes;
        }
    }
}
