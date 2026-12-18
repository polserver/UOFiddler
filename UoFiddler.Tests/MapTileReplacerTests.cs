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
using System.Threading.Tasks;
using Ultima;
using Ultima.Maps;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Forms;

namespace UoFiddler.Tests
{
    /// <summary>
    /// <see cref="MapTileReplacer"/> writes the files the map replace form wrote when it read its sources
    /// through BinaryReaders, whole or cut short. The old form code is the oracle.
    /// </summary>
    public class MapTileReplacerTests
    {
        private const int _size = 64;
        private const int _blocks = _size >> 3;
        private const int _maxItemId = 0x3FFF;

        private static List<ModArea> Areas(Map map)
        {
            return new List<ModArea>
            {
                new ModArea(map, 0, 0, 30, 40,
                    new Dictionary<ushort, ushort> { { 3, 4 }, { 7, 0x200 } },
                    new Dictionary<ushort, ushort> { { 5, 6 }, { 9, 0x3000 } }),
                new ModArea(map, 20, 20, 63, 63,
                    new Dictionary<ushort, ushort> { { 8, 9 } },
                    new Dictionary<ushort, ushort> { { 2, 1 } })
            };
        }

        /// <summary>
        /// A map whose land ids are small (so replacements hit) or 0x4000 and up, and statics with small ids,
        /// ids above the item limit and negative hues; some blocks empty or too short for one static.
        /// </summary>
        private static (byte[] Map, byte[] Index, byte[] Statics) Sources(int seed)
        {
            Random random = new Random(seed);
            byte[] map = new byte[_blocks * _blocks * 196];
            random.NextBytes(map);
            for (int block = 0; block < _blocks * _blocks; ++block)
            {
                for (int i = 0; i < 64; ++i)
                {
                    int at = (block * 196) + 4 + (i * 3);
                    ushort id = (ushort)(random.Next(4) == 0 ? 0x4000 + random.Next(0xC000) : random.Next(12));
                    BitConverter.GetBytes(id).CopyTo(map, at);
                }
            }

            MemoryStream index = new MemoryStream();
            MemoryStream statics = new MemoryStream();
            using (BinaryWriter wi = new BinaryWriter(index))
            using (BinaryWriter ws = new BinaryWriter(statics))
            {
                for (int block = 0; block < _blocks * _blocks; ++block)
                {
                    int kind = random.Next(6);
                    if (kind == 0)
                    {
                        wi.Write(-1);
                        wi.Write(-1);
                        wi.Write(random.Next(2) - 1);
                        continue;
                    }

                    int count = kind == 1 ? 0 : random.Next(1, 9);
                    wi.Write((int)ws.BaseStream.Position);
                    wi.Write(kind == 1 ? 5 : count * 7);
                    wi.Write(random.Next(3) - 1);
                    for (int i = 0; i < count; ++i)
                    {
                        ws.Write((ushort)(random.Next(5) == 0 ? 0x4000 + random.Next(100) : random.Next(12)));
                        ws.Write((byte)random.Next(8));
                        ws.Write((byte)random.Next(8));
                        ws.Write((sbyte)random.Next(-128, 128));
                        ws.Write((short)random.Next(-3, 3));
                    }
                }

                wi.Flush();
                ws.Flush();
                return (map, index.ToArray(), statics.ToArray());
            }
        }

        [Test]
        [Arguments(_size, _size, -1, -1, -1)]
        [Arguments(_size + 16, _size, -1, -1, -1)]
        [Arguments(_size, _size, 9 * 196 + 50, 30 * 12 + 7, -1)]
        [Arguments(_size, _size, -1, -1, 0)]
        [Arguments(_size, _size, -1, -1, 2)]
        [Arguments(_size, _size, 0, 0, -1)]
        public async Task The_output_matches_the_binary_reader_form(int width, int height, int mapLength, int indexLength, int staticsCut)
        {
            (byte[] map, byte[] index, byte[] statics) = Sources(width + mapLength + staticsCut);
            map = Cut(map, mapLength);
            index = Cut(index, indexLength);

            // Cut the statics inside a block that holds some, staticsCut bytes past the start of the 20th one.
            if (staticsCut >= 0)
            {
                int lookup = 0;
                int seen = 0;
                for (int record = 0; record * 12 < index.Length; ++record)
                {
                    int l = BitConverter.ToInt32(index, record * 12);
                    int length = BitConverter.ToInt32(index, (record * 12) + 4);
                    if (l >= 0 && length >= 14 && ++seen == 20)
                    {
                        lookup = l;
                        break;
                    }
                }

                statics = Cut(statics, lookup + 7 + staticsCut);
            }

            string dir = Path.Combine(Path.GetTempPath(), "uofiddler-replace-" + Guid.NewGuid().ToString("N"));
            string expected = Path.Combine(dir, "expected");
            string actual = Path.Combine(dir, "actual");
            Directory.CreateDirectory(expected);
            Directory.CreateDirectory(actual);
            try
            {
                File.WriteAllBytes(Path.Combine(dir, "map0.mul"), map);
                File.WriteAllBytes(Path.Combine(dir, "staidx0.mul"), index);
                File.WriteAllBytes(Path.Combine(dir, "statics0.mul"), statics);

                using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir));
                List<ModArea> areas = Areas(client.Maps.CreateMap(0, 0, width, height));

                OldReplaceMap(Path.Combine(dir, "map0.mul"), expected, 0, width, height, areas);
                OldReplaceStatic(Path.Combine(dir, "staidx0.mul"), Path.Combine(dir, "statics0.mul"), expected, 0, width, height, areas);
                MapTileReplacer.ReplaceMap(Path.Combine(dir, "map0.mul"), actual, 0, width, height, areas);
                MapTileReplacer.ReplaceStatic(Path.Combine(dir, "staidx0.mul"), Path.Combine(dir, "statics0.mul"), actual, 0, width, height, areas, _maxItemId);

                foreach (string name in new[] { "map0.mul", "staidx0.mul", "statics0.mul" })
                {
                    await Assert.That(File.ReadAllBytes(Path.Combine(actual, name)))
                        .IsEquivalentTo(File.ReadAllBytes(Path.Combine(expected, name)));
                }

                await Assert.That(new FileInfo(Path.Combine(actual, "staidx0.mul")).Length).IsEqualTo((long)(width >> 3) * (height >> 3) * 12);
            }
            finally
            {
                try
                {
                    Directory.Delete(dir, true);
                }
                catch (IOException)
                {
                }
            }
        }

        private static byte[] Cut(byte[] data, int length)
        {
            return length < 0 ? data : data.AsSpan(0, Math.Min(length, data.Length)).ToArray();
        }

        // The form's ReplaceMap before it moved to MapTileReplacer, with its reader disposed.
        private static void OldReplaceMap(string mapPath, string path, int map, int width, int height, List<ModArea> toReplace)
        {
            using BinaryReader mMapReader = new BinaryReader(new FileStream(mapPath, FileMode.Open, FileAccess.Read, FileShare.Read));

            int blockX = width >> 3;
            int blockY = height >> 3;

            string mul = Path.Combine(path, $"map{map}.mul");
            using FileStream mulStream = new FileStream(mul, FileMode.Create, FileAccess.Write, FileShare.Write);
            using BinaryWriter binaryWriter = new BinaryWriter(mulStream);
            for (int x = 0; x < blockX; ++x)
            {
                for (int y = 0; y < blockY; ++y)
                {
                    try
                    {
                        mMapReader.BaseStream.Seek(((x * blockY) + y) * 196, SeekOrigin.Begin);
                        int header = mMapReader.ReadInt32();
                        binaryWriter.Write(header);
                        for (int i = 0; i < 64; ++i)
                        {
                            ushort tileId = mMapReader.ReadUInt16();
                            int temp = ModArea.IsLandReplace(toReplace, tileId, x, y, i);
                            sbyte z = mMapReader.ReadSByte();

                            if (tileId >= 0x4000)
                            {
                                tileId = 0;
                            }
                            else if (temp != -1)
                            {
                                tileId = (ushort)temp;
                            }

                            binaryWriter.Write(tileId);
                            binaryWriter.Write(z);
                        }
                    }
                    catch
                    {
                        binaryWriter.BaseStream.Seek(((x * blockY) + y) * 196, SeekOrigin.Begin);
                        for (; x < blockX; ++x)
                        {
                            for (; y < blockY; ++y)
                            {
                                binaryWriter.Write(0);
                                for (int i = 0; i < 64; ++i)
                                {
                                    binaryWriter.Write((short)0);
                                    binaryWriter.Write((sbyte)0);
                                }
                            }

                            y = 0;
                        }

                        return;
                    }
                }
            }
        }

        // The form's ReplaceStatic before it moved to MapTileReplacer, with its readers disposed.
        private static void OldReplaceStatic(string indexPath, string staticsPath, string path, int map, int width, int height,
            List<ModArea> toReplace)
        {
            using BinaryReader mIndexReader = new BinaryReader(new FileStream(indexPath, FileMode.Open, FileAccess.Read, FileShare.Read));
            using FileStream mStatics = new FileStream(staticsPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            using BinaryReader staticsReader = new BinaryReader(mStatics);

            int blockX = width >> 3;
            int blockY = height >> 3;

            string idx = Path.Combine(path, $"staidx{map}.mul");
            string mul = Path.Combine(path, $"statics{map}.mul");
            using FileStream indexFileStream = new FileStream(idx, FileMode.Create, FileAccess.Write, FileShare.Write);
            using FileStream mulFileStream = new FileStream(mul, FileMode.Create, FileAccess.Write, FileShare.Write);
            using BinaryWriter indexBinaryWriter = new BinaryWriter(indexFileStream);
            using BinaryWriter mulBinaryWriter = new BinaryWriter(mulFileStream);
            for (int x = 0; x < blockX; ++x)
            {
                for (int y = 0; y < blockY; ++y)
                {
                    try
                    {
                        mIndexReader.BaseStream.Seek(((x * blockY) + y) * 12, SeekOrigin.Begin);
                        int lookup = mIndexReader.ReadInt32();
                        int length = mIndexReader.ReadInt32();
                        int extra = mIndexReader.ReadInt32();

                        if (lookup < 0 || length <= 0)
                        {
                            indexBinaryWriter.Write(-1);
                            indexBinaryWriter.Write(-1);
                            indexBinaryWriter.Write(-1);
                        }
                        else
                        {
                            mStatics.Seek(lookup, SeekOrigin.Begin);

                            int fsMulLength = (int)mulFileStream.Position;
                            int count = length / 7;

                            bool firstItem = true;
                            for (int i = 0; i < count; ++i)
                            {
                                ushort graphic = staticsReader.ReadUInt16();
                                byte sx = staticsReader.ReadByte();
                                byte sy = staticsReader.ReadByte();
                                sbyte sz = staticsReader.ReadSByte();
                                short sHue = staticsReader.ReadInt16();
                                int temp = ModArea.IsStaticReplace(toReplace, graphic, x, y, i);

                                if (graphic > _maxItemId)
                                {
                                    continue;
                                }

                                if (sHue < 0)
                                {
                                    sHue = 0;
                                }

                                if (firstItem)
                                {
                                    indexBinaryWriter.Write((int)mulFileStream.Position);
                                    firstItem = false;
                                }

                                if (temp != -1)
                                {
                                    graphic = (ushort)temp;
                                }

                                mulBinaryWriter.Write(graphic);
                                mulBinaryWriter.Write(sx);
                                mulBinaryWriter.Write(sy);
                                mulBinaryWriter.Write(sz);
                                mulBinaryWriter.Write(sHue);
                            }

                            fsMulLength = (int)mulFileStream.Position - fsMulLength;

                            if (fsMulLength > 0)
                            {
                                indexBinaryWriter.Write(fsMulLength);

                                if (extra == -1)
                                {
                                    extra = 0;
                                }

                                indexBinaryWriter.Write(extra);
                            }
                            else
                            {
                                indexBinaryWriter.Write(-1);
                                indexBinaryWriter.Write(-1);
                                indexBinaryWriter.Write(-1);
                            }
                        }
                    }
                    catch
                    {
                        indexBinaryWriter.BaseStream.Seek(((x * blockY) + y) * 12, SeekOrigin.Begin);

                        for (; x < blockX; ++x)
                        {
                            for (; y < blockY; ++y)
                            {
                                indexBinaryWriter.Write(-1);
                                indexBinaryWriter.Write(-1);
                                indexBinaryWriter.Write(-1);
                            }

                            y = 0;
                        }

                        return;
                    }
                }
            }
        }
    }
}
