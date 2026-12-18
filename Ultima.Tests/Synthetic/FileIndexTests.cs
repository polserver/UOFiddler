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
using System.Threading;
using System.Threading.Tasks;
using Ultima.IO;
using Ultima.Tests.Fixtures;
using Ultima.Uop;

namespace Ultima.Tests.Synthetic
{
    public class FileIndexTests
    {
        // The light files stand in for any plain idx/mul pair: nothing else reads them in this class.
        private const string IdxName = "lightidx.mul";
        private const string MulName = "light.mul";

        private static byte[] RawIdx(params (int Lookup, int Length, int Extra)[] rows)
        {
            MemoryStream ms = new MemoryStream();
            using (BinaryWriter w = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                foreach ((int lookup, int length, int extra) in rows)
                {
                    w.Write(lookup);
                    w.Write(length);
                    w.Write(extra);
                }
            }

            return ms.ToArray();
        }

        private static byte[] ReadAll(Stream stream, int length)
        {
            byte[] buffer = new byte[length];
            stream.ReadExactly(buffer, 0, length);
            return buffer;
        }

        [Test]
        public async Task Valid_entry_reports_length_extra_and_seeks_to_its_payload()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            MulFixture.Write(dir, IdxName, MulName, new[]
            {
                new MulEntry(new byte[] { 1, 2, 3, 4 }, 7),
                new MulEntry(new byte[] { 9, 8, 7 }, 11)
            });
            using UltimaClient client = dir.OpenClient();

            using FileIndex index = new FileIndex(client.Files, () => client.Verdata, IdxName, MulName, 2, -1);

            await Assert.That(index.Valid(1, out int length, out int extra, out bool patched)).IsTrue();
            await Assert.That(length).IsEqualTo(3);
            await Assert.That(extra).IsEqualTo(11);
            await Assert.That(patched).IsFalse();

            using (Stream stream = index.Seek(1, out int seekLength, out int seekExtra, out bool _))
            {
                await Assert.That(seekLength).IsEqualTo(3);
                await Assert.That(seekExtra).IsEqualTo(11);
                await Assert.That(Convert.ToHexString(ReadAll(stream, 3))).IsEqualTo("090807");
            }
        }

        [Test]
        public async Task Entries_marked_unused_are_invalid_and_do_not_seek()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            // slot 0 lookup -1 / length -1, slot 1 lookup -1 / length 0, slot 2 a real lookup with
            // length -1, slot 3 valid.
            dir.Write(IdxName, RawIdx((-1, -1, -1), (-1, 0, 0), (2, -1, 5), (0, 2, 3)));
            dir.Write(MulName, new byte[] { 0xAA, 0xBB, 0xCC });
            using UltimaClient client = dir.OpenClient();

            using FileIndex index = new FileIndex(client.Files, () => client.Verdata, IdxName, MulName, 4, -1);

            for (int slot = 0; slot < 3; ++slot)
            {
                await Assert.That(index.Valid(slot, out int length, out int extra, out bool _)).IsFalse();
                await Assert.That(length).IsEqualTo(0);
                await Assert.That(extra).IsEqualTo(0);
                await Assert.That(index.Seek(slot, out int _, out int _, out bool _)).IsNull();
            }

            await Assert.That(index.Valid(3, out int _, out int _, out bool _)).IsTrue();
        }

        [Test]
        public async Task Zero_length_entry_is_valid_with_length_zero()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write(IdxName, RawIdx((0, 0, 3)));
            dir.Write(MulName, new byte[] { 1 });
            using UltimaClient client = dir.OpenClient();

            using FileIndex index = new FileIndex(client.Files, () => client.Verdata, IdxName, MulName, 1, -1);

            await Assert.That(index.Valid(0, out int length, out int extra, out bool _)).IsTrue();
            await Assert.That(length).IsEqualTo(0);
            await Assert.That(extra).IsEqualTo(3);
        }

        [Test]
        public async Task Ids_outside_the_index_are_invalid()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            MulFixture.Write(dir, IdxName, MulName, new[] { new MulEntry(new byte[] { 1 }) });
            using UltimaClient client = dir.OpenClient();

            using FileIndex index = new FileIndex(client.Files, () => client.Verdata, IdxName, MulName, 4, -1);

            foreach (int id in new[] { -1, 4, 5, int.MinValue, int.MaxValue })
            {
                await Assert.That(index.Valid(id, out int _, out int _, out bool _)).IsFalse();
                await Assert.That(index.Seek(id, out int _, out int _, out bool _)).IsNull();
            }
        }

        [Test]
        public async Task Index_shorter_than_requested_length_marks_the_rest_invalid()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            MulFixture.Write(dir, IdxName, MulName, new[]
            {
                new MulEntry(new byte[] { 1 }),
                new MulEntry(new byte[] { 2 })
            });
            using UltimaClient client = dir.OpenClient();

            using FileIndex index = new FileIndex(client.Files, () => client.Verdata, IdxName, MulName, 4, -1);

            await Assert.That(index.IndexLength).IsEqualTo(4L);
            await Assert.That(index.IdxLength).IsEqualTo(24L);
            await Assert.That(index.Valid(1, out int _, out int _, out bool _)).IsTrue();
            await Assert.That(index.Valid(2, out int _, out int _, out bool _)).IsFalse();
            await Assert.That(index.Valid(3, out int _, out int _, out bool _)).IsFalse();
        }

        [Test]
        public async Task Index_longer_than_requested_length_is_cut_at_the_length()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            MulFixture.Write(dir, IdxName, MulName, new[]
            {
                new MulEntry(new byte[] { 1 }),
                new MulEntry(new byte[] { 2 }),
                new MulEntry(new byte[] { 3 }),
                new MulEntry(new byte[] { 4 })
            });
            using UltimaClient client = dir.OpenClient();

            using FileIndex index = new FileIndex(client.Files, () => client.Verdata, IdxName, MulName, 2, -1);

            await Assert.That(index.IndexLength).IsEqualTo(2L);
            // IdxLength is the size of the file, not of the loaded part.
            await Assert.That(index.IdxLength).IsEqualTo(48L);
            await Assert.That(index.Valid(2, out int _, out int _, out bool _)).IsFalse();
        }

        [Test]
        public async Task Missing_files_give_an_index_where_everything_is_invalid()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = dir.OpenClient();

            using FileIndex index = new FileIndex(client.Files, () => client.Verdata, IdxName, MulName, 4, -1);

            await Assert.That(index.FileAccessor).IsNull();
            await Assert.That(index.MulPath).IsNull();
            await Assert.That(index.Valid(0, out int _, out int _, out bool _)).IsFalse();
            await Assert.That(index.Seek(0, out int _, out int _, out bool _)).IsNull();

            using FileIndex empty = FileIndex.CreateEmpty();
            await Assert.That(empty.Valid(0, out int _, out int _, out bool _)).IsFalse();
        }

        [Test]
        public async Task Idx_without_its_mul_is_not_loaded()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write(IdxName, RawIdx((0, 1, 0)));
            using UltimaClient client = dir.OpenClient();

            using FileIndex index = new FileIndex(client.Files, () => client.Verdata, IdxName, MulName, 1, -1);

            await Assert.That(index.FileAccessor).IsNull();
        }

        [Test]
        public async Task Uop_entries_are_found_by_name_hash_and_others_are_invalid()
        {
            const string pattern = "artlegacymul";
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("artlegacymul.uop", UopFixture.Build(new[]
            {
                UopEntry.Stored(pattern, ".tga", 0, new byte[] { 1, 2, 3 }),
                UopEntry.Stored(pattern, ".tga", 5, new byte[] { 4, 5 }),
                UopEntry.Unknown("build/artlegacymul/not-an-index.bin", new byte[] { 6 })
            }));
            using UltimaClient client = dir.OpenClient();

            using FileIndex index = new FileIndex(
                client.Files, () => client.Verdata, "artidx.mul", "art.mul", "artlegacymul.uop", 0x14000, 4, ".tga", 0x13FDC, false);

            await Assert.That(index.MulPath!.EndsWith("artlegacymul.uop")).IsTrue();
            // idxLength is the length the old idx would have had, in entries.
            await Assert.That(index.IdxLength).IsEqualTo(0x13FDCL * 12);

            await Assert.That(index.Valid(0, out int length0, out int _, out bool _)).IsTrue();
            await Assert.That(length0).IsEqualTo(3);
            await Assert.That(index.Valid(5, out int length5, out int _, out bool _)).IsTrue();
            await Assert.That(length5).IsEqualTo(2);
            await Assert.That(index.Valid(1, out int _, out int _, out bool _)).IsFalse();
            await Assert.That(index.Valid(6, out int _, out int _, out bool _)).IsFalse();

            using (Stream stream = index.Seek(5, out int _, out int _, out bool _))
            {
                await Assert.That(Convert.ToHexString(ReadAll(stream, 2))).IsEqualTo("0405");
            }
        }

        [Test]
        public async Task Uop_hash_matches_the_known_client_value()
        {
            // The one entry in MultiCollection.uop that is not a multi; the value is from the client.
            await Assert.That(UopUtils.HashFileName("build/multicollection/housing.bin"))
                .IsEqualTo(0x126D1E99DDEDEE0AUL);
            await Assert.That(UopEntry.NameHash("artlegacymul", ".tga", 12))
                .IsEqualTo(UopUtils.HashFileName("build/artlegacymul/00000012.tga"));
        }

        [Test]
        public async Task Uop_gump_entries_expose_the_width_and_height_stored_in_front_of_the_payload()
        {
            const string pattern = "gumpartlegacymul";
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("gumpartlegacymul.uop", UopFixture.Build(new[]
            {
                UopEntry.Stored(pattern, ".tga", 3, UopFixture.WithExtra(30, 20, new byte[] { 0xAB, 0xCD }))
            }));
            using UltimaClient client = dir.OpenClient();

            using FileIndex index = new FileIndex(
                client.Files, () => client.Verdata, "gumpidx.mul", "gumpart.mul", "gumpartlegacymul.uop", 0x12000, 12, ".tga", -1, true);

            IEntry entry = index[3];
            await Assert.That(entry.Extra1).IsEqualTo(30);
            await Assert.That(entry.Extra2).IsEqualTo(20);
            await Assert.That(entry.Length).IsEqualTo(2);
            await Assert.That(entry.Flag).IsEqualTo(CompressionFlag.None);
        }

        [Test]
        public async Task Cache_dimensions_persists_into_the_entry()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            MulFixture.Write(dir, IdxName, MulName, new[] { new MulEntry(new byte[] { 1 }, 0) });
            using UltimaClient client = dir.OpenClient();

            using FileIndex index = new FileIndex(client.Files, () => client.Verdata, IdxName, MulName, 2, -1);
            index.CacheDimensions(0, 30, 20);
            index.CacheDimensions(-1, 5, 5);
            index.CacheDimensions(9, 5, 5);

            await Assert.That(index[0].Extra1).IsEqualTo(30);
            await Assert.That(index[0].Extra2).IsEqualTo(20);
        }

        // TryRead's answer for one id, flattened so async tests can compare it: null when it finds nothing.
        private static (byte[] Bytes, bool Patched, int Extra)? MappedRead(FileIndex index, int id)
        {
            if (!index.TryRead(id, out FileIndex.EntryBytes entry))
            {
                return null;
            }

            using (entry)
            {
                return (entry.GetBytes().ToArray(), entry.Patched, entry.Entry.Extra);
            }
        }

        private static (byte[] Bytes, bool Patched, int Extra)? StreamRead(FileIndex index, int id)
        {
            Stream stream = index.Seek(id, out int length, out int extra, out bool patched);
            return stream == null ? null : (ReadAll(stream, length), patched, extra);
        }

        [Test]
        public async Task Mapped_reads_match_seek_for_file_verdata_unused_and_missing_entries()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            MulFixture.Write(dir, IdxName, MulName, new[]
            {
                new MulEntry(new byte[] { 1, 2, 3, 4 }, 7),
                null,
                new MulEntry(Array.Empty<byte>(), 3),
                new MulEntry(new byte[] { 9, 8, 7 }, unchecked((int)0xFFFF0002)),
                new MulEntry(new byte[] { 5 }, 1)
            });
            dir.Write("verdata.mul", VerdataFixture.Build((VerdataFixture.ArtFile, 4, 0x00050006, new byte[] { 0xAA, 0xBB })));
            using UltimaClient client = dir.OpenClient();

            using FileIndex index = new FileIndex(client.Files, () => client.Verdata, IdxName, MulName, 6, VerdataFixture.ArtFile);

            for (int id = -1; id <= 6; ++id)
            {
                (byte[] Bytes, bool Patched, int Extra)? mapped = MappedRead(index, id);
                (byte[] Bytes, bool Patched, int Extra)? seek = StreamRead(index, id);

                await Assert.That(mapped.HasValue).IsEqualTo(seek.HasValue);
                if (mapped.HasValue)
                {
                    await Assert.That(mapped.Value.Bytes).IsEquivalentTo(seek!.Value.Bytes);
                    await Assert.That(mapped.Value.Patched).IsEqualTo(seek.Value.Patched);
                    await Assert.That(mapped.Value.Extra).IsEqualTo(seek.Value.Extra);
                }
            }

            await Assert.That(MappedRead(index, 4)!.Value.Patched).IsTrue();
            await Assert.That(index.TryGetEntry(3, out Entry6D entry)).IsTrue();
            await Assert.That(entry.Extra1).IsEqualTo(index[3].Extra1);
            await Assert.That(entry.Extra2).IsEqualTo(index[3].Extra2);
        }

        [Test]
        public async Task An_entry_running_past_the_end_of_the_file_throws_like_read_exactly()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write(IdxName, RawIdx((0, 10, 0), (2, 2, 0)));
            dir.Write(MulName, new byte[] { 1, 2, 3, 4 });
            using UltimaClient client = dir.OpenClient();

            using FileIndex index = new FileIndex(client.Files, () => client.Verdata, IdxName, MulName, 2, -1);

            await Assert.That(() => MappedRead(index, 0)).Throws<EndOfStreamException>();
            await Assert.That(() => StreamRead(index, 0)).Throws<EndOfStreamException>();
            await Assert.That(MappedRead(index, 1)!.Value.Bytes).IsEquivalentTo(new byte[] { 3, 4 });
        }

        [Test]
        public async Task Mapped_reads_on_several_threads_survive_a_concurrent_dispose_loop()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            MulEntry[] entries = new MulEntry[64];
            for (int i = 0; i < entries.Length; ++i)
            {
                byte[] payload = new byte[512 + i];
                Array.Fill(payload, (byte)i);
                entries[i] = new MulEntry(payload, i);
            }

            MulFixture.Write(dir, IdxName, MulName, entries);
            using UltimaClient client = dir.OpenClient();
            using FileIndex index = new FileIndex(client.Files, () => client.Verdata, IdxName, MulName, entries.Length, -1);

            using CancellationTokenSource stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(800));
            int wrong = 0;
            long reads = 0;
            int disposals = 0;

            Task[] readers = new Task[4];
            for (int t = 0; t < readers.Length; ++t)
            {
                int seed = t;
                readers[t] = Task.Run(() =>
                {
                    int id = seed;
                    while (!stop.IsCancellationRequested)
                    {
                        id = (id + 7) % entries.Length;
                        (byte[] Bytes, bool Patched, int Extra)? read = MappedRead(index, id);
                        Interlocked.Increment(ref reads);
                        if (read == null || read.Value.Bytes.Length != 512 + id
                            || Array.Exists(read.Value.Bytes, b => b != id))
                        {
                            Interlocked.Increment(ref wrong);
                        }
                    }
                });
            }

            Task churn = Task.Run(() =>
            {
                while (!stop.IsCancellationRequested)
                {
                    index.Dispose();
                    ++disposals;
                    Thread.Yield();
                }
            });

            await Task.WhenAll(readers);
            await churn;

            await Assert.That(wrong).IsEqualTo(0);
            await Assert.That(reads).IsGreaterThan(0L);
            await Assert.That(disposals).IsGreaterThan(0);
        }
    }
}
