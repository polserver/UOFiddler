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
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Ultima.Helpers;
using Ultima.Tests.Fixtures;
using Ultima.Uop;

namespace Ultima.Tests.Synthetic
{
    /// <summary>
    /// A gump UOP save from a client whose gumps come from a UOP copies untouched entries as stored and
    /// otherwise writes what writing gumpart.mul and packing it writes.
    /// </summary>
    public class GumpUopSaveTests
    {
        private const string _pattern = "gumpartlegacymul";
        private const string _extension = ".tga";
        private const string _uopName = "gumpartLegacyMUL.uop";

        private const int _storedId = 1;
        private const int _zlibId = 2;
        private const int _mythicId = 3;
        private const int _emptyMythicId = 4;
        private const int _emptyStoredId = 5;
        private const int _emptyZlibId = 6;
        private const int _largeMythicId = 7;
        private const int _addedId = 20;

        private static readonly int[] _drawableIds = { _storedId, _zlibId, _mythicId, _largeMythicId };

        private static ushort[] Pixels10x4(int seed)
        {
            ushort[] pixels = new ushort[10 * 4];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = (i + seed) % 3 == 0 ? (ushort)0 : (ushort)(0x8000 | ((i * 37 + seed * 101) & 0x7FFF) | 1);
            }

            return pixels;
        }

        private static UopEntry Packed(int id, int width, int height, ushort[] pixels, CompressionFlag flag)
        {
            byte[] rle = pixels == null ? Array.Empty<byte>() : GumpFixture.Encode(width, height, pixels);
            byte[] payload = LegacyMulFileConverter.BuildGumpPayload(id, rle, width, height, flag, out int decompressedSize);

            return flag == CompressionFlag.None
                ? UopEntry.Stored(_pattern, _extension, id, payload)
                : UopEntry.Raw(_pattern, _extension, id, payload, decompressedSize, (short)flag);
        }

        /// <summary>
        /// A gump UOP with one entry of every compression flag, a larger Mythic one, and a 0x0 placeholder of
        /// each flag (which no save keeps).
        /// </summary>
        private static List<UopEntry> MixedEntries()
        {
            return new List<UopEntry>
            {
                Packed(_storedId, GumpFixture.Width, GumpFixture.Height, GumpFixture.Pixels6x3(1), CompressionFlag.None),
                Packed(_zlibId, GumpFixture.Width, GumpFixture.Height, GumpFixture.Pixels6x3(2), CompressionFlag.Zlib),
                Packed(_mythicId, GumpFixture.Width, GumpFixture.Height, GumpFixture.Pixels6x3(3), CompressionFlag.Mythic),
                Packed(_emptyMythicId, 0, 0, null, CompressionFlag.Mythic),
                Packed(_emptyStoredId, 0, 0, null, CompressionFlag.None),
                Packed(_emptyZlibId, 0, 0, null, CompressionFlag.Zlib),
                Packed(_largeMythicId, 10, 4, Pixels10x4(7), CompressionFlag.Mythic)
            };
        }

        /// <summary>
        /// Today's two-step save: the store's own gumpart.mul, packed with the default compression.
        /// </summary>
        private static string SaveThroughMul(UltimaClient client, string directory)
        {
            string mulDirectory = Path.Combine(directory, "mul");
            Directory.CreateDirectory(mulDirectory);
            client.Gumps.Save(mulDirectory);

            string uop = Path.Combine(directory, _uopName);
            new LegacyMulFileConverter(NullLogger.Instance).ToUop(Path.Combine(mulDirectory, "Gumpart.mul"),
                Path.Combine(mulDirectory, "Gumpidx.mul"), uop, FileType.GumpartLegacyMul, 0,
                UopFileNames.DefaultCompression(FileType.GumpartLegacyMul));

            return uop;
        }

        private static string SaveThroughSaver(UltimaClient client, string directory, out bool wroteMul)
        {
            bool called = false;
            ClientFileSaver.Save(client, FileType.GumpartLegacyMul, directory, ContainerFormat.Uop, path =>
            {
                called = true;
                client.Gumps.Save(path);
            });

            wroteMul = called;
            return Path.Combine(directory, _uopName);
        }

        private static Dictionary<int, string> PixelsOf(UltimaClient client, int count)
        {
            Dictionary<int, string> result = new Dictionary<int, string>();
            for (int id = 0; id < count; id++)
            {
                System.Drawing.Bitmap bmp = client.Gumps.GetGump(id);
                if (bmp != null)
                {
                    result[id] = $"{bmp.Width}x{bmp.Height}:{Pixels.Format(Pixels.Read(bmp))}";
                }
            }

            return result;
        }

        private static UltimaClient OpenUop(string uop)
        {
            string directory = Path.Combine(Path.GetDirectoryName(uop), "reload-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            File.Copy(uop, Path.Combine(directory, _uopName));
            return new UltimaClient(ClientFiles.FromDirectory(directory));
        }

        [Test]
        public async Task Untouched_gumps_are_copied_as_stored()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            List<UopEntry> source = MixedEntries();
            dir.Write(_uopName, UopFixture.Build(source));

            using UltimaClient client = dir.OpenClient();
            Dictionary<int, string> expectedPixels = PixelsOf(client, 32);

            ParsedUop old = ParsedUop.Read(SaveThroughMul(client, Path.Combine(dir.Output, "old")));
            string saved = SaveThroughSaver(client, Path.Combine(dir.Output, "new"), out bool wroteMul);
            ParsedUop result = ParsedUop.Read(saved);

            await Assert.That(wroteMul).IsFalse();
            await Assert.That(result.Version).IsEqualTo(old.Version);
            await Assert.That(result.BlockCapacity).IsEqualTo(old.BlockCapacity);
            await Assert.That(result.Entries.Select(e => e.Identifier).ToArray().SequenceEqual(old.Entries.Select(e => e.Identifier).ToArray())).IsTrue();
            await Assert.That(result.Entries.Select(e => e.Identifier).ToArray().SequenceEqual(_drawableIds.Select(Hash).ToArray())).IsTrue();

            foreach (ParsedUop.Entry entry in result.Entries)
            {
                UopEntry original = source.Single(e => e.Hash == entry.Identifier);

                await Assert.That(entry.Payload.SequenceEqual(original.Data)).IsTrue();
                await Assert.That(entry.Flag).IsEqualTo(original.Flag);
                await Assert.That(entry.DecompressedSize).IsEqualTo(original.DecompressedSize);
                await Assert.That(entry.CompressedSize).IsEqualTo(original.Data.Length);
                // Version 4: the table hash is the Adler32 of the entry header, as the packer writes it.
                await Assert.That(entry.Header.Length).IsEqualTo(12);
                await Assert.That(entry.Hash).IsEqualTo(UopUtils.HashAdler32(entry.Header));
                // The fixture has no entry headers, so its table hash is the payload's: the data is the same.
                await Assert.That(UopUtils.HashAdler32(entry.Payload)).IsEqualTo(ParsedUop.Read(dir.FilePath(_uopName))
                    .Entries.Single(e => e.Identifier == entry.Identifier).Hash);
            }

            await Assert.That(client.Gumps.ModifiedCount).IsEqualTo(0);

            using UltimaClient reloaded = OpenUop(saved);
            await Assert.That(PixelsOf(reloaded, 32).SequenceEqual(expectedPixels)).IsTrue();
        }

        [Test]
        public async Task Edited_gumps_are_written_as_the_packer_writes_them()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            List<UopEntry> source = MixedEntries();
            dir.Write(_uopName, UopFixture.Build(source));

            using UltimaClient client = dir.OpenClient();
            ushort[] replacedStored = GumpFixture.Pixels6x3(11);
            ushort[] replacedMythic = Pixels10x4(12);
            ushort[] added = GumpFixture.Pixels6x3(13);
            client.Gumps.ReplaceGump(_storedId, Pixels.Create(GumpFixture.Width, GumpFixture.Height, replacedStored));
            client.Gumps.ReplaceGump(_largeMythicId, Pixels.Create(10, 4, replacedMythic));
            client.Gumps.ReplaceGump(_addedId, Pixels.Create(GumpFixture.Width, GumpFixture.Height, added));
            client.Gumps.RemoveGump(_mythicId);
            Dictionary<int, string> expectedPixels = PixelsOf(client, 32);

            ParsedUop old = ParsedUop.Read(SaveThroughMul(client, Path.Combine(dir.Output, "old")));
            string saved = SaveThroughSaver(client, Path.Combine(dir.Output, "new"), out bool wroteMul);
            ParsedUop result = ParsedUop.Read(saved);

            await Assert.That(wroteMul).IsFalse();
            await Assert.That(result.Entries.Select(e => e.Identifier).ToArray().SequenceEqual(old.Entries.Select(e => e.Identifier).ToArray())).IsTrue();
            await Assert.That(result.Entries.Any(e => e.Identifier == Hash(_mythicId))).IsFalse();

            foreach (int id in new[] { _storedId, _largeMythicId, _addedId })
            {
                ParsedUop.Entry written = result.Entries.Single(e => e.Identifier == Hash(id));
                ParsedUop.Entry packed = old.Entries.Single(e => e.Identifier == Hash(id));

                await Assert.That(written.Payload.SequenceEqual(packed.Payload)).IsTrue();
                await Assert.That(written.Flag).IsEqualTo(packed.Flag);
                await Assert.That(written.DecompressedSize).IsEqualTo(packed.DecompressedSize);
            }

            ParsedUop.Entry untouched = result.Entries.Single(e => e.Identifier == Hash(_zlibId));
            await Assert.That(untouched.Payload.SequenceEqual(source.Single(e => e.Hash == Hash(_zlibId)).Data)).IsTrue();
            await Assert.That(untouched.Flag).IsEqualTo((short)CompressionFlag.Zlib);
            await Assert.That(client.Gumps.ModifiedCount).IsEqualTo(0);

            using UltimaClient reloaded = OpenUop(saved);
            await Assert.That(PixelsOf(reloaded, 32).SequenceEqual(expectedPixels)).IsTrue();
        }

        [Test]
        public async Task A_stored_gump_uop_saves_as_the_packer_writes_it()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            List<UopEntry> source = new List<UopEntry>
            {
                Packed(0, GumpFixture.Width, GumpFixture.Height, GumpFixture.Pixels6x3(0), CompressionFlag.None),
                Packed(_emptyStoredId, 0, 0, null, CompressionFlag.None)
            };

            // More than one block of entries.
            for (int id = 10; id < 250; id++)
            {
                source.Add(Packed(id, GumpFixture.Width, GumpFixture.Height, GumpFixture.Pixels6x3(id), CompressionFlag.None));
            }

            dir.Write(_uopName, UopFixture.Build(source));

            using UltimaClient client = dir.OpenClient();
            ParsedUop old = ParsedUop.Read(SaveThroughMul(client, Path.Combine(dir.Output, "old")));
            ParsedUop result = ParsedUop.Read(SaveThroughSaver(client, Path.Combine(dir.Output, "new"), out bool wroteMul));

            await Assert.That(wroteMul).IsFalse();
            await Assert.That(result.Entries.Count).IsEqualTo(241);
            await Assert.That(result.WithoutTimestamps().SequenceEqual(old.WithoutTimestamps())).IsTrue();
        }

        [Test]
        public async Task A_verdata_patched_gump_is_encoded_not_copied()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write(_uopName, UopFixture.Build(MixedEntries()));
            ushort[] patch = GumpFixture.Pixels6x3(21);
            dir.Write("verdata.mul", VerdataFixture.Build((VerdataFixture.GumpFile, _zlibId,
                (GumpFixture.Width << 16) | GumpFixture.Height, GumpFixture.Encode(GumpFixture.Width, GumpFixture.Height, patch))));

            using UltimaClient client = dir.OpenClient();
            await Assert.That(client.Gumps.TryOpenStoredUopEntry(_zlibId, out _)).IsFalse();
            Dictionary<int, string> expectedPixels = PixelsOf(client, 32);

            ParsedUop old = ParsedUop.Read(SaveThroughMul(client, Path.Combine(dir.Output, "old")));
            string saved = SaveThroughSaver(client, Path.Combine(dir.Output, "new"), out _);
            ParsedUop result = ParsedUop.Read(saved);

            ParsedUop.Entry written = result.Entries.Single(e => e.Identifier == Hash(_zlibId));
            ParsedUop.Entry packed = old.Entries.Single(e => e.Identifier == Hash(_zlibId));
            await Assert.That(written.Payload.SequenceEqual(packed.Payload)).IsTrue();
            await Assert.That(written.Flag).IsEqualTo((short)0);

            using UltimaClient reloaded = OpenUop(saved);
            await Assert.That(PixelsOf(reloaded, 32).SequenceEqual(expectedPixels)).IsTrue();
        }

        [Test]
        public async Task Encoding_an_unread_gump_does_not_cache_it()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write(_uopName, UopFixture.Build(MixedEntries()));
            ushort[] patch = GumpFixture.Pixels6x3(21);
            dir.Write("verdata.mul", VerdataFixture.Build((VerdataFixture.GumpFile, _zlibId,
                (GumpFixture.Width << 16) | GumpFixture.Height, GumpFixture.Encode(GumpFixture.Width, GumpFixture.Height, patch))));

            // A cache of one: had the save cached the patched gump it encodes, the gump read before it would be evicted.
            using UltimaClient client = new UltimaClient(
                ClientFiles.FromDirectory(dir.Path), new ClientOptions { CacheCapacityGumps = 1 });
            System.Drawing.Bitmap read = client.Gumps.GetGump(_storedId);

            string saved = SaveThroughSaver(client, Path.Combine(dir.Output, "new"), out _);

            await Assert.That(client.Gumps.GetGump(_storedId)).IsSameReferenceAs(read);
            await Assert.That(Pixels.Format(Pixels.Read(read))).IsEqualTo(Pixels.Format(GumpFixture.Pixels6x3(1)));

            using UltimaClient reloaded = OpenUop(saved);
            await Assert.That(Pixels.Format(Pixels.Read(reloaded.Gumps.GetGump(_zlibId)))).IsEqualTo(Pixels.Format(patch));
        }

        [Test]
        public async Task Gumps_from_a_mul_save_as_before()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            GumpStoreTests.WriteGumps(dir, 0);

            using UltimaClient client = dir.OpenClient();
            client.Gumps.ReplaceGump(3, Pixels.Create(GumpFixture.Width, GumpFixture.Height, GumpFixture.Pixels6x3(5)));

            ParsedUop old = ParsedUop.Read(SaveThroughMul(client, Path.Combine(dir.Output, "old")));
            ParsedUop result = ParsedUop.Read(SaveThroughSaver(client, Path.Combine(dir.Output, "new"), out bool wroteMul));

            await Assert.That(wroteMul).IsTrue();
            await Assert.That(result.Entries.Count).IsEqualTo(3);
            await Assert.That(result.WithoutTimestamps().SequenceEqual(old.WithoutTimestamps())).IsTrue();
        }

        [Test]
        [Arguments(FileType.ArtLegacyMul)]
        [Arguments(FileType.SoundLegacyMul)]
        public async Task Other_types_still_write_the_mul_and_pack_it(FileType type)
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write(_uopName, UopFixture.Build(MixedEntries()));
            (string mulName, string idxName, string uopName) = UopFileNames.For(type);

            using UltimaClient client = dir.OpenClient();
            bool called = false;
            ClientFileSaver.Save(client, type, dir.Output, ContainerFormat.Uop, path =>
            {
                called = true;
                File.WriteAllBytes(Path.Combine(path, mulName), new byte[] { 1, 2, 3, 4 });
                File.WriteAllBytes(Path.Combine(path, idxName), new byte[] { 0, 0, 0, 0, 4, 0, 0, 0, 0, 0, 0, 0 });
            });

            await Assert.That(called).IsTrue();
            await Assert.That(ParsedUop.Read(Path.Combine(dir.Output, uopName)).Entries.Count).IsEqualTo(1);
        }

        private static ulong Hash(int id)
        {
            return UopEntry.NameHash(_pattern, _extension, id);
        }

        /// <summary>
        /// A UOP read back: header fields and every table entry with its header and payload bytes.
        /// </summary>
        private sealed class ParsedUop
        {
            public sealed class Entry
            {
                public long Offset;
                public ulong Identifier;
                public uint Hash;
                public short Flag;
                public int CompressedSize;
                public int DecompressedSize;
                public byte[] Header;
                public byte[] Payload;
            }

            private byte[] _file;

            public int Version { get; private set; }

            public int BlockCapacity { get; private set; }

            public List<Entry> Entries { get; } = new List<Entry>();

            public static ParsedUop Read(string path)
            {
                byte[] file = File.ReadAllBytes(path);
                ParsedUop result = new ParsedUop
                {
                    _file = file,
                    Version = BitConverter.ToInt32(file, 4),
                    BlockCapacity = BitConverter.ToInt32(file, 20)
                };

                UopTableReader reader = new UopTableReader(file);
                try
                {
                    if (!reader.ReadHeader())
                    {
                        throw new InvalidDataException("Not a UOP.");
                    }

                    while (reader.MoveNext(out UopTableEntry entry))
                    {
                        if (entry.Offset == 0)
                        {
                            continue;
                        }

                        result.Entries.Add(new Entry
                        {
                            Offset = entry.Offset,
                            Identifier = entry.Hash,
                            Hash = entry.DataHash,
                            Flag = entry.Flag,
                            CompressedSize = entry.CompressedLength,
                            DecompressedSize = entry.DecompressedLength,
                            Header = file.AsSpan((int)entry.Offset, entry.HeaderLength).ToArray(),
                            Payload = file.AsSpan((int)entry.Offset + entry.HeaderLength, entry.CompressedLength).ToArray()
                        });
                    }
                }
                finally
                {
                    reader.Dispose();
                }

                return result;
            }

            /// <summary>
            /// The file with each entry header's timestamp and the table hash of that header zeroed: what
            /// differs between two packs of the same data.
            /// </summary>
            public byte[] WithoutTimestamps()
            {
                byte[] masked = (byte[])_file.Clone();
                foreach (Entry entry in Entries)
                {
                    if (entry.Header.Length == 12)
                    {
                        Array.Clear(masked, (int)entry.Offset + 4, 8);
                    }
                }

                // Table rows hold the header Adler32 at offset 28 of each 34 byte record.
                foreach (Entry entry in Entries)
                {
                    byte[] row = BitConverter.GetBytes(entry.Offset);
                    for (int i = 0; i + 34 <= masked.Length; i++)
                    {
                        if (masked.AsSpan(i, 8).SequenceEqual(row) && BitConverter.ToUInt64(masked, i + 20) == entry.Identifier)
                        {
                            Array.Clear(masked, i + 28, 4);
                            break;
                        }
                    }
                }

                return masked;
            }
        }
    }
}
