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
using Ultima.IO;
using Ultima.Tests.Fixtures;
using Ultima.Uop;

namespace Ultima.Tests.Synthetic
{
    /// <summary>
    /// The UOP index build against a copy of the entry-by-entry reader it replaced, over hand-built
    /// containers: chained table blocks, stored and compressed entries, extras on and off, unknown hashes,
    /// empty slots, the 7 digit legacy gump name and broken files.
    /// </summary>
    public class UopFileAccessorTests
    {
        private const string GumpFile = "gumpartLegacyMUL.uop";
        private const string ArtFile = "artLegacyMUL.uop";
        private const int GumpLength = 0x3000;
        private const int ArtLength = 0x400;
        private const int HeaderLength = 12;

        // ---------------------------------------------------------------- container builder

        private sealed class Row
        {
            public long Offset;
            public int HeaderLength;
            public int CompressedLength;
            public int DecompressedLength;
            public ulong Hash;
            public uint DataHash;
            public short Flag;
        }

        /// <summary>
        /// Builds a UOP container by hand: header, payloads, then the table blocks in the given file order,
        /// chained in <paramref name="chainOrder"/> (indexes into <paramref name="blocks"/>).
        /// </summary>
        private sealed class Builder
        {
            private readonly MemoryStream _data = new MemoryStream();

            public Builder()
            {
                _data.Write(new byte[28]);
            }

            public long Position => _data.Position;

            /// <summary>Appends a payload (with its entry header) and returns its row.</summary>
            public Row Add(ulong hash, byte[] payload, short flag, int decompressedLength = -1)
            {
                long offset = _data.Position;
                _data.Write(new byte[HeaderLength]);
                _data.Write(payload);
                return new Row
                {
                    Offset = offset,
                    HeaderLength = HeaderLength,
                    CompressedLength = payload.Length,
                    DecompressedLength = decompressedLength < 0 ? payload.Length : decompressedLength,
                    Hash = hash,
                    DataHash = 0xA5A5A5A5,
                    Flag = flag
                };
            }

            public byte[] Build(IReadOnlyList<IReadOnlyList<Row>> blocks, int[] fileOrder, int fileCountField = 0)
            {
                // Lay the blocks out in fileOrder, chaining them in list order.
                long[] blockOffsets = new long[blocks.Count];
                long position = _data.Length;
                foreach (int b in fileOrder)
                {
                    blockOffsets[b] = position;
                    position += 12 + blocks[b].Count * 34;
                }

                BinaryWriter w = new BinaryWriter(_data);
                _data.Position = 0;
                w.Write(0x50594D);
                w.Write(5); // version
                w.Write(0xFD23EC43u); // signature
                w.Write(blockOffsets.Length > 0 ? blockOffsets[0] : 0L);
                w.Write(100); // block capacity
                w.Write(fileCountField);

                _data.Position = _data.Length;
                foreach (int b in fileOrder)
                {
                    w.Write(blocks[b].Count);
                    w.Write(b + 1 < blocks.Count ? blockOffsets[b + 1] : 0L);
                    foreach (Row row in blocks[b])
                    {
                        w.Write(row.Offset);
                        w.Write(row.HeaderLength);
                        w.Write(row.CompressedLength);
                        w.Write(row.DecompressedLength);
                        w.Write(row.Hash);
                        w.Write(row.DataHash);
                        w.Write(row.Flag);
                    }
                }

                w.Flush();
                return _data.ToArray();
            }
        }

        private static ulong Name(string pattern, int id, string format = "D8")
        {
            return UopUtils.HashFileName($"build/{pattern}/{id.ToString(format)}.tga");
        }

        private static byte[] Bytes(int count, byte seed)
        {
            byte[] b = new byte[count];
            for (int i = 0; i < b.Length; i++)
            {
                b[i] = (byte)(seed + i * 7);
            }

            return b;
        }

        /// <summary>
        /// A gump container: three blocks stored out of order, stored entries with extras, zlib and Mythic
        /// entries, an empty slot, unknown names and gump 9834 under its 7 digit name.
        /// </summary>
        private static byte[] GumpContainer()
        {
            const string p = "gumpartlegacymul";
            Builder b = new Builder();

            List<Row> block0 = new List<Row>
            {
                b.Add(Name(p, 0), UopFixture.WithExtra(44, 33, Bytes(20, 1)), 0),
                b.Add(Name(p, 1), Bytes(40, 2), 1, 300),
                b.Add(Name(p, 2), Bytes(30, 3), 3, 500),
                b.Add(UopUtils.HashFileName("build/gumpartlegacymul/unknown.tga"), Bytes(10, 4), 0),
            };

            Row empty = b.Add(Name(p, 3), UopFixture.WithExtra(1, 1, Bytes(4, 5)), 0);
            empty.Offset = 0;

            List<Row> block1 = new List<Row>
            {
                empty,
                b.Add(Name(p, 9834, "D7"), UopFixture.WithExtra(640, 480, Bytes(16, 6)), 0),
                b.Add(Name(p, GumpLength + 5), UopFixture.WithExtra(2, 2, Bytes(8, 7)), 0), // past the index
                b.Add(Name(p, GumpLength - 1), UopFixture.WithExtra(-3, 70000, Bytes(12, 8)), 0),
            };

            List<Row> block2 = new List<Row>
            {
                b.Add(Name(p, 4), UopFixture.WithExtra(9, 10, Bytes(4, 9)), 0),
                b.Add(Name(p, 4), UopFixture.WithExtra(11, 12, Bytes(4, 10)), 0), // a later row wins
                b.Add(Name(p, 100), Bytes(4, 11), 2, 8),
            };

            return b.Build(new List<IReadOnlyList<Row>> { block0, block1, block2 }, new[] { 2, 0, 1 }, 10);
        }

        private static byte[] ArtContainer()
        {
            const string p = "artlegacymul";
            Builder b = new Builder();

            List<IReadOnlyList<Row>> blocks = new List<IReadOnlyList<Row>>();
            for (int block = 0; block < 4; block++)
            {
                List<Row> rows = new List<Row>();
                for (int i = 0; i < 100; i++)
                {
                    int id = block * 150 + i;
                    if (i % 13 == 5)
                    {
                        rows.Add(b.Add(Name(p, id + 7000), Bytes(5, (byte)i), 0)); // unknown
                    }
                    else
                    {
                        rows.Add(b.Add(Name(p, id), Bytes(8 + i, (byte)i), (short)(i % 2)));
                    }
                }

                blocks.Add(rows);
            }

            // An empty block in the chain.
            blocks.Add(new List<Row>());

            return b.Build(blocks, new[] { 0, 1, 2, 3, 4 });
        }

        // ---------------------------------------------------------------- the reader it replaced

        /// <summary>
        /// The entry-by-entry index build as it was before table blocks were read in one go: the oracle.
        /// </summary>
        private static Entry6D[] OldReadIndex(string path, string uopEntryExtension, int length, bool hasextra)
        {
            Entry6D[] index = new Entry6D[length];
            using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

            FileInfo fileInfo = new FileInfo(path);
            string uopPattern = fileInfo.Name.Replace(fileInfo.Extension, "").ToLowerInvariant();

            using BinaryReader br = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
            br.BaseStream.Seek(0, SeekOrigin.Begin);

            if (br.ReadInt32() != 0x50594D)
            {
                throw new ArgumentException("Bad UOP file.");
            }

            _ = br.ReadUInt32();
            _ = br.ReadUInt32();
            long nextBlock = br.ReadInt64();
            _ = br.ReadUInt32();
            _ = br.ReadInt32();

            Dictionary<ulong, int> hashes = new Dictionary<ulong, int>();
            for (int i = 0; i < length; i++)
            {
                hashes.TryAdd(UopUtils.HashFileName($"build/{uopPattern}/{i:D8}{uopEntryExtension}"), i);
            }

            if (uopPattern == "gumpartlegacymul" && length > 9834)
            {
                hashes.TryAdd(UopUtils.HashFileName($"build/{uopPattern}/{9834:D7}{uopEntryExtension}"), 9834);
            }

            br.BaseStream.Seek(nextBlock, SeekOrigin.Begin);

            for (int i = 0; i < index.Length; i++)
            {
                index[i].Lookup = -1;
                index[i].Length = -1;
                index[i].Extra1 = -1;
                index[i].Extra2 = -1;
            }

            do
            {
                int filesCount = br.ReadInt32();
                nextBlock = br.ReadInt64();

                for (int i = 0; i < filesCount; i++)
                {
                    long offset = br.ReadInt64();
                    int headerLength = br.ReadInt32();
                    int compressedLength = br.ReadInt32();
                    int decompressedLength = br.ReadInt32();
                    ulong hash = br.ReadUInt64();
                    _ = br.ReadUInt32();
                    short flag = br.ReadInt16();

                    if (offset == 0 || !hashes.TryGetValue(hash, out int idx))
                    {
                        continue;
                    }

                    if (idx < 0 || idx >= index.Length)
                    {
                        throw new IndexOutOfRangeException();
                    }

                    offset += headerLength;

                    if (hasextra && (CompressionFlag)flag == CompressionFlag.None)
                    {
                        long curPos = br.BaseStream.Position;
                        br.BaseStream.Seek(offset, SeekOrigin.Begin);
                        int extra1 = br.ReadInt32();
                        int extra2 = br.ReadInt32();
                        index[idx].Lookup = (int)(offset + 8);
                        index[idx].Length = compressedLength - 8;
                        index[idx].DecompressedLength = decompressedLength;
                        index[idx].Flag = (CompressionFlag)flag;
                        index[idx].Extra = extra1 << 16 | extra2;
                        index[idx].Extra1 = extra1;
                        index[idx].Extra2 = extra2;
                        br.BaseStream.Seek(curPos, SeekOrigin.Begin);
                    }
                    else
                    {
                        index[idx].Lookup = (int)offset;
                        index[idx].Length = compressedLength;
                        index[idx].DecompressedLength = decompressedLength;
                        index[idx].Flag = (CompressionFlag)flag;
                        index[idx].Extra = 0x0FFFFFFF;
                    }
                }
            }
            while (br.BaseStream.Seek(nextBlock, SeekOrigin.Begin) != 0);

            return index;
        }

        // ---------------------------------------------------------------- helpers

        private static Entry6D[] NewReadIndex(string path, int length, bool hasextra)
        {
            UopFileAccessor accessor = new UopFileAccessor(path, ".tga", length, 0, hasextra);
            accessor.Stream.Dispose();
            return accessor.Index;
        }

        private static int CountMismatches(Entry6D[] expected, Entry6D[] actual)
        {
            if (expected.Length != actual.Length)
            {
                return int.MaxValue;
            }

            int mismatches = 0;
            for (int i = 0; i < expected.Length; i++)
            {
                Entry6D e = expected[i];
                Entry6D a = actual[i];
                if (e.Lookup != a.Lookup || e.Length != a.Length || e.DecompressedLength != a.DecompressedLength ||
                    e.Flag != a.Flag || e.Extra != a.Extra || e.Extra1 != a.Extra1 || e.Extra2 != a.Extra2)
                {
                    mismatches++;
                }
            }

            return mismatches;
        }

        private static Type Failure(Action action)
        {
            try
            {
                action();
                return null;
            }
            catch (Exception ex)
            {
                return ex.GetType();
            }
        }

        // ---------------------------------------------------------------- tests

        [Test]
        [Arguments(true)]
        [Arguments(false)]
        public async Task Gump_index_matches_the_old_reader(bool hasextra)
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write(GumpFile, GumpContainer());
            string path = dir.FilePath(GumpFile);

            Entry6D[] expected = OldReadIndex(path, ".tga", GumpLength, hasextra);
            Entry6D[] actual = NewReadIndex(path, GumpLength, hasextra);

            await Assert.That(CountMismatches(expected, actual)).IsEqualTo(0);

            // Sanity checks on the oracle's own answer.
            if (hasextra)
            {
                await Assert.That(actual[0].Extra1).IsEqualTo(44);
                await Assert.That(actual[0].Extra2).IsEqualTo(33);
                await Assert.That(actual[9834].Extra1).IsEqualTo(640);
                await Assert.That(actual[4].Extra1).IsEqualTo(11);
            }

            await Assert.That(actual[1].Flag).IsEqualTo(CompressionFlag.Zlib);
            await Assert.That(actual[1].Extra).IsEqualTo(0x0FFFFFFF);
            await Assert.That(actual[3].Lookup).IsEqualTo(-1);
            await Assert.That(actual[GumpLength - 1].Lookup).IsGreaterThan(0);
            await Assert.That(actual[100].DecompressedLength).IsEqualTo(8);
        }

        [Test]
        [Arguments(true)]
        [Arguments(false)]
        public async Task Art_index_over_many_blocks_matches_the_old_reader(bool hasextra)
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write(ArtFile, ArtContainer());
            string path = dir.FilePath(ArtFile);

            Entry6D[] expected = OldReadIndex(path, ".tga", ArtLength, hasextra);
            Entry6D[] actual = NewReadIndex(path, ArtLength, hasextra);

            await Assert.That(CountMismatches(expected, actual)).IsEqualTo(0);
            await Assert.That(actual[0].Lookup).IsGreaterThan(0);
            await Assert.That(actual[5].Lookup).IsEqualTo(-1);
        }

        [Test]
        public async Task A_gump_index_too_short_for_9834_ignores_the_7_digit_name()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write(GumpFile, GumpContainer());
            string path = dir.FilePath(GumpFile);

            Entry6D[] expected = OldReadIndex(path, ".tga", 9834, true);
            Entry6D[] actual = NewReadIndex(path, 9834, true);

            await Assert.That(CountMismatches(expected, actual)).IsEqualTo(0);
        }

        [Test]
        public async Task A_bad_magic_throws_like_the_old_reader()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            byte[] data = GumpContainer();
            data[0] ^= 0xFF;
            dir.Write(GumpFile, data);
            string path = dir.FilePath(GumpFile);

            await Assert.That(Failure(() => NewReadIndex(path, GumpLength, true))).IsEqualTo(typeof(ArgumentException));
            await Assert.That(Failure(() => OldReadIndex(path, ".tga", GumpLength, true))).IsEqualTo(typeof(ArgumentException));
        }

        [Test]
        [Arguments(2)]
        [Arguments(20)]
        public async Task A_file_cut_inside_the_header_throws_like_the_old_reader(int size)
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write(GumpFile, GumpContainer()[..size]);
            string path = dir.FilePath(GumpFile);

            Type expected = Failure(() => OldReadIndex(path, ".tga", GumpLength, true));
            await Assert.That(expected).IsEqualTo(typeof(EndOfStreamException));
            await Assert.That(Failure(() => NewReadIndex(path, GumpLength, true))).IsEqualTo(expected);
        }

        [Test]
        [Arguments(1)]
        [Arguments(5)]
        [Arguments(12)]
        [Arguments(30)]
        [Arguments(34)]
        public async Task A_table_cut_short_throws_like_the_old_reader(int cut)
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            byte[] data = ArtContainer();

            // The last block in the file is the empty one (12 bytes); cut into the block before it.
            dir.Write(ArtFile, data[..(data.Length - 12 - cut)]);
            string path = dir.FilePath(ArtFile);

            Type expected = Failure(() => OldReadIndex(path, ".tga", ArtLength, false));
            await Assert.That(expected).IsEqualTo(typeof(EndOfStreamException));
            await Assert.That(Failure(() => NewReadIndex(path, ArtLength, false))).IsEqualTo(expected);
        }

        [Test]
        public async Task A_corrupt_files_count_throws_like_the_old_reader()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            byte[] data = ArtContainer();
            long firstBlock = BitConverter.ToInt64(data, 12);
            BitConverter.GetBytes(int.MaxValue).CopyTo(data, (int)firstBlock);
            dir.Write(ArtFile, data);
            string path = dir.FilePath(ArtFile);

            Type expected = Failure(() => OldReadIndex(path, ".tga", ArtLength, false));
            await Assert.That(expected).IsEqualTo(typeof(EndOfStreamException));
            await Assert.That(Failure(() => NewReadIndex(path, ArtLength, false))).IsEqualTo(expected);
        }

        [Test]
        public async Task A_negative_files_count_reads_no_entries_like_the_old_reader()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            byte[] data = ArtContainer();
            long firstBlock = BitConverter.ToInt64(data, 12);
            BitConverter.GetBytes(-1).CopyTo(data, (int)firstBlock);
            dir.Write(ArtFile, data);
            string path = dir.FilePath(ArtFile);

            Type expected = Failure(() => OldReadIndex(path, ".tga", ArtLength, false));
            await Assert.That(Failure(() => NewReadIndex(path, ArtLength, false))).IsEqualTo(expected);
            if (expected == null)
            {
                await Assert.That(CountMismatches(OldReadIndex(path, ".tga", ArtLength, false), NewReadIndex(path, ArtLength, false))).IsEqualTo(0);
            }
        }

        [Test]
        [Arguments(1_000_000L)]
        [Arguments(-100L)]
        public async Task An_extra_outside_the_file_throws_like_the_old_reader(long offset)
        {
            const string p = "gumpartlegacymul";
            Builder b = new Builder();
            Row row = b.Add(Name(p, 0), UopFixture.WithExtra(1, 2, Bytes(4, 1)), 0);
            row.Offset = offset;
            byte[] data = b.Build(new List<IReadOnlyList<Row>> { new List<Row> { row } }, new[] { 0 });

            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write(GumpFile, data);
            string path = dir.FilePath(GumpFile);

            Type expected = Failure(() => OldReadIndex(path, ".tga", GumpLength, true));
            await Assert.That(expected).IsNotNull();
            await Assert.That(Failure(() => NewReadIndex(path, GumpLength, true))).IsEqualTo(expected);
        }

        [Test]
        public async Task A_failed_build_releases_the_file()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            byte[] data = ArtContainer();
            dir.Write(ArtFile, data[..(data.Length - 20)]);
            string path = dir.FilePath(ArtFile);

            _ = Failure(() => NewReadIndex(path, ArtLength, false));
            File.Delete(path);

            await Assert.That(File.Exists(path)).IsFalse();
        }

        [Test]
        public async Task Span_hash_equals_string_hash()
        {
            Random random = new Random(1234);
            int mismatches = 0;
            for (int n = 0; n < 20000; n++)
            {
                char[] chars = new char[random.Next(0, 64)];
                for (int i = 0; i < chars.Length; i++)
                {
                    // Mostly ASCII, sometimes a char above 0xFF: every char contributes 16 bits.
                    chars[i] = random.Next(10) == 0 ? (char)random.Next(0x100, 0xD800) : (char)random.Next(0x20, 0x7F);
                }

                string name = new string(chars);
                if (UopUtils.HashFileName(name) != UopUtils.HashFileName(name.AsSpan()))
                {
                    mismatches++;
                }
            }

            await Assert.That(mismatches).IsEqualTo(0);
            await Assert.That(UopUtils.HashFileName(ReadOnlySpan<char>.Empty)).IsEqualTo(UopUtils.HashFileName(string.Empty));
        }

        [Test]
        [Arguments("build/artlegacymul/", 8, ".tga")]
        [Arguments("build/gumpartlegacymul/", 7, ".tga")]
        [Arguments("build/map0legacymul/", 8, ".dat")]
        [Arguments("build/animationlegacyframe/000400/", 2, ".bin")]
        [Arguments("", 1, "")]
        public async Task Name_hasher_equals_formatted_names(string prefix, int digits, string suffix)
        {
            UopNameHasher hasher = new UopNameHasher(prefix, digits, suffix);
            string format = "D" + digits;

            List<int> ids = new List<int> { -1, -123, int.MaxValue, int.MinValue, 99_999_999, 100_000_000, 123_456_789 };
            for (int i = 0; i < 0x14000; i++)
            {
                ids.Add(i);
            }

            int mismatches = 0;
            foreach (int id in ids)
            {
                if (hasher.Hash(id) != UopUtils.HashFileName(prefix + id.ToString(format) + suffix))
                {
                    mismatches++;
                }
            }

            await Assert.That(mismatches).IsEqualTo(0);

            Dictionary<ulong, int> hashes = hasher.HashIds(300);
            await Assert.That(hashes.Count).IsEqualTo(300);
            await Assert.That(hashes[UopUtils.HashFileName(prefix + 299.ToString(format) + suffix)]).IsEqualTo(299);
        }

        [Test]
        public async Task Animation_frame_hash_equals_formatted_names()
        {
            int[] bodies = { 0, 1, 9, 400, 1253, 99_999, 999_999, 1_000_000, 0xFFFF, int.MaxValue, -1, int.MinValue };
            List<int> actions = new List<int> { -1, -80, 1000, 99_999, int.MaxValue, int.MinValue };
            for (int i = 0; i < 300; i++)
            {
                actions.Add(i);
            }

            int mismatches = 0;
            foreach (int body in bodies)
            {
                foreach (int action in actions)
                {
                    if (UopNameHasher.HashAnimationFrame(body, action) != UopUtils.HashFileName($"build/animationlegacyframe/{body:D6}/{action:D2}.bin"))
                    {
                        mismatches++;
                    }
                }
            }

            await Assert.That(mismatches).IsEqualTo(0);
        }
    }
}
