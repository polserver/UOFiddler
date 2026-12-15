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
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Hashing;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Ultima.Benchmarks.Harness;
using Ultima.Helpers;
using Ultima.Uop;

namespace Ultima.Benchmarks.Workloads
{
    /// <summary>
    /// Measures what copying untouched image entries raw on save would change: for every entry of an
    /// unmodified client, the stored (MUL-shaped) bytes against the bytes today's save writes, with the
    /// cause of each difference, plus the timings of a raw read and a simulated raw-copy save against
    /// today's decode and save.
    /// </summary>
    /// <remarks>
    /// Stages per iteration: "rawread" (every entry's MUL-shaped bytes, decompressed for UOP),
    /// "rawcopy-sim" (the same, written to a mul and idx in a temp folder, no dedup), for UOP clients
    /// "stored-read" and "passthrough-sim" (the stored, still compressed bytes, read and written),
    /// "decode" (every entry to a Bitmap on an uncached client, as save-* times it), "save" (the store's
    /// Save on a cached client) and, for UOP clients, "save-uop" (ClientFileSaver.Save to UOP). The
    /// comparison runs once, untimed, in the first iteration and prints a summary; the hash covers its
    /// class counts. The raw-copy stages are a harness simulation, not SDK code.
    /// </remarks>
    internal static class RawCopyWorkloads
    {
        private const int _examplesPerClass = 8;
        private const int _writeBufferSize = 1 << 20;

        private enum Kind
        {
            Art,
            Gump,
            Texture,
            Light,
        }

        private sealed class Spec
        {
            public string Name;
            public string Description;
            public Kind Kind;
            public string[] Requires;
            public Func<UltimaClient, FileIndex> OpenIndex;
            public Action<UltimaClient> Decode;
            public Action<UltimaClient, string> Save;
            public string SavedIdx;
            public string SavedMul;
            public FileType? UopType;
        }

        public static IEnumerable<Workload> All()
        {
            foreach (Spec spec in Specs())
            {
                yield return new Workload(spec.Name, spec.Description, session => Prepare(session, spec));
            }
        }

        private static IEnumerable<Spec> Specs()
        {
            yield return new Spec
            {
                Name = "rawcopy-art",
                Description = "Stored art entries vs. what ArtStore.Save writes; raw read vs. decode timings.",
                Kind = Kind.Art,
                Requires = new[] { "art.mul", "artLegacyMUL.uop" },
                OpenIndex = c => new FileIndex(c.Files, () => c.Verdata, "Artidx.mul", "Art.mul", "artLegacyMUL.uop", 0x14000, 4, ".tga", 0x13FDC, false),
                Decode = c =>
                {
                    int length = c.Art.GetIdxLength();
                    for (int i = 0; i < length; i++)
                    {
                        Bitmap bitmap = i < 0x4000 ? c.Art.GetLand(i) : c.Art.GetStatic(i - 0x4000, false);
                        bitmap?.Dispose();
                    }
                },
                Save = (c, dir) => c.Art.Save(dir),
                SavedIdx = "artidx.mul",
                SavedMul = "art.mul",
                UopType = FileType.ArtLegacyMul,
            };
            yield return new Spec
            {
                Name = "rawcopy-gumps",
                Description = "Stored gump entries vs. what GumpStore.Save writes; raw read vs. decode timings.",
                Kind = Kind.Gump,
                Requires = new[] { "gumpart.mul", "gumpartLegacyMUL.uop" },
                OpenIndex = c => new FileIndex(c.Files, () => c.Verdata, "Gumpidx.mul", "Gumpart.mul", "gumpartLegacyMUL.uop", 0x12000, 12, ".tga", -1, true),
                Decode = c =>
                {
                    int count = c.Gumps.GetCount();
                    for (int i = 0; i < count; i++)
                    {
                        c.Gumps.GetGump(i)?.Dispose();
                    }
                },
                Save = (c, dir) => c.Gumps.Save(dir),
                SavedIdx = "Gumpidx.mul",
                SavedMul = "Gumpart.mul",
                UopType = FileType.GumpartLegacyMul,
            };
            yield return new Spec
            {
                Name = "rawcopy-textures",
                Description = "Stored texture entries vs. what TextureStore.Save writes; raw read vs. decode timings.",
                Kind = Kind.Texture,
                Requires = new[] { "texmaps.mul" },
                OpenIndex = c => new FileIndex(c.Files, () => c.Verdata, "Texidx.mul", "Texmaps.mul", 0x4000, 10),
                Decode = c =>
                {
                    int length = c.Textures.GetIdxLength();
                    for (int i = 0; i < length; i++)
                    {
                        c.Textures.GetTexture(i)?.Dispose();
                    }
                },
                Save = (c, dir) => c.Textures.Save(dir),
                SavedIdx = "texidx.mul",
                SavedMul = "texmaps.mul",
            };
            yield return new Spec
            {
                Name = "rawcopy-light",
                Description = "Stored light entries vs. what LightStore.Save writes; raw read vs. decode timings.",
                Kind = Kind.Light,
                Requires = new[] { "light.mul" },
                OpenIndex = c => new FileIndex(c.Files, () => c.Verdata, "lightidx.mul", "light.mul", 100, -1),
                Decode = c =>
                {
                    int count = c.Light.GetCount();
                    for (int i = 0; i < count; i++)
                    {
                        c.Light.GetLight(i)?.Dispose();
                    }
                },
                Save = (c, dir) => c.Light.Save(dir),
                SavedIdx = "lightidx.mul",
                SavedMul = "light.mul",
            };
        }

        /// <summary>
        /// Entries of the store's index, as the store sizes it.
        /// </summary>
        private static int EntryCount(Kind kind, FileIndex index)
        {
            return kind switch
            {
                Kind.Gump => index.IndexLength > 0 ? (int)index.IndexLength : 0x12000,
                Kind.Light => 100,
                _ => (int)(index.IdxLength / 12),
            };
        }

        private static Prepared Prepare(BenchSession session, Spec spec)
        {
            Helpers.RequireAny(session, spec.Requires);

            bool uop;
            using (UltimaClient probe = session.OpenClient(false))
            {
                uop = spec.UopType.HasValue && ClientFileSaver.ClientUsesUop(probe, spec.UopType.Value);
            }

            List<(string Label, long Count)> counts = null;

            return new Prepared(context =>
            {
                UltimaClient rawClient;
                FileIndex index;
                int entries;
                using (context.Untimed())
                {
                    rawClient = session.OpenClient(false);
                    index = spec.OpenIndex(rawClient);
                    entries = EntryCount(spec.Kind, index);
                }

                try
                {
                    EntryReader reader = new EntryReader();
                    long rawBytes = 0;
                    using (context.Stage("rawread"))
                    {
                        for (int i = 0; i < entries; i++)
                        {
                            if (reader.Read(index, i, spec.Kind == Kind.Gump))
                            {
                                rawBytes += reader.Length;
                            }
                        }
                    }

                    context.Add(rawBytes);

                    string simDirectory;
                    using (context.Untimed())
                    {
                        simDirectory = session.NewTempDirectory(spec.Name + "-sim");
                    }

                    using (context.Stage("rawcopy-sim"))
                    {
                        SimulateRawCopy(index, entries, spec, reader, simDirectory);
                    }

                    if (uop)
                    {
                        long storedBytes = 0;
                        using (context.Stage("stored-read"))
                        {
                            for (int i = 0; i < entries; i++)
                            {
                                storedBytes += reader.ReadStored(index, i);
                            }
                        }

                        context.Add(storedBytes);

                        using (context.Stage("passthrough-sim"))
                        {
                            SimulatePassthrough(index, entries, reader, simDirectory);
                        }
                    }

                    using (context.Untimed())
                    {
                        BenchSession.DeleteDirectory(simDirectory);
                    }

                    UltimaClient decodeClient;
                    using (context.Untimed())
                    {
                        decodeClient = session.OpenClient(false);
                    }

                    using (context.Stage("decode"))
                    {
                        spec.Decode(decodeClient);
                    }

                    using (context.Untimed())
                    {
                        decodeClient.Dispose();
                        GC.Collect();
                        GC.WaitForPendingFinalizers();
                    }

                    UltimaClient saveClient;
                    string saveDirectory;
                    using (context.Untimed())
                    {
                        saveClient = session.OpenClient(true);
                        saveDirectory = session.NewTempDirectory(spec.Name + "-save");
                    }

                    string uopDirectory = null;
                    try
                    {
                        using (context.Stage("save"))
                        {
                            spec.Save(saveClient, saveDirectory);
                        }

                        using (context.Untimed())
                        {
                            saveClient.Dispose();
                            saveClient = null;
                            GC.Collect();
                            GC.WaitForPendingFinalizers();
                        }

                        if (uop)
                        {
                            UltimaClient uopClient;
                            using (context.Untimed())
                            {
                                uopClient = session.OpenClient(true);
                                uopDirectory = session.NewTempDirectory(spec.Name + "-uop");
                            }

                            try
                            {
                                using (context.Stage("save-uop"))
                                {
                                    ClientFileSaver.Save(uopClient, spec.UopType.Value, uopDirectory, ContainerFormat.Uop,
                                        path => spec.Save(uopClient, path));
                                }
                            }
                            finally
                            {
                                using (context.Untimed())
                                {
                                    uopClient.Dispose();
                                    GC.Collect();
                                    GC.WaitForPendingFinalizers();
                                }
                            }
                        }

                        if (context.Iteration == 0)
                        {
                            using (context.Untimed())
                            {
                                Analysis analysis = new Analysis(spec.Kind);
                                analysis.Run(index, entries, Path.Combine(saveDirectory, spec.SavedIdx), Path.Combine(saveDirectory, spec.SavedMul));
                                analysis.OriginalFileLength = index.MulPath != null ? new FileInfo(index.MulPath).Length : 0;
                                if (uop)
                                {
                                    analysis.CompareUop(UopFileNames.ClientUopPath(rawClient, spec.UopType.Value),
                                        Path.Combine(uopDirectory, UopFileNames.For(spec.UopType.Value).Uop),
                                        spec.Kind == Kind.Art ? "build/artlegacymul/" : "build/gumpartlegacymul/");
                                }

                                analysis.Print(spec.Name, session.ClientName);
                                counts = analysis.Counts();
                            }
                        }

                        foreach ((string label, long count) in counts)
                        {
                            context.Add(label);
                            context.Add(count);
                        }
                    }
                    finally
                    {
                        using (context.Untimed())
                        {
                            saveClient?.Dispose();
                            BenchSession.DeleteDirectory(saveDirectory);
                            if (uopDirectory != null)
                            {
                                BenchSession.DeleteDirectory(uopDirectory);
                            }
                        }
                    }
                }
                finally
                {
                    using (context.Untimed())
                    {
                        index.Dispose();
                        rawClient.Dispose();
                    }
                }
            });
        }

        /// <summary>
        /// A raw-copy save as the harness imagines it: every present entry's MUL-shaped bytes appended to
        /// a mul through a 1 MB buffer, the idx written once at the end. No dedup.
        /// </summary>
        private static void SimulateRawCopy(FileIndex index, int entries, Spec spec, EntryReader reader, string directory)
        {
            int[] records = new int[entries * 3];
            using (FileStream mul = new FileStream(Path.Combine(directory, spec.SavedMul), FileMode.Create, FileAccess.Write, FileShare.None, _writeBufferSize))
            {
                int position = 0;
                for (int i = 0; i < entries; i++)
                {
                    int record = i * 3;
                    if (!reader.Read(index, i, spec.Kind == Kind.Gump) || reader.Length == 0 || reader.Failed)
                    {
                        records[record] = -1;
                        records[record + 1] = 0;
                        records[record + 2] = -1;
                        continue;
                    }

                    mul.Write(reader.Data, 0, reader.Length);
                    records[record] = position;
                    records[record + 1] = reader.Length;
                    records[record + 2] = reader.Extra;
                    position += reader.Length;
                }
            }

            File.WriteAllBytes(Path.Combine(directory, spec.SavedIdx), MemoryMarshal.AsBytes(records.AsSpan()).ToArray());
        }

        /// <summary>
        /// The stored (compressed) bytes of every entry appended to one file: the data part of a UOP
        /// written by copying untouched entries as stored. The table is left out.
        /// </summary>
        private static void SimulatePassthrough(FileIndex index, int entries, EntryReader reader, string directory)
        {
            using (FileStream file = new FileStream(Path.Combine(directory, "passthrough.bin"), FileMode.Create, FileAccess.Write, FileShare.None, _writeBufferSize))
            {
                for (int i = 0; i < entries; i++)
                {
                    int length = reader.ReadStored(index, i);
                    if (length > 0)
                    {
                        file.Write(reader.Data, 0, length);
                    }
                }
            }
        }

        /// <summary>
        /// Reads an entry of the client the way a MUL save would need it: stored bytes for MUL and stored
        /// UOP entries, the decompressed payload for zlib and Mythic ones (for gumps without the 8-byte
        /// width/height prefix, which goes into <see cref="Extra"/>).
        /// </summary>
        private sealed class EntryReader
        {
            private byte[] _zlib = new byte[1 << 16];
            private byte[] _mythic = new byte[1 << 16];

            public byte[] Data { get; private set; } = new byte[1 << 16];

            public int Length { get; private set; }

            public int Extra { get; private set; }

            public bool Patched { get; private set; }

            public CompressionFlag Flag { get; private set; }

            /// <summary>
            /// The stored length ran past the end of the file; <see cref="Data"/> holds what there is.
            /// </summary>
            public bool Truncated { get; private set; }

            /// <summary>
            /// Decompression failed; the entry has no MUL shape.
            /// </summary>
            public bool Failed { get; private set; }

            /// <summary>
            /// The idx offset, or the UOP data offset.
            /// </summary>
            public long Lookup { get; private set; }

            public bool Read(FileIndex index, int i, bool gumpPrefix)
            {
                Length = 0;
                Extra = 0;
                Patched = false;
                Truncated = false;
                Failed = false;
                Flag = CompressionFlag.None;
                Lookup = -1;

                if (!index.TryRead(i, out FileIndex.EntryBytes bytes))
                {
                    return false;
                }

                using (bytes)
                {
                    Entry6D entry = bytes.Entry;
                    Patched = bytes.Patched;
                    Flag = entry.Flag;
                    Lookup = entry.Lookup;

                    if (entry.Flag < CompressionFlag.Zlib)
                    {
                        ReadOnlySpan<byte> data = bytes.GetAvailableBytes();
                        Truncated = data.Length < bytes.Length;
                        Extra = entry.Extra;
                        Copy(data);
                        return true;
                    }

                    ReadOnlySpan<byte> compressed = bytes.GetAvailableBytes();
                    Grow(ref _zlib, Math.Max(entry.DecompressedLength, 16));
                    if (!UopUtils.TryDecompressInto(compressed, _zlib, out int zlibLength))
                    {
                        Failed = true;
                        return true;
                    }

                    ReadOnlySpan<byte> payload = _zlib.AsSpan(0, zlibLength);
                    if (entry.Flag == CompressionFlag.Mythic)
                    {
                        uint mythicLength = MythicDecompress.PeekDecompressedLength(payload);
                        if (mythicLength > int.MaxValue)
                        {
                            Failed = true;
                            return true;
                        }

                        Grow(ref _mythic, (int)mythicLength);
                        if (!MythicDecompress.TryDecompress(payload, _mythic.AsSpan(0, (int)mythicLength), out _))
                        {
                            Failed = true;
                            return true;
                        }

                        payload = _mythic.AsSpan(0, (int)mythicLength);
                    }

                    if (gumpPrefix)
                    {
                        if (payload.Length < 8)
                        {
                            Failed = true;
                            return true;
                        }

                        int width = BinaryPrimitives.ReadInt32LittleEndian(payload);
                        int height = BinaryPrimitives.ReadInt32LittleEndian(payload[4..]);
                        Extra = (width << 16) | (height & 0xFFFF);
                        payload = payload[8..];
                    }
                    else
                    {
                        Extra = entry.Extra;
                    }

                    Copy(payload);
                    return true;
                }
            }

            /// <summary>
            /// The entry's bytes as stored, compressed or not, into <see cref="Data"/>; their length, 0 when
            /// there is none.
            /// </summary>
            public int ReadStored(FileIndex index, int i)
            {
                Length = 0;
                if (!index.TryRead(i, out FileIndex.EntryBytes bytes))
                {
                    return 0;
                }

                using (bytes)
                {
                    Copy(bytes.GetAvailableBytes());
                    return Length;
                }
            }

            private void Copy(ReadOnlySpan<byte> data)
            {
                byte[] buffer = Data;
                Grow(ref buffer, data.Length);
                Data = buffer;
                data.CopyTo(Data);
                Length = data.Length;
            }

            private static void Grow(ref byte[] buffer, int length)
            {
                if (buffer.Length < length)
                {
                    buffer = new byte[Math.Max(length, buffer.Length * 2)];
                }
            }
        }

        /// <summary>
        /// The idx records and mul of a save in the temp folder.
        /// </summary>
        private sealed class SavedFile : IDisposable
        {
            private readonly int[] _records;
            private readonly SafeFileHandle _mul;

            public SavedFile(string idxPath, string mulPath)
            {
                byte[] idx = File.ReadAllBytes(idxPath);
                _records = MemoryMarshal.Cast<byte, int>(idx.AsSpan(0, idx.Length / 12 * 12)).ToArray();
                _mul = File.OpenHandle(mulPath);
                MulLength = RandomAccess.GetLength(_mul);
            }

            public int Rows => _records.Length / 3;

            public long MulLength { get; }

            public byte[] Data { get; private set; } = new byte[1 << 16];

            public int Length { get; private set; }

            public int Extra { get; private set; }

            public int Lookup { get; private set; }

            /// <summary>
            /// The raw idx record, present or not.
            /// </summary>
            public (int Lookup, int Length, int Extra) Record(int i)
            {
                if (i >= Rows)
                {
                    return (-1, 0, 0);
                }

                return (_records[i * 3], _records[(i * 3) + 1], _records[(i * 3) + 2]);
            }

            public bool Read(int i)
            {
                Length = 0;
                (int lookup, int length, int extra) = Record(i);
                Lookup = lookup;
                Extra = extra;
                if (lookup < 0 || length <= 0)
                {
                    return false;
                }

                if (Data.Length < length)
                {
                    Data = new byte[Math.Max(length, Data.Length * 2)];
                }

                int read = RandomAccess.Read(_mul, Data.AsSpan(0, length), lookup);
                Length = read;
                return true;
            }

            public void Dispose()
            {
                _mul.Dispose();
            }
        }

        private sealed class Bucket
        {
            public long Count;
            public List<int> Examples = new List<int>();

            public void Add(int index)
            {
                Count++;
                if (Examples.Count < _examplesPerClass)
                {
                    Examples.Add(index);
                }
            }
        }

        /// <summary>
        /// How an entry's runs and rows are laid out, enough to name why two encodings of the same pixels
        /// differ.
        /// </summary>
        private struct Layout
        {
            public bool Valid;
            public int Pairs;
            public int UsedEnd;
            public bool SharedRows;
            public bool NonSequential;
            public bool SplitRuns;
            public bool ZeroRuns;
            public bool Overflow;
        }

        private sealed class Analysis
        {
            private readonly Kind _kind;
            private readonly SortedDictionary<string, Bucket> _classes = new SortedDictionary<string, Bucket>(StringComparer.Ordinal);
            private readonly Dictionary<(int Original, int Saved), long> _extraPairs = new Dictionary<(int Original, int Saved), long>();
            private readonly Dictionary<uint, long> _staticHeaders = new Dictionary<uint, long>();
            private readonly Dictionary<CompressionFlag, long> _originalFlags = new Dictionary<CompressionFlag, long>();
            private readonly List<string> _uopLines = new List<string>();
            private readonly Dictionary<string, long> _uopCounts = new Dictionary<string, long>(StringComparer.Ordinal);
            private ushort[] _pixelsA = new ushort[1 << 16];
            private ushort[] _pixelsB = new ushort[1 << 16];

            private long _extraEqual;
            private long _extraDiffer;
            private long _patched;
            private long _truncated;
            private long _rawSum;
            private long _rawUniqueOffsets;
            private long _rawUniqueContent;
            private long _originalSharedRecords;
            private long _savedSharedRecords;
            private long _savedPresent;
            private long _originalPresent;
            private long _savedMulLength;
            private long _savedUniqueContent;
            private int _originalEntries;
            private int _savedRows;
            private readonly List<int> _pixelDiffers = new List<int>();

            public Analysis(Kind kind)
            {
                _kind = kind;
            }

            public long OriginalFileLength { get; set; }

            public List<(string Label, long Count)> Counts()
            {
                List<(string Label, long Count)> list = _classes.Select(p => (p.Key, p.Value.Count)).ToList();
                list.AddRange(_uopCounts.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => ("uop " + p.Key, p.Value)));
                return list;
            }

            public void Run(FileIndex index, int entries, string savedIdx, string savedMul)
            {
                EntryReader reader = new EntryReader();
                Dictionary<long, int> originalOffsets = new Dictionary<long, int>();
                Dictionary<UInt128, int> originalContent = new Dictionary<UInt128, int>();
                Dictionary<int, int> savedOffsets = new Dictionary<int, int>();
                Dictionary<UInt128, int> savedContent = new Dictionary<UInt128, int>();

                using (SavedFile saved = new SavedFile(savedIdx, savedMul))
                {
                    _originalEntries = entries;
                    _savedRows = saved.Rows;
                    _savedMulLength = saved.MulLength;
                    int total = Math.Max(entries, saved.Rows);

                    for (int i = 0; i < total; i++)
                    {
                        bool readOriginal = i < entries && reader.Read(index, i, _kind == Kind.Gump);
                        bool hasOriginal = readOriginal && (reader.Length > 0 || reader.Failed);
                        bool hasSaved = saved.Read(i);
                        if (readOriginal && !hasOriginal && !hasSaved)
                        {
                            Add(i, "original entry with an empty payload (length 0, or a 0x0 gump); save writes no entry");
                            continue;
                        }

                        if (hasOriginal)
                        {
                            _originalPresent++;
                            _originalFlags[reader.Flag] = _originalFlags.GetValueOrDefault(reader.Flag) + 1;
                            if (reader.Patched)
                            {
                                _patched++;
                            }

                            if (reader.Truncated)
                            {
                                _truncated++;
                            }

                            if (!reader.Failed)
                            {
                                _rawSum += reader.Length;
                                if (!reader.Patched && reader.Flag == CompressionFlag.None)
                                {
                                    if (originalOffsets.TryAdd(reader.Lookup, i))
                                    {
                                        _rawUniqueOffsets += reader.Length;
                                    }
                                    else
                                    {
                                        _originalSharedRecords++;
                                    }
                                }
                                else
                                {
                                    _rawUniqueOffsets += reader.Length;
                                }

                                if (originalContent.TryAdd(XxHash128.HashToUInt128(reader.Data.AsSpan(0, reader.Length)), i))
                                {
                                    _rawUniqueContent += reader.Length;
                                }
                            }

                            if (_kind == Kind.Art && i >= 0x4000 && !reader.Failed && reader.Length >= 4)
                            {
                                uint header = BinaryPrimitives.ReadUInt32LittleEndian(reader.Data);
                                _staticHeaders[header] = _staticHeaders.GetValueOrDefault(header) + 1;
                            }
                        }

                        if (hasSaved)
                        {
                            _savedPresent++;
                            if (!savedOffsets.TryAdd(saved.Lookup, i))
                            {
                                _savedSharedRecords++;
                            }
                            else
                            {
                                savedContent.TryAdd(XxHash128.HashToUInt128(saved.Data.AsSpan(0, saved.Length)), i);
                            }
                        }

                        if (!hasOriginal && !hasSaved)
                        {
                            continue;
                        }

                        if (hasOriginal && !hasSaved)
                        {
                            Add(i, "missing in save: " + DescribeDropped(i, reader));
                            continue;
                        }

                        if (!hasOriginal)
                        {
                            Add(i, "missing in original, present in save");
                            continue;
                        }

                        if (reader.Failed)
                        {
                            Add(i, "original undecompressable, present in save");
                            continue;
                        }

                        if (reader.Extra == saved.Extra)
                        {
                            _extraEqual++;
                        }
                        else
                        {
                            _extraDiffer++;
                            (int, int) pair = (reader.Extra, saved.Extra);
                            _extraPairs[pair] = _extraPairs.GetValueOrDefault(pair) + 1;
                        }

                        ReadOnlySpan<byte> a = reader.Data.AsSpan(0, reader.Length);
                        ReadOnlySpan<byte> b = saved.Data.AsSpan(0, saved.Length);
                        if (a.SequenceEqual(b))
                        {
                            Add(i, "identical");
                            continue;
                        }

                        string shape = a.Length == b.Length ? "same length, bytes differ" : "length differs";
                        string cause = Diagnose(i, a, reader.Extra, b, saved.Extra, out bool pixelsEqual);
                        if (!pixelsEqual)
                        {
                            _pixelDiffers.Add(i);
                        }

                        Add(i, $"{shape}: {cause}{(pixelsEqual ? " [pixels equal]" : " [PIXELS DIFFER]")}");
                    }
                }

                _savedUniqueContent = savedContent.Count;
            }

            private void Add(int index, string label)
            {
                if (!_classes.TryGetValue(label, out Bucket bucket))
                {
                    bucket = new Bucket();
                    _classes[label] = bucket;
                }

                bucket.Add(index);
            }

            private string DescribeDropped(int index, EntryReader reader)
            {
                if (reader.Failed)
                {
                    return "original undecompressable";
                }

                ReadOnlySpan<byte> data = reader.Data.AsSpan(0, reader.Length);
                bool decodes = Decode(index, data, reader.Extra, ref _pixelsA, out int width, out int height);
                if (!decodes)
                {
                    return $"{Part(index)}original does not decode";
                }

                return $"{Part(index)}original decodes to {width}x{height}";
            }

            private string Part(int index)
            {
                if (_kind != Kind.Art)
                {
                    return string.Empty;
                }

                return index < 0x4000 ? "land, " : "static, ";
            }

            /// <summary>
            /// Names why <paramref name="a"/> (stored) and <paramref name="b"/> (saved) differ and whether
            /// they decode to the same pixels.
            /// </summary>
            private string Diagnose(int index, ReadOnlySpan<byte> a, int extraA, ReadOnlySpan<byte> b, int extraB, out bool pixelsEqual)
            {
                bool decodedA = Decode(index, a, extraA, ref _pixelsA, out int widthA, out int heightA);
                bool decodedB = Decode(index, b, extraB, ref _pixelsB, out int widthB, out int heightB);
                pixelsEqual = decodedA && decodedB && widthA == widthB && heightA == heightB
                    && _pixelsA.AsSpan(0, widthA * heightA).SequenceEqual(_pixelsB.AsSpan(0, widthB * heightB));

                List<string> flags = new List<string>();
                if (!decodedA)
                {
                    flags.Add("original does not decode");
                }

                if (!decodedB)
                {
                    flags.Add("saved does not decode");
                }

                if (decodedA && decodedB && (widthA != widthB || heightA != heightB))
                {
                    flags.Add($"size {widthA}x{heightA} vs {widthB}x{heightB}");
                }

                switch (_kind)
                {
                    case Kind.Art when index < 0x4000:
                    {
                        if (a.Length > ArtCodec.LandTileBytes && a[..ArtCodec.LandTileBytes].SequenceEqual(b))
                        {
                            flags.Add("trailing bytes past 2024");
                        }
                        else if (OnlyBit15Differs(a, b))
                        {
                            flags.Add("bit 15 set in stored words, cleared by save");
                        }
                        else if (a.Length > ArtCodec.LandTileBytes && OnlyBit15Differs(a[..ArtCodec.LandTileBytes], b))
                        {
                            flags.Add("trailing bytes past 2024 + bit 15 cleared");
                        }

                        return "land: " + Join(flags);
                    }
                    case Kind.Art:
                    {
                        if (a.Length >= 4 && b.Length >= 4 && !a[..4].SequenceEqual(b[..4]))
                        {
                            flags.Add("header dword");
                        }

                        if (a.Length >= 4 && b.Length >= 4 && a.Length == b.Length && a[4..].SequenceEqual(b[4..]))
                        {
                            return "static: " + Join(flags) + " only";
                        }

                        Layout layoutA = StaticLayout(a);
                        Layout layoutB = StaticLayout(b);
                        AddLayoutFlags(flags, a.Length, layoutA, layoutB);
                        return "static: " + Join(flags);
                    }
                    case Kind.Gump:
                    {
                        if (decodedA)
                        {
                            Layout layoutA = GumpLayout(a, widthA, heightA);
                            Layout layoutB = decodedB ? GumpLayout(b, widthB, heightB) : default;
                            AddLayoutFlags(flags, a.Length, layoutA, layoutB);
                        }

                        return "gump: " + Join(flags);
                    }
                    case Kind.Texture:
                    {
                        if (extraA != extraB)
                        {
                            flags.Add($"size flag {extraA} vs {extraB}");
                        }

                        if (a.Length > b.Length && a[..b.Length].SequenceEqual(b))
                        {
                            flags.Add("trailing bytes dropped");
                        }

                        return "texture: " + Join(flags);
                    }
                    default:
                    {
                        if (a.Length > b.Length && a[..b.Length].SequenceEqual(b))
                        {
                            flags.Add("trailing bytes dropped");
                        }
                        else if (a.Length == b.Length)
                        {
                            flags.Add(ValueChanges(a, b));
                        }

                        return "light: " + Join(flags);
                    }
                }
            }

            private static void AddLayoutFlags(List<string> flags, int length, Layout a, Layout b)
            {
                if (!a.Valid)
                {
                    flags.Add("original layout unparsable");
                    return;
                }

                if (a.UsedEnd < length)
                {
                    flags.Add("unreferenced trailing bytes");
                }

                if (a.SharedRows)
                {
                    flags.Add("rows share data");
                }
                else if (a.NonSequential)
                {
                    flags.Add("row data out of order or gapped");
                }

                if (a.SplitRuns)
                {
                    flags.Add("runs split where the encoder merges");
                }

                if (a.ZeroRuns)
                {
                    flags.Add("zero-length runs");
                }

                if (a.Overflow)
                {
                    flags.Add("runs overflow the row");
                }

                if (b.Valid && a.Pairs != b.Pairs && !a.SplitRuns && !a.ZeroRuns && !a.Overflow)
                {
                    flags.Add($"run count {a.Pairs} vs {b.Pairs}");
                }
            }

            private static string Join(List<string> flags)
            {
                return flags.Count == 0 ? "other" : string.Join(" + ", flags);
            }

            private static bool OnlyBit15Differs(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
            {
                if (a.Length != b.Length || (a.Length & 1) != 0)
                {
                    return false;
                }

                ReadOnlySpan<ushort> wa = MemoryMarshal.Cast<byte, ushort>(a);
                ReadOnlySpan<ushort> wb = MemoryMarshal.Cast<byte, ushort>(b);
                for (int i = 0; i < wa.Length; i++)
                {
                    if (((wa[i] ^ wb[i]) & 0x7FFF) != 0)
                    {
                        return false;
                    }
                }

                return true;
            }

            /// <summary>
            /// For light: which stored values the save rewrote, as "a->b" pairs (first few).
            /// </summary>
            private static string ValueChanges(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
            {
                SortedSet<string> pairs = new SortedSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < a.Length; i++)
                {
                    if (a[i] != b[i])
                    {
                        pairs.Add(string.Create(CultureInfo.InvariantCulture, $"{(sbyte)a[i]}->{(sbyte)b[i]}"));
                    }
                }

                return "values " + string.Join(",", pairs.Take(6)) + (pairs.Count > 6 ? ",..." : string.Empty);
            }

            /// <summary>
            /// Decodes an entry as the store would: pixels into <paramref name="pixels"/>, row-major.
            /// </summary>
            private unsafe bool Decode(int index, ReadOnlySpan<byte> data, int extra, ref ushort[] pixels, out int width, out int height)
            {
                width = height = 0;
                switch (_kind)
                {
                    case Kind.Art when index < 0x4000:
                    {
                        if (data.Length < ArtCodec.LandTileBytes)
                        {
                            return false;
                        }

                        width = height = 44;
                        Span<ushort> dest = pixels.AsSpan(0, 44 * 44);
                        dest.Clear();
                        ReadOnlySpan<ushort> words = MemoryMarshal.Cast<byte, ushort>(data);
                        int w = 0;
                        int xOffset = 21;
                        int xRun = 2;
                        for (int y = 0; y < 22; ++y, --xOffset, xRun += 2)
                        {
                            for (int x = 0; x < xRun; x++)
                            {
                                dest[(y * 44) + xOffset + x] = (ushort)(words[w++] | 0x8000);
                            }
                        }

                        xOffset = 0;
                        xRun = 44;
                        for (int y = 22; y < 44; ++y, ++xOffset, xRun -= 2)
                        {
                            for (int x = 0; x < xRun; x++)
                            {
                                dest[(y * 44) + xOffset + x] = (ushort)(words[w++] | 0x8000);
                            }
                        }

                        return true;
                    }
                    case Kind.Art:
                    {
                        if (!ArtCodec.TryReadStaticSize(data, out width, out height))
                        {
                            return false;
                        }

                        EnsurePixels(ref pixels, width * height);
                        pixels.AsSpan(0, width * height).Clear();
                        fixed (ushort* dest = pixels)
                        {
                            return ArtCodec.DecodeStatic(data, dest, width, height, width);
                        }
                    }
                    case Kind.Gump:
                    {
                        width = (extra >> 16) & 0xFFFF;
                        height = extra & 0xFFFF;
                        if (width <= 0 || height <= 0)
                        {
                            return false;
                        }

                        EnsurePixels(ref pixels, width * height);
                        pixels.AsSpan(0, width * height).Clear();
                        fixed (ushort* dest = pixels)
                        {
                            return GumpCodec.DecodeRle(data, dest, width, height, width);
                        }
                    }
                    case Kind.Texture:
                    {
                        int size = extra == 0 ? 64 : 128;
                        if (data.Length < size * size * 2)
                        {
                            return false;
                        }

                        width = height = size;
                        EnsurePixels(ref pixels, size * size);
                        ReadOnlySpan<ushort> words = MemoryMarshal.Cast<byte, ushort>(data);
                        for (int i = 0; i < size * size; i++)
                        {
                            pixels[i] = (ushort)(words[i] ^ 0x8000);
                        }

                        return true;
                    }
                    default:
                    {
                        width = extra & 0xFFFF;
                        height = (extra >> 16) & 0xFFFF;
                        if (width <= 0 || height <= 0)
                        {
                            return false;
                        }

                        EnsurePixels(ref pixels, width * height);
                        for (int i = 0; i < width * height; i++)
                        {
                            int value = i < data.Length ? (sbyte)data[i] : 0;
                            pixels[i] = (ushort)(((0x1f + value) << 10) + ((0x1F + value) << 5) + (0x1F + value));
                        }

                        return true;
                    }
                }
            }

            private static void EnsurePixels(ref ushort[] pixels, int count)
            {
                if (pixels.Length < count)
                {
                    pixels = new ushort[Math.Max(count, pixels.Length * 2)];
                }
            }

            /// <summary>
            /// Static art: header dword, width, height, a row table of word offsets into the data, then
            /// per row (skip, run, colors...) ended by (0, 0).
            /// </summary>
            private static Layout StaticLayout(ReadOnlySpan<byte> data)
            {
                Layout layout = default;
                if (!ArtCodec.TryReadStaticSize(data, out int width, out int height))
                {
                    return layout;
                }

                ReadOnlySpan<ushort> dat = MemoryMarshal.Cast<byte, ushort>(data);
                int start = 4 + height;
                if (dat.Length < start)
                {
                    return layout;
                }

                HashSet<int> offsets = new HashSet<int>();
                int expected = 0;
                int usedEnd = start;
                for (int y = 0; y < height; ++y)
                {
                    int offset = dat[4 + y];
                    if (!offsets.Add(offset))
                    {
                        layout.SharedRows = true;
                    }

                    if (offset != expected)
                    {
                        layout.NonSequential = true;
                    }

                    int count = start + offset;
                    int x = 0;
                    bool first = true;
                    while (true)
                    {
                        if (count + 1 >= dat.Length)
                        {
                            return layout;
                        }

                        int xOffset = dat[count];
                        int xRun = dat[count + 1];
                        count += 2;
                        if (xOffset + xRun == 0)
                        {
                            break;
                        }

                        if (xOffset > width - x || xRun > width - x - xOffset)
                        {
                            layout.Overflow = true;
                            break;
                        }

                        if (xRun == 0)
                        {
                            layout.ZeroRuns = true;
                        }
                        else if (xOffset == 0 && !first)
                        {
                            layout.SplitRuns = true;
                        }

                        first = false;
                        layout.Pairs++;
                        count += xRun;
                        x += xOffset + xRun;
                    }

                    expected = count - start;
                    usedEnd = Math.Max(usedEnd, count);
                }

                layout.UsedEnd = usedEnd * 2;
                layout.Valid = true;
                return layout;
            }

            /// <summary>
            /// Gumps: a row table of dword offsets from the entry start, then per row (color, run) pairs
            /// covering the row width.
            /// </summary>
            private static Layout GumpLayout(ReadOnlySpan<byte> data, int width, int height)
            {
                Layout layout = default;
                ReadOnlySpan<int> lookup = MemoryMarshal.Cast<byte, int>(data);
                ReadOnlySpan<ushort> dat = MemoryMarshal.Cast<byte, ushort>(data);
                if (lookup.Length < height)
                {
                    return layout;
                }

                HashSet<int> offsets = new HashSet<int>();
                int expected = height;
                int usedEnd = height * 2;
                for (int y = 0; y < height; ++y)
                {
                    int offset = lookup[y];
                    if (!offsets.Add(offset))
                    {
                        layout.SharedRows = true;
                    }

                    if (offset != expected)
                    {
                        layout.NonSequential = true;
                    }

                    long start = (long)offset * 2;
                    if (start < 0 || start >= dat.Length)
                    {
                        return layout;
                    }

                    int count = (int)start;
                    int x = 0;
                    int previousColor = -1;
                    while (x < width)
                    {
                        if (count + 1 >= dat.Length)
                        {
                            return layout;
                        }

                        ushort color = dat[count];
                        int run = dat[count + 1];
                        count += 2;
                        layout.Pairs++;
                        if (run == 0)
                        {
                            layout.ZeroRuns = true;
                        }
                        else if (color == previousColor)
                        {
                            layout.SplitRuns = true;
                        }

                        if (run > width - x)
                        {
                            layout.Overflow = true;
                        }

                        previousColor = color;
                        x += run;
                    }

                    expected = count / 2;
                    usedEnd = Math.Max(usedEnd, count);
                }

                layout.UsedEnd = usedEnd * 2;
                layout.Valid = true;
                return layout;
            }

            /// <summary>
            /// Compares the stored entries of the client's UOP with those of the UOP today's save packs,
            /// matched by name hash.
            /// </summary>
            public void CompareUop(string clientUop, string savedUop, string namePrefix)
            {
                Dictionary<ulong, int> ids = new UopNameHasher(namePrefix, 8, ".tga").HashIds(0x20000);
                List<string> onlyInClient = new List<string>();
                Dictionary<ulong, UopTableEntry> savedEntries = ReadTable(savedUop);
                Dictionary<ulong, UopTableEntry> clientEntries = ReadTable(clientUop);
                Dictionary<short, long> clientFlags = new Dictionary<short, long>();
                Dictionary<short, long> savedFlags = new Dictionary<short, long>();
                foreach (UopTableEntry entry in clientEntries.Values)
                {
                    clientFlags[entry.Flag] = clientFlags.GetValueOrDefault(entry.Flag) + 1;
                }

                foreach (UopTableEntry entry in savedEntries.Values)
                {
                    savedFlags[entry.Flag] = savedFlags.GetValueOrDefault(entry.Flag) + 1;
                }

                byte[] a = new byte[1 << 16];
                byte[] b = new byte[1 << 16];
                long clientBytes = 0;
                long savedBytes = 0;
                using (SafeFileHandle clientHandle = File.OpenHandle(clientUop))
                using (SafeFileHandle savedHandle = File.OpenHandle(savedUop))
                {
                    foreach ((ulong hash, UopTableEntry entry) in clientEntries)
                    {
                        clientBytes += entry.CompressedLength;
                        if (!savedEntries.TryGetValue(hash, out UopTableEntry other))
                        {
                            CountUop("only in client");
                            if (onlyInClient.Count < 12)
                            {
                                onlyInClient.Add(string.Create(CultureInfo.InvariantCulture,
                                    $"{(ids.TryGetValue(hash, out int id) ? "0x" + id.ToString("X", CultureInfo.InvariantCulture) : "unnamed")}({entry.DecompressedLength}b)"));
                            }

                            continue;
                        }

                        if (entry.Flag != other.Flag)
                        {
                            CountUop($"flag differs ({entry.Flag} vs {other.Flag})");
                            continue;
                        }

                        if (entry.CompressedLength != other.CompressedLength)
                        {
                            CountUop($"same flag {entry.Flag}, stored length differs");
                            continue;
                        }

                        if (a.Length < entry.CompressedLength)
                        {
                            a = new byte[entry.CompressedLength * 2];
                            b = new byte[entry.CompressedLength * 2];
                        }

                        Span<byte> spanA = a.AsSpan(0, entry.CompressedLength);
                        Span<byte> spanB = b.AsSpan(0, entry.CompressedLength);
                        RandomAccess.Read(clientHandle, spanA, entry.Offset + entry.HeaderLength);
                        RandomAccess.Read(savedHandle, spanB, other.Offset + other.HeaderLength);
                        CountUop(spanA.SequenceEqual(spanB)
                            ? $"same flag {entry.Flag}, stored bytes identical"
                            : $"same flag {entry.Flag}, same length, stored bytes differ");
                    }

                    foreach ((ulong hash, UopTableEntry entry) in savedEntries)
                    {
                        savedBytes += entry.CompressedLength;
                        if (!clientEntries.ContainsKey(hash))
                        {
                            CountUop("only in save");
                        }
                    }
                }

                _uopLines.Add(string.Create(CultureInfo.InvariantCulture,
                    $"UOP {Path.GetFileName(clientUop)}: client {clientEntries.Count} entries, {clientBytes} stored bytes, file {new FileInfo(clientUop).Length}; save {savedEntries.Count} entries, {savedBytes} stored bytes, file {new FileInfo(savedUop).Length}"));
                _uopLines.Add("  flags client: " + FormatFlags(clientFlags) + "; save: " + FormatFlags(savedFlags));
                if (onlyInClient.Count > 0)
                {
                    _uopLines.Add("  only in client, e.g.: " + string.Join(" ", onlyInClient));
                }
            }

            private void CountUop(string label)
            {
                _uopCounts[label] = _uopCounts.GetValueOrDefault(label) + 1;
            }

            private static string FormatFlags(Dictionary<short, long> flags)
            {
                return string.Join(", ", flags.OrderBy(p => p.Key).Select(p => $"{(CompressionFlag)p.Key}={p.Value}"));
            }

            private static Dictionary<ulong, UopTableEntry> ReadTable(string path)
            {
                Dictionary<ulong, UopTableEntry> entries = new Dictionary<ulong, UopTableEntry>();
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    UopTableReader reader = new UopTableReader(stream);
                    try
                    {
                        if (!reader.ReadHeader())
                        {
                            throw new InvalidDataException($"{path} is not a UOP");
                        }

                        while (reader.MoveNext(out UopTableEntry entry))
                        {
                            if (entry.Offset != 0)
                            {
                                entries[entry.Hash] = entry;
                            }
                        }
                    }
                    finally
                    {
                        reader.Dispose();
                    }
                }

                return entries;
            }

            public void Print(string name, string client)
            {
                CultureInfo c = CultureInfo.InvariantCulture;
                Console.Error.WriteLine($"=== {name} on {client} ===");
                Console.Error.WriteLine(string.Create(c, $"  entries: original index {_originalEntries}, saved idx rows {_savedRows}; present: original {_originalPresent}, saved {_savedPresent}; verdata-patched {_patched}; stored past file end {_truncated}"));
                Console.Error.WriteLine("  original compression: " + string.Join(", ", _originalFlags.OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}")));
                foreach ((string label, Bucket bucket) in _classes)
                {
                    string examples = string.Join(" ", bucket.Examples.Select(i => "0x" + i.ToString("X", c)));
                    Console.Error.WriteLine(string.Create(c, $"  {bucket.Count,7}  {label}  e.g. {examples}"));
                }

                if (_pixelDiffers.Count > 0)
                {
                    Console.Error.WriteLine(string.Create(c, $"  PIXELS DIFFER at {_pixelDiffers.Count} entries: ") + string.Join(" ", _pixelDiffers.Take(40).Select(i => "0x" + i.ToString("X", c))));
                }

                Console.Error.WriteLine(string.Create(c, $"  extra: equal {_extraEqual}, differ {_extraDiffer}; top (original -> saved): ")
                    + string.Join(", ", _extraPairs.OrderByDescending(p => p.Value).Take(6).Select(p => string.Create(c, $"0x{p.Key.Original:X8}->0x{p.Key.Saved:X8} x{p.Value}"))));
                if (_staticHeaders.Count > 0)
                {
                    Console.Error.WriteLine("  static header dwords (original): " + string.Join(", ", _staticHeaders.OrderByDescending(p => p.Value).Take(6).Select(p => string.Create(c, $"{p.Key} x{p.Value}"))));
                }

                Console.Error.WriteLine(string.Create(c, $"  shared offsets: original {_originalSharedRecords} records point at an earlier record's offset; save {_savedSharedRecords}"));
                Console.Error.WriteLine(string.Create(c, $"  sizes: original file {OriginalFileLength}; today's saved mul {_savedMulLength} ({_savedUniqueContent} distinct blobs)"));
                Console.Error.WriteLine(string.Create(c, $"         raw copy: no dedup {_rawSum}, keeping original shared offsets {_rawUniqueOffsets}, dedup by stored-byte hash {_rawUniqueContent}"));
                foreach (string line in _uopLines)
                {
                    Console.Error.WriteLine("  " + line);
                }

                foreach ((string label, long count) in _uopCounts.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    Console.Error.WriteLine(string.Create(c, $"  {count,7}  uop: {label}"));
                }
            }
        }
    }
}
