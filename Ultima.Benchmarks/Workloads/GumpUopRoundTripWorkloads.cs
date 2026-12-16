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
using System.Drawing;
using System.IO;
using System.IO.Hashing;
using System.Linq;
using Microsoft.Extensions.Logging.Abstractions;
using Ultima.Benchmarks.Harness;
using Ultima.Uop;

namespace Ultima.Benchmarks.Workloads
{
    /// <summary>
    /// roundtrip-uop-gump: saves the client's gumps as a UOP with <see cref="ClientFileSaver"/>, reopens the
    /// output as a client and compares every gump's pixels with the original; then compares the output's
    /// entries with the client's gumpartLegacyMUL.uop and with what writing gumpart.mul and packing it
    /// produces. Prints a summary; the hash covers its counts.
    /// </summary>
    internal static class GumpUopRoundTripWorkloads
    {
        private const string _uopName = "gumpartLegacyMUL.uop";

        public static IEnumerable<Workload> All()
        {
            yield return new Workload("roundtrip-uop-gump",
                "Gump UOP save: pixels of the reopened output vs. the client, entries vs. the client's UOP and the mul+pack output.",
                Prepare);
        }

        private static Prepared Prepare(BenchSession session)
        {
            if (!session.HasFile(_uopName))
            {
                throw new WorkloadSkippedException($"the client has no {_uopName}");
            }

            return new Prepared(context =>
            {
                string root = session.NewTempDirectory("roundtrip-uop-gump");
                try
                {
                    Run(session, context, root);
                }
                finally
                {
                    using (context.Untimed())
                    {
                        BenchSession.DeleteDirectory(root);
                    }
                }
            });
        }

        private static void Run(BenchSession session, IterationContext context, string root)
        {
            string newDirectory = Path.Combine(root, "new");
            string oldDirectory = Path.Combine(root, "old");
            string mulDirectory = Path.Combine(root, "mul");
            Directory.CreateDirectory(newDirectory);
            Directory.CreateDirectory(oldDirectory);
            Directory.CreateDirectory(mulDirectory);

            string clientUop = session.Files.GetFilePath(_uopName);
            string newUop = Path.Combine(newDirectory, _uopName);
            string oldUop = Path.Combine(oldDirectory, _uopName);

            using (UltimaClient client = session.OpenClient(false))
            {
                bool wroteMul = false;
                using (context.Stage("save"))
                {
                    ClientFileSaver.Save(client, FileType.GumpartLegacyMul, newDirectory, ContainerFormat.Uop, path =>
                    {
                        wroteMul = true;
                        client.Gumps.Save(path);
                    });
                }

                Console.WriteLine($"  save wrote a mul first: {wroteMul}");

                using (context.Stage("mul+pack"))
                {
                    client.Gumps.Save(mulDirectory);
                    new LegacyMulFileConverter(NullLogger.Instance).ToUop(Path.Combine(mulDirectory, "Gumpart.mul"),
                        Path.Combine(mulDirectory, "Gumpidx.mul"), oldUop, FileType.GumpartLegacyMul, 0,
                        UopFileNames.DefaultCompression(FileType.GumpartLegacyMul));
                }
            }

            using (context.Untimed())
            {
                ComparePixels(session, context, newDirectory);
                CompareEntries(context, clientUop, newUop, oldUop);
            }
        }

        private static void ComparePixels(BenchSession session, IterationContext context, string newDirectory)
        {
            using UltimaClient original = session.OpenClient(false);
            using UltimaClient saved = new UltimaClient(ClientFiles.FromDirectory(newDirectory),
                new ClientOptions { CacheData = false, CacheCapacityAnimations = 0 });

            int count = Math.Max(original.Gumps.GetCount(), saved.Gumps.GetCount());
            int both = 0;
            int equal = 0;
            int onlyOriginal = 0;
            int onlySaved = 0;
            List<int> examples = new List<int>();

            for (int id = 0; id < count; id++)
            {
                ulong? a = PixelHash(original, id);
                ulong? b = PixelHash(saved, id);
                if (a == null && b == null)
                {
                    continue;
                }

                if (a == null || b == null)
                {
                    if (a == null)
                    {
                        ++onlySaved;
                    }
                    else
                    {
                        ++onlyOriginal;
                    }

                    if (examples.Count < 8)
                    {
                        examples.Add(id);
                    }

                    continue;
                }

                ++both;
                if (a == b)
                {
                    ++equal;
                }
                else if (examples.Count < 8)
                {
                    examples.Add(id);
                }
            }

            Console.WriteLine($"  pixels: {both} gumps in both, {equal} equal, {both - equal} differ, "
                + $"{onlyOriginal} only in the client, {onlySaved} only in the output"
                + (examples.Count > 0 ? $" (e.g. {string.Join(", ", examples.Select(i => $"0x{i:X}"))})" : string.Empty));

            context.Add(both);
            context.Add(equal);
            context.Add(onlyOriginal);
            context.Add(onlySaved);
        }

        private static ulong? PixelHash(UltimaClient client, int id)
        {
            using Bitmap bitmap = client.Gumps.GetGump(id);
            if (bitmap == null)
            {
                return null;
            }

            XxHash64 hash = new XxHash64();
            Hashing.AppendBitmap(hash, bitmap);
            return hash.GetCurrentHashAsUInt64();
        }

        private static void CompareEntries(IterationContext context, string clientUop, string newUop, string oldUop)
        {
            UopFile client = UopFile.Read(clientUop);
            UopFile saved = UopFile.Read(newUop);
            UopFile packed = UopFile.Read(oldUop);

            Console.WriteLine($"  client: {client.Describe()}");
            Console.WriteLine($"  output: {saved.Describe()}");
            Console.WriteLine($"  mul+pack: {packed.Describe()}");

            Dictionary<ulong, UopFile.Entry> clientById = client.Entries.ToDictionary(e => e.Identifier);
            int identical = 0;
            int differ = 0;
            int notInClient = 0;
            foreach (UopFile.Entry entry in saved.Entries)
            {
                if (!clientById.TryGetValue(entry.Identifier, out UopFile.Entry original))
                {
                    ++notInClient;
                }
                else if (original.Flag == entry.Flag && original.DecompressedSize == entry.DecompressedSize
                         && client.Payload(original).SequenceEqual(saved.Payload(entry)))
                {
                    ++identical;
                }
                else
                {
                    ++differ;
                }
            }

            HashSet<ulong> savedIds = saved.Entries.Select(e => e.Identifier).ToHashSet();
            int dropped = client.Entries.Count(e => !savedIds.Contains(e.Identifier));
            bool sameSetAsPack = saved.Entries.Select(e => e.Identifier).SequenceEqual(packed.Entries.Select(e => e.Identifier));
            int differentHeaderLength = client.Entries.Count(e => e.HeaderLength != 12);

            Console.WriteLine($"  output vs client: {identical} entries identical (payload, flag, decompressed size), {differ} differ, "
                + $"{notInClient} not in the client, {dropped} client entries not written; "
                + $"client entry headers not 12 bytes: {differentHeaderLength}");
            Console.WriteLine($"  output vs mul+pack: same ids in the same order: {sameSetAsPack}");

            context.Add(identical);
            context.Add(differ);
            context.Add(notInClient);
            context.Add(dropped);
            context.Add(sameSetAsPack);
        }

        /// <summary>
        /// A UOP's header and table, with the payloads read from the file on demand.
        /// </summary>
        private sealed class UopFile
        {
            public sealed class Entry
            {
                public long Offset;
                public int HeaderLength;
                public int CompressedSize;
                public int DecompressedSize;
                public ulong Identifier;
                public short Flag;
            }

            private string _path;

            public int Version;
            public int BlockCapacity;
            public long Length;
            public List<Entry> Entries = new List<Entry>();

            public static UopFile Read(string path)
            {
                UopFile result = new UopFile { _path = path, Length = new FileInfo(path).Length };
                using FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                byte[] header = new byte[24];
                stream.ReadExactly(header);
                result.Version = BitConverter.ToInt32(header, 4);
                result.BlockCapacity = BitConverter.ToInt32(header, 20);

                UopTableReader reader = new UopTableReader(stream);
                try
                {
                    reader.ReadHeader();
                    while (reader.MoveNext(out UopTableEntry entry))
                    {
                        if (entry.Offset == 0)
                        {
                            continue;
                        }

                        result.Entries.Add(new Entry
                        {
                            Offset = entry.Offset,
                            HeaderLength = entry.HeaderLength,
                            CompressedSize = entry.CompressedLength,
                            DecompressedSize = entry.DecompressedLength,
                            Identifier = entry.Hash,
                            Flag = entry.Flag
                        });
                    }
                }
                finally
                {
                    reader.Dispose();
                }

                return result;
            }

            public byte[] Payload(Entry entry)
            {
                using FileStream stream = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read, 1);
                stream.Seek(entry.Offset + entry.HeaderLength, SeekOrigin.Begin);
                byte[] data = new byte[entry.CompressedSize];
                stream.ReadExactly(data);
                return data;
            }

            public string Describe()
            {
                string flags = string.Join(", ", Entries.GroupBy(e => e.Flag).OrderBy(g => g.Key).Select(g => $"flag {g.Key}: {g.Count()}"));
                string headers = string.Join(", ", Entries.GroupBy(e => e.HeaderLength).OrderBy(g => g.Key).Select(g => $"{g.Key}: {g.Count()}"));
                long payload = Entries.Sum(e => (long)e.CompressedSize);
                return $"{Length:N0} bytes, version {Version}, {BlockCapacity} per block, {Entries.Count} entries ({flags}), "
                    + $"payload {payload:N0}, entry header lengths ({headers})";
            }
        }
    }
}
