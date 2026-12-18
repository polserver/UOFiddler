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
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Ultima.Fonts;
using Ultima.Maps;
using Ultima.Skills;
using Ultima.Tests.Fixtures;
using Ultima.Uop;

namespace Ultima.Tests.Synthetic
{
    /// <summary>
    /// The span parsers that replaced BinaryReader walks keep what the old walks did with whole and cut-short
    /// files. Where the old code is short, a copy of it serves as the oracle.
    /// </summary>
    public class SpanParserTruncationTests
    {
        private const uint _uopMagic = 0x50594D;

        private static byte[] UopFile(int count)
        {
            List<UopEntry> entries = new List<UopEntry>();
            for (int i = 0; i < count; ++i)
            {
                entries.Add(UopEntry.Stored("map0legacymul", ".dat", i, new byte[] { (byte)i, 1, 2, 3 }));
            }

            return UopFixture.Build(entries);
        }

        /// <summary>
        /// The BinaryReader table walk the SDK used before: entries in table order, then how it ended.
        /// </summary>
        private static (List<string> Entries, string End) OldTableWalk(byte[] file)
        {
            List<string> entries = new List<string>();
            try
            {
                using BinaryReader reader = new BinaryReader(new MemoryStream(file));
                if (reader.ReadUInt32() != _uopMagic)
                {
                    return (entries, "magic");
                }

                reader.ReadUInt32();
                reader.ReadUInt32();
                long nextBlock = reader.ReadInt64();
                reader.ReadUInt32();
                reader.ReadInt32();
                reader.BaseStream.Seek(nextBlock, SeekOrigin.Begin);

                do
                {
                    int filesCount = reader.ReadInt32();
                    nextBlock = reader.ReadInt64();
                    for (int i = 0; i < filesCount; i++)
                    {
                        long offset = reader.ReadInt64();
                        int headerLength = reader.ReadInt32();
                        int compressedLength = reader.ReadInt32();
                        int decompressedLength = reader.ReadInt32();
                        ulong hash = reader.ReadUInt64();
                        uint dataHash = reader.ReadUInt32();
                        short flag = reader.ReadInt16();
                        entries.Add($"{offset}:{headerLength}:{compressedLength}:{decompressedLength}:{hash:X}:{dataHash:X}:{flag}");
                    }

                    if (nextBlock == 0)
                    {
                        break;
                    }

                    reader.BaseStream.Seek(nextBlock, SeekOrigin.Begin);
                }
                while (true);
            }
            catch (Exception ex)
            {
                return (entries, ex.GetType().Name);
            }

            return (entries, null);
        }

        private static (List<string> Entries, string End) NewTableWalk(byte[] file, bool fromStream)
        {
            List<string> entries = new List<string>();
            MemoryStream stream = new MemoryStream(file);
            UopTableReader table = fromStream ? new UopTableReader(stream) : new UopTableReader(file);
            try
            {
                if (!table.ReadHeader())
                {
                    return (entries, "magic");
                }

                while (table.MoveNext(out UopTableEntry e))
                {
                    entries.Add($"{e.Offset}:{e.HeaderLength}:{e.CompressedLength}:{e.DecompressedLength}:{e.Hash:X}:{e.DataHash:X}:{e.Flag}");
                }
            }
            catch (Exception ex)
            {
                return (entries, ex.GetType().Name);
            }
            finally
            {
                table.Dispose();
            }

            return (entries, null);
        }

        [Test]
        public async Task The_uop_table_walk_matches_the_binary_reader_walk_at_every_cut()
        {
            byte[] file = UopFile(1500);
            List<string> mismatches = new List<string>();
            int cuts = 0;

            for (int length = 0; length <= file.Length; length += length < 64 ? 1 : 7)
            {
                byte[] cut = file.AsSpan(0, length).ToArray();
                (List<string> Entries, string End) expected = OldTableWalk(cut);
                foreach (bool fromStream in new[] { true, false })
                {
                    (List<string> Entries, string End) actual = NewTableWalk(cut, fromStream);
                    if (actual.End != expected.End || !actual.Entries.SequenceEqual(expected.Entries))
                    {
                        mismatches.Add($"{length}/{fromStream}: {actual.End} {actual.Entries.Count} vs {expected.End} {expected.Entries.Count}");
                    }
                }

                cuts++;
            }

            (List<string> Entries, string End) whole = NewTableWalk(file, true);
            await Assert.That(mismatches).IsEmpty();
            await Assert.That(cuts).IsGreaterThan(100);
            await Assert.That(whole.End).IsNull();
            await Assert.That(whole.Entries.Count).IsGreaterThanOrEqualTo(1500);
        }

        [Test]
        public async Task A_uop_table_walk_ends_with_the_stream_at_its_start_and_rejects_other_files()
        {
            byte[] file = UopFile(3);
            MemoryStream stream = new MemoryStream(file) { Position = 17 };
            MapUopEntry[] entries = MapUopReader.ReadEntryTable(stream, "map0legacymul");

            byte[] notUop = (byte[])file.Clone();
            notUop[0] ^= 0xFF;

            await Assert.That(entries.Length).IsEqualTo(3);
            await Assert.That(entries[2].Length).IsEqualTo(4);
            await Assert.That(stream.Position).IsEqualTo(0L);
            await Assert.That(() => MapUopReader.ReadEntryTable(new MemoryStream(notUop), "map0legacymul")).Throws<ArgumentException>();
            await Assert.That(() => MapUopReader.ReadEntryTable(new MemoryStream(file, 0, 20), "map0legacymul")).Throws<EndOfStreamException>();
        }

        /// <summary>
        /// MapStore.RewriteMap as it was, reading through a BinaryReader into a MemoryStream.
        /// </summary>
        private static byte[] OldRewriteMap(byte[] map, int width, int height)
        {
            using BinaryReader mapReader = new BinaryReader(new MemoryStream(map));
            int blockX = width >> 3;
            int blockY = height >> 3;
            MemoryStream memoryStream = new MemoryStream();
            using (BinaryWriter binaryWriter = new BinaryWriter(memoryStream))
            {
                for (int x = 0; x < blockX; ++x)
                {
                    for (int y = 0; y < blockY; ++y)
                    {
                        try
                        {
                            mapReader.BaseStream.Seek(((x * blockY) + y) * 196, SeekOrigin.Begin);
                            int header = mapReader.ReadInt32();
                            binaryWriter.Write(header);
                            for (int i = 0; i < 64; ++i)
                            {
                                short tileId = mapReader.ReadInt16();
                                sbyte z = mapReader.ReadSByte();
                                if (tileId is < 0 or >= 0x4000)
                                {
                                    tileId = 0;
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
                        }
                    }
                }

                return memoryStream.ToArray();
            }
        }

        [Test]
        [Arguments(16, 16, 16 * 16 * 196)]
        [Arguments(16, 16, (37 * 196) + 100)]
        [Arguments(16, 16, 0)]
        [Arguments(24, 16, 16 * 16 * 196)]
        [Arguments(8, 0, 16 * 196)]
        public async Task A_rewritten_map_matches_the_binary_reader_rewrite(int width, int height, int fileLength)
        {
            // Random bytes: headers, z and every kind of land id, legal or not.
            byte[] map = new byte[fileLength];
            new Random(fileLength + width).NextBytes(map);

            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("map0.mul", map);
            using UltimaClient client = dir.OpenClient();
            client.Maps.RewriteMap(dir.Output, 0, width, height);

            await Assert.That(dir.ReadOutput("map0.mul")).IsEquivalentTo(OldRewriteMap(map, width, height));
        }

        [Test]
        public async Task Diff_files_cut_short_throw_end_of_stream_and_short_static_records_read_nothing()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            MapStoreTests.Write(dir, 3);
            using UltimaClient client = MapStoreTests.Open(dir);
            TileMatrix matrix = client.Maps.Felucca.Tiles;

            // Land diff cut inside its second block.
            using SyntheticDirectory land = new SyntheticDirectory();
            (byte[] mapDiff, byte[] mapDiffIndex) = MapFixture.BuildMapDiff(8, MapStoreTests.DiffLand, (1, 2), (6, 6));
            land.Write("mapdif0.mul", mapDiff.AsSpan(0, 196 + 100).ToArray());
            land.Write("mapdifl0.mul", mapDiffIndex);

            // Static diff: block (0, 1) holds 3 bytes (no whole tile) at an offset past the end, block (2, 2)
            // two tiles of which the file holds one and a half.
            using SyntheticDirectory statics = new SyntheticDirectory();
            statics.Write("stadif0.mul", new byte[10]);
            statics.Write("stadifl0.mul", Ints(1, 18));
            statics.Write("stadifi0.mul", Ints(500, 3, 0));
            TileMatrixPatch shortRecord = new TileMatrixPatch(matrix, 0, statics.Path);

            statics.Write("stadifl0.mul", Ints(1, 18));
            statics.Write("stadifi0.mul", Ints(500, 3, 0, 0, 14, 0));

            await Assert.That(() => new TileMatrixPatch(matrix, 0, land.Path)).Throws<EndOfStreamException>();
            await Assert.That(shortRecord.StaticBlocksCount).IsEqualTo(1);
            await Assert.That(shortRecord.IsStaticBlockPatched(0, 1)).IsTrue();
            await Assert.That(shortRecord.GetStaticTiles(0, 8).Length).IsEqualTo(0);
            await Assert.That(() => new TileMatrixPatch(matrix, 0, statics.Path)).Throws<EndOfStreamException>();
        }

        private static byte[] Ints(params int[] values)
        {
            byte[] bytes = new byte[values.Length * 4];
            for (int i = 0; i < values.Length; ++i)
            {
                BitConverter.GetBytes(values[i]).CopyTo(bytes, i * 4);
            }

            return bytes;
        }

        [Test]
        public async Task A_skill_the_file_cuts_short_keeps_the_name_bytes_there_are()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            byte[] data = Encoding.Latin1.GetBytes("\u0001Alchémy\0\u0000Arch");
            dir.Write("skills.mul", data);
            dir.Write("skills.idx", Ints(0, 10, 7, 9, 20, 0, data.Length, 4, 0));
            using UltimaClient client = dir.OpenClient();

            SkillInfo whole = client.Skills.GetSkill(0);
            SkillInfo cut = client.Skills.GetSkill(1);

            await Assert.That(whole.Name).IsEqualTo("Alchémy");
            await Assert.That(whole.IsAction).IsTrue();
            await Assert.That(whole.Extra).IsEqualTo(7);
            await Assert.That(cut.Name).IsEqualTo("Arch");
            await Assert.That(cut.IsAction).IsFalse();
            await Assert.That(() => client.Skills.GetSkill(2)).Throws<EndOfStreamException>();
        }

        [Test]
        public async Task Sixteen_bit_group_names_keep_every_code_unit()
        {
            // "A", a lone high surrogate and "B" in the first slot, a name filling its whole slot in the second.
            MemoryStream ms = new MemoryStream();
            using (BinaryWriter w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
            {
                w.Write(-1);
                w.Write(3);
                ushort[] first = new ushort[17];
                first[0] = 'A';
                first[1] = 0xD800;
                first[2] = 'B';
                foreach (ushort c in first)
                {
                    w.Write(c);
                }

                for (int i = 0; i < 17; ++i)
                {
                    w.Write((ushort)('a' + i));
                }

                w.Write(1);
                w.Write((byte)2);
            }

            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("skillgrp.mul", ms.ToArray());
            SkillGroupStore store = new SkillGroupStore(ClientFiles.FromDirectory(dir.Path));

            await Assert.That(store.Unicode).IsTrue();
            await Assert.That(store.List.Select(g => g.Name).ToArray())
                .IsEquivalentTo(new[] { "Misc", "A\uD800B", "abcdefghijklmnopq" });
            await Assert.That(store.SkillList.ToArray()).IsEquivalentTo(new[] { 1 });
        }

        [Test]
        public async Task A_glyph_the_font_cuts_short_keeps_its_bytes_and_a_cut_table_throws()
        {
            const int table = 0x10000 * 4;
            byte[] font = new byte[table + 4 + 4];
            BitConverter.GetBytes(table).CopyTo(font, 0x41 * 4);
            font[table] = 1;
            font[table + 1] = 0xFE;
            font[table + 2] = 9; // width: two bytes a row
            font[table + 3] = 3; // height: six bytes, four of them in the file
            new byte[] { 0x11, 0x22, 0x33, 0x44 }.CopyTo(font, table + 4);

            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("unifont.mul", font);
            UnicodeFontStore store = new UnicodeFontStore(ClientFiles.FromDirectory(dir.Path));
            UnicodeChar glyph = store.Fonts[0].Chars[0x41];

            using SyntheticDirectory cut = new SyntheticDirectory();
            cut.Write("unifont.mul", font.AsSpan(0, 1000).ToArray());

            await Assert.That(glyph.XOffset).IsEqualTo((sbyte)1);
            await Assert.That(glyph.YOffset).IsEqualTo((sbyte)-2);
            await Assert.That(glyph.Bytes).IsEquivalentTo(new byte[] { 0x11, 0x22, 0x33, 0x44 });
            await Assert.That(store.Fonts[0].Chars[0x42].Bytes).IsNull();
            await Assert.That(() => new UnicodeFontStore(ClientFiles.FromDirectory(cut.Path))).Throws<EndOfStreamException>();
        }

        [Test]
        public async Task Image_files_cut_short_throw_end_of_stream()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("Multimap.rle", new byte[6]);

            // A 4 x 2 facet image whose second row is missing.
            dir.Write("facet00.mul", new byte[] { 4, 0, 2, 0, 3, 0, 0, 0, 4, 0x1F, 0x00 });
            using UltimaClient client = dir.OpenClient();

            await Assert.That(() => client.MultiMaps.GetMultiMap()).Throws<EndOfStreamException>();
            await Assert.That(() => client.MultiMaps.GetFacetImage(0)).Throws<EndOfStreamException>();
        }
    }
}
