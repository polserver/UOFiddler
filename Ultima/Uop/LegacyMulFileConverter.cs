using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Ultima.IO;
using Ultima.Maps;

namespace Ultima.Uop
{
    public class LegacyMulFileConverter
    {
        private readonly ILogger _logger;

        /// <summary>
        /// A converter that reports skipped entries and sidecar problems to <paramref name="logger"/>.
        /// </summary>
        public LegacyMulFileConverter(ILogger logger)
        {
            ArgumentNullException.ThrowIfNull(logger);

            _logger = logger;
        }

        /// <summary>
        /// One row of a block's entry table, as read back when unpacking. The pack direction hands
        /// its rows to <see cref="UopContainerWriter"/> instead.
        /// </summary>
        private struct TableEntry
        {
            public long Offset;
            public int HeaderLength;
            public int Size;
            public int DecompressedSize;
            public ulong Identifier;
            public uint Hash;
            public short CompressionFlag;
            public bool Compressed;
        }

        private struct IdxEntry
        {
            public int Id;
            public int Offset;
            public int Size;
            public int Extra;
        }

        //
        // IO shortcuts
        //
        private static FileStream OpenInput(string path)
        {
            return path == null
                       ? null
                       : new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        }

        /// <summary>
        /// Up to <paramref name="count"/> bytes from the stream's position, as <see cref="BinaryReader.ReadBytes"/>
        /// reads them: fewer at the end of the file, and a negative count throws
        /// <see cref="ArgumentOutOfRangeException"/>.
        /// </summary>
        private static byte[] ReadBytesUpTo(Stream stream, int count)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count);

            long available = Math.Max(0, stream.Length - stream.Position);
            byte[] data = new byte[Math.Min(count, available)];
            stream.ReadExactly(data);
            return data;
        }

        private static BinaryWriter OpenOutput(string path)
        {
            return string.IsNullOrWhiteSpace(path)
                       ? null
                       : new BinaryWriter(new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None));
        }

        /// <summary>
        /// What one <see cref="ToUop"/> call dropped or narrowed, logged when it finishes.
        /// </summary>
        private sealed class PackCounters
        {
            /// <summary>Tiles whose multi.mul flags/extra carry bits the uop visibility word cannot represent.</summary>
            public int UnrepresentableMultiFlagTiles;

            /// <summary>Idx rows dropped because they carry no data.</summary>
            public int EmptyIdxEntriesSkipped;

            /// <summary>Idx rows dropped because they point outside the mul.</summary>
            public int OutOfRangeIdxEntriesSkipped;
        }

        /// <summary>
        /// Identifier for "build/multicollection/housing.bin" inside MultiCollection.uop
        /// (0x126D1E99DDEDEE0A).
        /// </summary>
        private static readonly ulong _housingBinIdentifier = UopUtils.HashFileName(_housingBinEntryName);

        private const string _housingBinEntryName = "build/multicollection/housing.bin";

        /// <summary>
        /// Bytes of map terrain per map*LegacyMUL.uop entry: 4096 blocks of 196 bytes. Every shipped map
        /// UOP uses it, so a facet's last entry runs past the end of the mul by up to one chunk.
        /// </summary>
        private const int _mapChunkSize = 0xC4000;

        // A UOP file header: magic, version, signature, first table offset (int64), table size, file count.
        private const int _uopHeaderSize = 28;

        // A table header: entry count, then the next table's offset (int64).
        private const int _uopTableHeaderSize = 12;

        // A table entry: offset (int64), header length, size, decompressed size, hash (uint64), Adler32, flag (int16).
        private const int _uopTableEntrySize = 34;

        // Sentinel Id used to mark a synthetic entry that should be written from housing.bin.
        private const int _housingBinSentinelId = -1;

        /// <summary>
        /// zlib level used for MultiCollection.uop entries, chosen to land as close as possible to the
        /// size the client's own packer produced.
        /// </summary>
        /// <remarks>
        /// The shipped file's 872 entries total 522 746 compressed bytes. .NET does not use stock zlib
        /// (it ships zlib-ng), so its level mapping is not monotonic and does not reproduce stock zlib
        /// byte for byte. Re-compressing those payloads through this runtime measures:
        /// level 6 / <see cref="CompressionLevel.Optimal"/> 546 505 (+4.5%), level 9 /
        /// <see cref="CompressionLevel.SmallestSize"/> 538 500 (+3.0%), level 8 525 894 (+0.6%),
        /// and level 7 523 601 (+0.2%) - the closest available. Any level produces a valid file; this
        /// only affects size, so it is safe to revisit if a future runtime shifts the mapping.
        /// </remarks>
        private const int _multiCollectionZlibLevel = 7;

        //
        // MUL -> UOP
        //
        public void ToUop(string inFile, string inFileIdx, string outFile, FileType type, int typeIndex, CompressionFlag compressionFlag = CompressionFlag.None, string housingBinFile = "", IProgress<int> progress = null, string componentsFile = "")
        {
            if (type == FileType.MultiCollection)
            {
                if (compressionFlag == CompressionFlag.Mythic)
                {
                    throw new ArgumentException(
                        "MultiCollection.uop does not support Mythic compression - the client only accepts stored (0) or zlib (1). Use Zlib.",
                        nameof(compressionFlag));
                }

                if (string.IsNullOrWhiteSpace(housingBinFile) || !File.Exists(housingBinFile))
                {
                    throw new FileNotFoundException(
                        "MultiCollection.uop must contain build/multicollection/housing.bin (the custom housing piece catalog). " +
                        "Extract it from the original UOP first and pass it to the packer.",
                        string.IsNullOrWhiteSpace(housingBinFile) ? "housing.bin" : housingBinFile);
                }
            }

            MultiComponentSidecar.Table componentTable = type == FileType.MultiCollection
                ? MultiComponentSidecar.Load(MultiComponentSidecar.ResolvePath(inFile, componentsFile))
                : null;

            if (type == FileType.MultiCollection && componentTable == null)
            {
                // Not fatal - a shard may have no component ids. The UI confirms first; this covers other callers.
                _logger.LogWarning(
                    "No multi component sidecar at {Path} - every tile in {OutFile} will be written with zero " +
                    "component ids, so boats lose their tiller man, hatch and planks and customisable houses lose their doors.",
                    MultiComponentSidecar.ResolvePath(inFile, componentsFile), outFile);
            }

            var counters = new PackCounters();

            try
            {
                WriteUop(inFile, inFileIdx, outFile, type, typeIndex, compressionFlag, housingBinFile, progress, componentTable, counters);
            }
            catch
            {
                // Never leave a half written UOP behind - it would look like a usable file.
                TryDelete(outFile);
                throw;
            }

            ReportComponentSidecarProblems(componentTable);

            if (counters.EmptyIdxEntriesSkipped > 0)
            {
                _logger.LogWarning(
                    "{Count} rows in {IdxFile} have a valid offset but a zero length. A zero byte entry is not a "
                    + "usable asset, so those ids were left out of {OutFile} - unpacking it writes them back as the "
                    + "-1 unused sentinel the client itself uses.",
                    counters.EmptyIdxEntriesSkipped, inFileIdx, outFile);
            }

            if (counters.OutOfRangeIdxEntriesSkipped > 0)
            {
                _logger.LogWarning(
                    "{Count} rows in {IdxFile} point past the end of {InFile}. Those ids were left out of {OutFile} "
                    + "rather than packed from truncated data.",
                    counters.OutOfRangeIdxEntriesSkipped, inFileIdx, inFile, outFile);
            }

            if (counters.UnrepresentableMultiFlagTiles > 0)
            {
                _logger.LogWarning(
                    "{Count} tiles in {InFile} carry multi.mul flag or extra bits outside the 0/1 range EA uses. " +
                    "MultiCollection.uop stores a single 16 bit visibility word, so only the visible and 0x0100 bits " +
                    "survive and the remaining bits were dropped.",
                    counters.UnrepresentableMultiFlagTiles, inFile);
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (IOException)
            {
                // Nothing useful to do; the original failure is the one that matters.
            }
            catch (UnauthorizedAccessException)
            {
                // As above.
            }
        }

        private static void WriteUop(string inFile, string inFileIdx, string outFile, FileType type, int typeIndex, CompressionFlag compressionFlag, string housingBinFile, IProgress<int> progress, MultiComponentSidecar.Table componentTable, PackCounters counters)
        {
            /*
             * The shipped client files come in two shapes, and which shape a type uses depends on the client
             * build rather than on the type alone. Measured over ten installs from 6.0.1.10 to the current
             * live client:
             *
             *   version 4, 100 entries per block, first block right behind the 0x28 byte header, every entry
             *   prefixed by a 12 byte header - MultiCollection and tileart in every build that has them,
             *   sound from 7.0.65.4 on, gumpart from 7.0.114.4 on.
             *
             *   version 5, 1000 entries per block, a large gap before the first block, entry headers of
             *   135..137 bytes whose last 128 bytes are high entropy (a signature block we cannot reproduce)
             *   - art and maps in every build, and sound/gumpart in the older ones.
             *
             * We target the newest client's shape. The declared block capacity has to agree with the blocks
             * actually written.
             */
            bool version4Layout = LayoutFor(type) == UopLayout.Version4;

            // Stamped once per file, not per entry, so a repack of the same input is byte identical. The
            // shipped files vary it per entry (a build machine timestamp), but nothing reads it back.
            long entryHeaderTimestamp = DateTime.UtcNow.ToFileTimeUtc();

            using (FileStream mulStream = OpenInput(inFile))
            using (FileStream idxStream = OpenInput(inFileIdx))
            using (BinaryWriter writer = OpenOutput(outFile))
            {
                List<IdxEntry> idxEntries;

                if (type == FileType.MapLegacyMul)
                {
                    // No IDX file, just group the data into _mapChunkSize long chunks
                    int length = (int)mulStream.Length;
                    idxEntries = new List<IdxEntry>((int)Math.Ceiling((double)length / _mapChunkSize));

                    int position = 0;
                    int id = 0;

                    while (position < length)
                    {
                        IdxEntry e = new IdxEntry
                        {
                            Id = id++,
                            Offset = position,
                            Size = _mapChunkSize,
                            Extra = 0
                        };

                        idxEntries.Add(e);

                        position += _mapChunkSize;
                    }
                }
                else
                {
                    int idxEntryCount = (int)(idxStream.Length / 12);
                    idxEntries = new List<IdxEntry>(idxEntryCount);

                    long mulLength = mulStream.Length;

                    byte[] idxData = ReadBytesUpTo(idxStream, idxEntryCount * 12);
                    SpanReader idxReader = new SpanReader(idxData);

                    for (int i = 0; i < idxEntryCount; ++i)
                    {
                        int offset = idxReader.ReadInt32();
                        int size = idxReader.ReadInt32();
                        int extra = idxReader.ReadInt32();

                        // A negative offset is the unused id marker, and what FromUop writes back for an unused id.
                        if (offset < 0)
                        {
                            continue;
                        }

                        // Some patched muls mark unused ids with a zero length instead. A zero byte asset is not a
                        // thing, so drop those rows rather than pack empty uop entries; unpacking restores the -1.
                        if (size <= 0)
                        {
                            ++counters.EmptyIdxEntriesSkipped;
                            continue;
                        }

                        // ReadBytesUpTo returns a short array at EOF instead of throwing, so a row that
                        // points past the end of the mul would otherwise be packed from truncated data.
                        if (offset >= mulLength || (long)offset + size > mulLength)
                        {
                            ++counters.OutOfRangeIdxEntriesSkipped;
                            continue;
                        }

                        IdxEntry e = new IdxEntry
                        {
                            Id = i,
                            Offset = offset,
                            Size = size,
                            Extra = extra
                        };

                        idxEntries.Add(e);
                    }
                }

                if (type == FileType.MultiCollection && !string.IsNullOrWhiteSpace(housingBinFile) && File.Exists(housingBinFile))
                {
                    idxEntries.Add(new IdxEntry
                    {
                        Id = _housingBinSentinelId,
                        Offset = 0,
                        Size = 0,
                        Extra = 0
                    });
                }

                UopNameHasher names = GetNameHashers(type, typeIndex, out _, out _);

                // Every version 4 entry gets the same header, since the timestamp is stamped once per file.
                byte[] entryHeader = version4Layout ? BuildEntryHeader(entryHeaderTimestamp) : null;

                int totalEntries = idxEntries.Count;
                int lastReportedPct = -1;
                progress?.Report(0);

                /*
                 * Entries are packed in batches: read in order on this thread, transformed and compressed in
                 * parallel, then written in order, so the file is the same as packing them one at a time. A
                 * batch is bounded in entries and in input bytes to keep memory flat. A failure surfaces as the
                 * exception of the first entry that failed, as it would when packing one at a time.
                 */
                byte[][] inputs = new byte[_packBatchEntries][];
                byte[][] payloads = new byte[_packBatchEntries][];
                int[] decompressedSizes = new int[_packBatchEntries];
                ulong[] identifiers = new ulong[_packBatchEntries];
                Exception[] errors = new Exception[_packBatchEntries];

                using (var container = new UopContainerWriter(writer.BaseStream,
                           version4Layout ? UopLayout.Version4 : UopLayout.Version5, idxEntries.Count, true))
                {
                    int batchStart = 0;
                    while (batchStart < idxEntries.Count)
                    {
                        int count = 0;
                        long batchBytes = 0;
                        Exception readError = null;

                        while (batchStart + count < idxEntries.Count && count < _packBatchEntries && batchBytes < _packBatchBytes)
                        {
                            try
                            {
                                IdxEntry entry = idxEntries[batchStart + count];
                                inputs[count] = ReadPackInput(entry, type, mulStream, housingBinFile, names, componentTable, counters, out identifiers[count]);
                                batchBytes += inputs[count].Length;
                                ++count;
                            }
                            catch (Exception ex)
                            {
                                // Entries before it still pack, so their own failures come first.
                                readError = ex;
                                break;
                            }
                        }

                        int batchFirst = batchStart;
                        Parallel.For(0, count, k =>
                        {
                            try
                            {
                                payloads[k] = BuildPackPayload(idxEntries[batchFirst + k], type, inputs[k], compressionFlag, out decompressedSizes[k]);
                            }
                            catch (Exception ex)
                            {
                                errors[k] = ex;
                            }
                        });

                        for (int k = 0; k < count; ++k)
                        {
                            if (errors[k] != null)
                            {
                                ExceptionDispatchInfo.Throw(errors[k]);
                            }
                        }

                        if (readError != null)
                        {
                            ExceptionDispatchInfo.Throw(readError);
                        }

                        for (int k = 0; k < count; ++k)
                        {
                            container.WriteEntry(identifiers[k], payloads[k], decompressedSizes[k],
                                (short)compressionFlag, entryHeader ?? ReadOnlySpan<byte>.Empty);

                            int j = batchStart + k;
                            if (totalEntries > 0)
                            {
                                int pct = (j + 1) * 100 / totalEntries;
                                if (pct != lastReportedPct)
                                {
                                    lastReportedPct = pct;
                                    progress?.Report(pct);
                                }
                            }
                        }

                        Array.Clear(inputs, 0, count);
                        Array.Clear(payloads, 0, count);

                        batchStart += count;
                    }

                    container.Complete();
                }
            }
        }

        /// <summary>
        /// The container shape <see cref="ToUop"/> writes for <paramref name="type"/>: version 4 for gumpart,
        /// sound and MultiCollection, version 5 for art and maps (see <see cref="WriteUop"/>).
        /// </summary>
        internal static UopLayout LayoutFor(FileType type)
        {
            return type == FileType.GumpartLegacyMul
                   || type == FileType.SoundLegacyMul
                   || type == FileType.MultiCollection
                ? UopLayout.Version4
                : UopLayout.Version5;
        }

        /// <summary>
        /// The entry names <see cref="ToUop"/> writes for <paramref name="type"/>.
        /// </summary>
        internal static UopNameHasher EntryNames(FileType type, int typeIndex)
        {
            return GetNameHashers(type, typeIndex, out _, out _);
        }

        /// <summary>
        /// The payload <see cref="ToUop"/> packs for one gumpart.mul entry of <paramref name="width"/> by
        /// <paramref name="height"/> with these RLE bytes, and its decompressed size.
        /// </summary>
        internal static byte[] BuildGumpPayload(int id, byte[] data, int width, int height, CompressionFlag compressionFlag,
            out int decompressedSize)
        {
            IdxEntry entry = new IdxEntry
            {
                Id = id,
                Offset = 0,
                Size = data.Length,
                Extra = (width << 16) + height
            };

            return BuildPackPayload(entry, FileType.GumpartLegacyMul, data, compressionFlag, out decompressedSize);
        }

        /// <summary>Most entries <see cref="WriteUop"/> transforms and compresses in parallel at a time.</summary>
        private const int _packBatchEntries = 512;

        /// <summary>
        /// Input bytes after which a pack batch closes early, so batches of large entries (a map chunk is
        /// 784 KB) do not hold hundreds of megabytes.
        /// </summary>
        private const long _packBatchBytes = 64L * 1024 * 1024;

        /// <summary>
        /// Reads what one entry packs from and names it. Runs on the packing thread in entry order: it reads
        /// the mul stream, and a multi's component lookup and counters are not thread safe.
        /// </summary>
        private static byte[] ReadPackInput(IdxEntry entry, FileType type, FileStream mulStream, string housingBinFile, UopNameHasher names,
            MultiComponentSidecar.Table componentTable, PackCounters counters, out ulong identifier)
        {
            if (type == FileType.MultiCollection && entry.Id == _housingBinSentinelId)
            {
                identifier = _housingBinIdentifier;
                return File.ReadAllBytes(housingBinFile);
            }

            mulStream.Seek(entry.Offset, SeekOrigin.Begin);
            byte[] data = ReadBytesUpTo(mulStream, entry.Size);

            // Some older clients stored gump 9834 as 0009834.tga (7 digits). Current clients use
            // 8 digits for every gumpart entry, and that is the only name the reader looks up
            // first, so always write 8 digits. FromUop and FileIndex still accept the old name.
            identifier = names.Hash(entry.Id);

            return type == FileType.MultiCollection
                ? BuildMultiUopEntryFromMul(data, entry.Id, componentTable, counters)
                : data;
        }

        /// <summary>
        /// The stored payload of one entry and its decompressed size. Touches nothing shared, so entries
        /// are built in parallel.
        /// </summary>
        private static byte[] BuildPackPayload(IdxEntry entry, FileType type, byte[] data, CompressionFlag compressionFlag, out int decompressedSize)
        {
            decompressedSize = data.Length;

            if (type == FileType.MultiCollection)
            {
                // A multi (already in its uop form) or housing.bin.
                if (compressionFlag >= CompressionFlag.Zlib)
                {
                    var result = UopUtils.Compress(data, _multiCollectionZlibLevel);
                    if (!result.success)
                    {
                        throw new InvalidDataException(entry.Id == _housingBinSentinelId
                            ? "Compression failed for housing.bin."
                            : $"Compression failed for multi {entry.Id}.");
                    }

                    return result.compressedData;
                }

                return data;
            }

            if (type == FileType.GumpartLegacyMul)
            {
                byte[] gumpArtData = new byte[data.Length + 8];
                using (MemoryStream ms = new MemoryStream(gumpArtData))
                using (BinaryWriter gumpArtWriter = new BinaryWriter(ms))
                {
                    int width = entry.Extra >> 16 & 0xFFFF;
                    int height = entry.Extra & 0xFFFF;

                    gumpArtWriter.Write(width);
                    gumpArtWriter.Write(height);
                    gumpArtWriter.Write(data);

                    decompressedSize += 8;
                }

                if (compressionFlag == CompressionFlag.Mythic)
                {
                    uint length = (uint)gumpArtData.Length;
                    gumpArtData = MythicDecompress.Transform(gumpArtData);
                    byte[] gumpArtData2 = new byte[gumpArtData.Length + 4];
                    using (MemoryStream ms2 = new MemoryStream(gumpArtData2))
                    {
                        using (BinaryWriter writer2 = new BinaryWriter(ms2))
                        {
                            writer2.Write((uint)length ^ 0x8E2C9A3D);
                            writer2.Write(gumpArtData);
                        }
                    }
                    gumpArtData = gumpArtData2;
                    decompressedSize = (int)gumpArtData.Length;
                }
                if (compressionFlag >= CompressionFlag.Zlib)
                {
                    var result = UopUtils.Compress(gumpArtData);
                    if (!result.success)
                    {
                        throw new InvalidDataException($"Compression failed for gump {entry.Id}.");
                    }

                    gumpArtData = result.compressedData;
                }

                return gumpArtData;
            }

            // Art / Map / Sound. The compression flag is stamped on the entry, so the data has to actually be
            // compressed here - otherwise the entry claims zlib over raw bytes and neither the client nor
            // FromUop can read it back.
            if (compressionFlag == CompressionFlag.Mythic)
            {
                throw new ArgumentException(
                    $"Mythic compression is only implemented for {nameof(FileType.GumpartLegacyMul)}, not for {type}.",
                    nameof(compressionFlag));
            }

            if (compressionFlag == CompressionFlag.Zlib)
            {
                var result = UopUtils.Compress(data);
                if (!result.success)
                {
                    throw new InvalidDataException($"Compression failed for chunk {entry.Id}.");
                }

                return result.compressedData;
            }

            return data;
        }

        private void ReportComponentSidecarProblems(MultiComponentSidecar.Table componentTable)
        {
            if (componentTable == null)
            {
                return;
            }

            _logger.LogInformation("UopPacker merged {RowCount} component rows from {Path}",
                componentTable.RowCount, componentTable.Path);

            foreach (string problem in componentTable.Problems)
            {
                _logger.LogWarning("UopPacker component sidecar: {Problem}", problem);
            }
        }

        /// <summary>
        /// Entry count that makes <see cref="Ultima.Art.ArtStore.IsUOAHS"/> classify an artidx.mul as High Seas.
        /// Kept in sync with the 0x13FDC threshold in Ultima/ArtStore.cs.
        /// </summary>
        private const int _uoahsArtIdxEntryCount = 0x13FDC;

        /// <summary>
        /// The 12 byte block the client writes in front of every entry payload in a version 4 UOP:
        /// two constant shorts (3, 8) followed by a FILETIME. The (3, 8) pair holds across every
        /// version 4 entry of every install checked, from 7.0.50.0 to the current client.
        /// </summary>
        internal static byte[] BuildEntryHeader(long fileTimeUtc)
        {
            byte[] header = new byte[12];

            BinaryPrimitives.WriteUInt16LittleEndian(header, 3);
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(2), 8);
            BinaryPrimitives.WriteInt64LittleEndian(header.AsSpan(4), fileTimeUtc);

            return header;
        }

        //
        // UOP -> MUL
        //
        public void FromUop(string inFile, string outFile, string outFileIdx, FileType type, int typeIndex, string housingBinFile = "", IProgress<int> progress = null, string componentsFile = "")
        {
            UopNameHasher names = GetNameHashers(type, typeIndex, out UopNameHasher olderNames, out int maxId);
            UopIdLookup chunkIds = new UopIdLookup(names, olderNames, maxId);

            bool[] used = new bool[maxId];

            // multi.mul rows have nowhere to put the per tile component ids, so they go beside it.
            string componentsPath = type != FileType.MultiCollection
                ? null
                : string.IsNullOrWhiteSpace(componentsFile)
                    ? MultiComponentSidecar.GetDefaultPath(outFile)
                    : componentsFile;

            using (FileStream stream = OpenInput(inFile))
            using (BinaryWriter mulWriter = OpenOutput(outFile))
            using (BinaryWriter idxWriter = OpenOutput(outFileIdx))
            using (MultiComponentSidecar.Writer componentWriter = string.IsNullOrWhiteSpace(componentsPath) ? null : MultiComponentSidecar.CreateWriter(componentsPath))
            {
                SpanReader header = new SpanReader(ReadBytesUpTo(stream, _uopHeaderSize));
                if (header.ReadInt32() != 0x50594D) // MYP
                {
                    throw new ArgumentException("Input file is not a UOP file.");
                }

                header.ReadInt32(); // version ?
                header.ReadInt32(); // format timestamp? 0xFD23EC43

                long nextTable = header.ReadInt64();
                header.ReadInt32(); // table size (unused)
                int totalFileCount = header.ReadInt32();
                int processedCount = 0;
                int lastReportedPct = -1;
                progress?.Report(0);

                do
                {
                    // Table header
                    stream.Seek(nextTable, SeekOrigin.Begin);
                    SpanReader tableHeader = new SpanReader(ReadBytesUpTo(stream, _uopTableHeaderSize));
                    int entries = tableHeader.ReadInt32();
                    nextTable = tableHeader.ReadInt64();

                    // Table entries
                    TableEntry[] offsets = new TableEntry[entries];
                    SpanReader reader = new SpanReader(ReadBytesUpTo(stream, (int)Math.Min((long)entries * _uopTableEntrySize, int.MaxValue)));

                    for (int i = 0; i < entries; ++i)
                    {
                        /*
                         * Empty entries are read too, because they do not always indicate the
                         * end of the table. (Example: 7.0.26.4+ Fel/Tram maps)
                         */
                        offsets[i].Offset = reader.ReadInt64();
                        offsets[i].HeaderLength = reader.ReadInt32(); // header length
                        offsets[i].Size = reader.ReadInt32(); // compressed size
                        offsets[i].DecompressedSize = reader.ReadInt32(); // decompressed size
                        offsets[i].Identifier = reader.ReadUInt64(); // filename hash (HashLittle2)
                        offsets[i].Hash = reader.ReadUInt32(); // data hash (Adler32)
                        offsets[i].CompressionFlag = reader.ReadInt16(); // compression method (0 = none, 1 = zlib, 3 = mythic)
                        offsets[i].Compressed = offsets[i].CompressionFlag != 0;
                    }

                    // Copy chunks
                    for (int i = 0; i < offsets.Length; ++i)
                    {
                        if (offsets[i].Offset == 0)
                        {
                            continue; // skip empty entry
                        }

                        // extract housing.bin file (not really needed for muls to work but needed later to pack files back to uop)
                        if ((type == FileType.MultiCollection) && (offsets[i].Identifier == _housingBinIdentifier))
                        {
                            // MultiCollection.uop has the file "build/multicollection/housing.bin", which has to be
                            // handled separately. It has no id in the hash lookup, so it must be consumed here even
                            // when no output path was given - otherwise it falls through as an unknown identifier.
                            if (!string.IsNullOrWhiteSpace(housingBinFile))
                            {
                                using BinaryWriter writerBin = OpenOutput(housingBinFile);

                                stream.Seek(offsets[i].Offset + offsets[i].HeaderLength, SeekOrigin.Begin);

                                byte[] binData = ReadBytesUpTo(stream, offsets[i].Size);
                                byte[] binDataToWrite;

                                if (offsets[i].Compressed)
                                {
                                    using ZLibStream zlib = new(new MemoryStream(binData), CompressionMode.Decompress);

                                    byte[] decompressed = new byte[offsets[i].DecompressedSize];
                                    zlib.ReadExactly(decompressed);
                                    binDataToWrite = decompressed;
                                }
                                else
                                {
                                    binDataToWrite = binData;
                                }

                                writerBin.Write(binDataToWrite, 0, binDataToWrite.Length);
                            }

                            if (totalFileCount > 0)
                            {
                                ++processedCount;
                                int pct = processedCount * 100 / totalFileCount;
                                if (pct != lastReportedPct)
                                {
                                    lastReportedPct = pct;
                                    progress?.Report(pct);
                                }
                            }

                            continue;
                        }

                        if (!chunkIds.TryGetId(offsets[i].Identifier, out int chunkId))
                        {
                            throw new Exception($"Unknown identifier encountered ({offsets[i].Identifier:X})");
                        }

                        stream.Seek(offsets[i].Offset + offsets[i].HeaderLength, SeekOrigin.Begin);

                        byte[] chunkData = ReadBytesUpTo(stream, offsets[i].Size);
                        if (offsets[i].Compressed)
                        {
                            using ZLibStream zlib = new(new MemoryStream(chunkData), CompressionMode.Decompress);

                            byte[] decompressed = new byte[offsets[i].DecompressedSize];
                            zlib.ReadExactly(decompressed);
                            chunkData = decompressed;
                        }

                        if (offsets[i].CompressionFlag == (short)CompressionFlag.Mythic)
                        {
                            uint mythicLen = MythicDecompress.PeekDecompressedLength(chunkData);
                            if (mythicLen == 0 || mythicLen > int.MaxValue)
                            {
                                throw new InvalidDataException(
                                    $"Mythic header reports invalid decompressed length {mythicLen} for chunk {chunkId}.");
                            }

                            byte[] mythicOutput = new byte[mythicLen];
                            if (!MythicDecompress.TryDecompress(chunkData, mythicOutput, out _))
                            {
                                throw new InvalidDataException(
                                    $"Mythic decompression failed for chunk {chunkId}.");
                            }
                            chunkData = mythicOutput;
                        }

                        if (type == FileType.MapLegacyMul)
                        {
                            // Write this chunk on the right position (no IDX file to point to it)
                            // Through BaseStream: BinaryWriter.Seek only takes an int, and a large
                            // custom facet can push the offset past int.MaxValue.
                            mulWriter.BaseStream.Seek((long)chunkId * _mapChunkSize, SeekOrigin.Begin);
                            mulWriter.Write(chunkData);
                        }
                        else
                        {
                            int dataOffset = 0;

                            #region Idx

                            idxWriter.Seek(chunkId * 12, SeekOrigin.Begin);
                            idxWriter.Write((uint)mulWriter.BaseStream.Position); // Position

                            switch (type)
                            {
                                case FileType.GumpartLegacyMul:
                                    {
                                        // Width and height are prepended to the data
                                        int width = chunkData[0] | chunkData[1] << 8 | chunkData[2] << 16 | chunkData[3] << 24;
                                        int height = chunkData[4] | chunkData[5] << 8 | chunkData[6] << 16 | chunkData[7] << 24;

                                        idxWriter.Write(chunkData.Length - 8);
                                        idxWriter.Write(width << 16 | height);
                                        dataOffset = 8;
                                        break;
                                    }
                                case FileType.SoundLegacyMul:
                                    {
                                        // Extra contains the ID of this sound file + 1
                                        idxWriter.Write(chunkData.Length);
                                        idxWriter.Write(chunkId + 1);
                                        break;
                                    }
                                case FileType.MultiCollection:
                                    {
                                        long startPosition = mulWriter.BaseStream.Position;
                                        WriteMultiUopEntryToMul(mulWriter, chunkData, chunkId, componentWriter);
                                        long endPosition = mulWriter.BaseStream.Position;

                                        idxWriter.Write((int)(endPosition - startPosition)); // Size
                                        idxWriter.Write(0); // Extra
                                        break;
                                    }
                                default:
                                    {
                                        idxWriter.Write(chunkData.Length); // Size
                                        idxWriter.Write(0); // Extra
                                        break;
                                    }
                            }

                            used[chunkId] = true;
                            #endregion

                            if (type != FileType.MultiCollection)
                            {
                                mulWriter.Write(chunkData, dataOffset, chunkData.Length - dataOffset);
                            }
                        }

                        if (totalFileCount > 0)
                        {
                            ++processedCount;
                            int pct = processedCount * 100 / totalFileCount;
                            if (pct != lastReportedPct)
                            {
                                lastReportedPct = pct;
                                progress?.Report(pct);
                            }
                        }
                    }

                    // Move to next table
                    if (nextTable != 0)
                    {
                        stream.Seek(nextTable, SeekOrigin.Begin);
                    }
                }
                while (nextTable != 0);

                // Fix index. Only pad up to the highest used entry — `used.Length` is the hash-lookup
                // upper bound (often 0x7FFFF), which would otherwise produce a multi-megabyte idx file
                // padded with sentinel rows beyond any real entry.
                if (idxWriter != null)
                {
                    int padCount = 0;
                    for (int i = used.Length - 1; i >= 0; --i)
                    {
                        if (used[i])
                        {
                            padCount = i + 1;
                            break;
                        }
                    }

                    /*
                     * Art is the exception: ArtStore.IsUOAHS() classifies a client by the entry count of artidx.mul
                     * (>= 0x13FDC means High Seas), and that also picks the multi.mul row size and the tiledata
                     * layout. The highest populated art id in the shipped UOPs is around 62700, so padding only to
                     * the highest used entry downgrades every unpacked art set to pre-Stygian-Abyss limits.
                     */
                    if (type == FileType.ArtLegacyMul)
                    {
                        padCount = Math.Max(padCount, _uoahsArtIdxEntryCount);
                    }

                    for (int i = 0; i < padCount; ++i)
                    {
                        if (used[i])
                        {
                            continue;
                        }

                        idxWriter.Seek(i * 12, SeekOrigin.Begin);

                        idxWriter.Write(-1); // Position (lookup)
                        idxWriter.Write((long)0); // Size + Extra
                    }
                }
            }

            CheckAndFixMapFiles(outFile, type, typeIndex);
        }

        /// <summary>
        /// Cleanup extra blocks at the end of unpacked mul files.
        /// </summary>
        /// <remarks>
        /// For some reason some of the maps have extra 196 and the end after unpacking.
        /// A lot of tools expect exact mul file size so we remove excessive bytes.
        /// </remarks>
        private void CheckAndFixMapFiles(string outFile, FileType type, int typeIndex)
        {
            if (type != FileType.MapLegacyMul)
            {
                return;
            }

            using (var mapFile = File.Open(outFile, FileMode.Open, FileAccess.ReadWrite))
            {
                long blocks = mapFile.Length / MapUopWriter.MapBlockSize;

                /*
                 * Every shipped container carries one block more than its facet holds, and our own
                 * writer reproduces that, so the usual overshoot is a single block. Recognising it
                 * against the known shapes rather than against one hardcoded size per facet is what
                 * lets a pre-T2A 6144-wide map0 come back out at its own size instead of keeping the
                 * padding because it does not match the modern 7168-wide one.
                 */
                foreach (MapSize candidate in MapSizes.Candidates(typeIndex))
                {
                    if (candidate.BlockCount == blocks)
                    {
                        return;
                    }
                }

                foreach (MapSize candidate in MapSizes.Candidates(typeIndex))
                {
                    if (candidate.BlockCount == blocks - 1)
                    {
                        mapFile.SetLength(candidate.BlockCount * MapUopWriter.MapBlockSize);

                        return;
                    }
                }

                int expectedSize = GetExpectedMapFileSize(typeIndex);

                if (expectedSize == 0)
                {
                    // Some shape we do not know about. Leave it alone rather than guess.
                    return;
                }

                long sizeDiff = mapFile.Length - expectedSize;

                if (sizeDiff <= 0)
                {
                    return;
                }

                /*
                 * Anything left is chunk padding from a packer that rounded the last chunk up. More
                 * than a chunk of it means a custom map genuinely bigger than the stock facet, and
                 * truncating that would throw away real terrain.
                 */
                if (sizeDiff >= _mapChunkSize)
                {
                    _logger.LogInformation(
                        "{OutFile} is {Actual:N0} bytes, {Diff:N0} more than the stock facet {Index} size of {Expected:N0}. " +
                        "That is more than one {ChunkSize:N0} byte chunk of padding, so it looks like a custom map and was left untrimmed.",
                        outFile, mapFile.Length, sizeDiff, typeIndex, expectedSize, _mapChunkSize);

                    return;
                }

                mapFile.SetLength(expectedSize);
            }
        }

        private static int GetExpectedMapFileSize(int typeIndex)
        {
            MapSize size = MapSizes.Fallback(typeIndex);

            return size.IsEmpty ? 0 : (int)(size.BlockCount * 196);
        }

        //
        // Entry names (remember: lower case!)
        //

        /// <summary>
        /// The entry names of <paramref name="type"/>: the one the packer writes, and in
        /// <paramref name="olderNames"/> an older spelling unpacking also accepts (or null).
        /// <paramref name="maxId"/> bounds the ids unpacking will look for.
        /// </summary>
        private static UopNameHasher GetNameHashers(FileType type, int typeIndex, out UopNameHasher olderNames, out int maxId)
        {
            maxId = 0x7FFFF;
            olderNames = null;

            switch (type)
            {
                case FileType.ArtLegacyMul:
                    {
                        maxId = _uoahsArtIdxEntryCount;
                        return new UopNameHasher("build/artlegacymul/", 8, ".tga");
                    }
                case FileType.GumpartLegacyMul:
                    {
                        // maxId = 0xEF3C on 7.0.8.2. Some older clients named gumps with 7 digits.
                        olderNames = new UopNameHasher("build/gumpartlegacymul/", 7, ".tga");
                        return new UopNameHasher("build/gumpartlegacymul/", 8, ".tga");
                    }
                case FileType.MapLegacyMul:
                    {
                        // maxId = 0x71 on 7.0.8.2 for Fel/Tram
                        return new UopNameHasher(string.Concat("build/map", typeIndex.ToString(CultureInfo.InvariantCulture), "legacymul/"), 8, ".dat");
                    }
                case FileType.SoundLegacyMul:
                    {
                        // maxId = 0x1000 on 7.0.8.2
                        return new UopNameHasher("build/soundlegacymul/", 8, ".dat");
                    }
                case FileType.MultiCollection:
                    {
                        maxId = 0x2710; // newer clients add multis past 0x2200 (e.g. 9000); keep generous for future entries
                        return new UopNameHasher("build/multicollection/", 6, ".bin");
                    }
                default:
                    {
                        throw new ArgumentException("Unknown file type!");
                    }
            }
        }

        /// <summary>
        /// Maps entry name hashes back to ids for unpacking, hashing the names of ids in [0, maxId) in
        /// ascending order only as far as the entries asked for need.
        /// </summary>
        /// <remarks>
        /// Building the whole table up front hashed up to 0x7FFFF names per spelling, although real files stop
        /// far lower (gumps near 0x10000, sounds near 0x1000, maps near 0x70). Hashing on demand resolves
        /// exactly the ids the full table did - any id below maxId is still found - and only costs as much as
        /// the highest id the file holds. An unknown hash still hashes the whole range before failing.
        /// </remarks>
        private sealed class UopIdLookup
        {
            private readonly UopNameHasher _names;
            private readonly UopNameHasher _olderNames;
            private readonly int _maxId;
            private readonly Dictionary<ulong, int> _ids = new Dictionary<ulong, int>();
            private readonly Dictionary<ulong, int> _olderIds = new Dictionary<ulong, int>();
            private int _nextId;

            public UopIdLookup(UopNameHasher names, UopNameHasher olderNames, int maxId)
            {
                _names = names;
                _olderNames = olderNames;
                _maxId = maxId;
            }

            public bool TryGetId(ulong identifier, out int id)
            {
                while (true)
                {
                    // The current spelling wins over the older one, as it did with two full tables.
                    if (_ids.TryGetValue(identifier, out id) || _olderIds.TryGetValue(identifier, out id))
                    {
                        return true;
                    }

                    if (_nextId >= _maxId)
                    {
                        return false;
                    }

                    HashNext();
                }
            }

            private void HashNext()
            {
                int id = _nextId++;
                _ids[_names.Hash(id)] = id;

                if (_olderNames != null)
                {
                    _olderIds[_olderNames.Hash(id)] = id;
                }
            }
        }

        /*
         * MUL row layout: [itemId:2][x:2][y:2][z:2][flag:4][extra:4] = 16 bytes (High Seas / 7.0.9+)
         * UOP tile:       [itemId:2][x:2][y:2][z:2][flag:2][componentCount:4] = 14 bytes, followed by
         *                 componentCount 32 bit component ids.
         *
         * The two flag fields map like this - derived from the 53261 tiles that can be matched by
         * id/x/y/z between the shipped MultiCollection.uop and the shipped multi.mul, with no exception:
         *
         *     mul flag  = (uopFlag & 0x0001) != 0 ? 0 : 1
         *     mul extra = (uopFlag & 0x0100) != 0 ? 1 : 0
         *
         * So the "unknown" trailing int32 of the High Seas mul row is where bit 0x0100 lives. In the
         * shipped file 8207 of 186695 tiles have it set; folding it into bit 0 (or dropping it) loses it.
         */
        private const ushort _uopTileFlagLow = 0x0001;
        private const ushort _uopTileFlagHigh = 0x0100;
        private const int _mulRowSize = 16;
        private const int _uopTileSize = 14;

        private static void WriteMultiUopEntryToMul(BinaryWriter mulWriter, byte[] chunkData, int multiId, MultiComponentSidecar.Writer componentWriter)
        {
            ReadOnlySpan<byte> data = chunkData.AsSpan();

            if (data.Length < 8)
            {
                throw new InvalidDataException($"Multi {multiId}: entry is {data.Length} bytes, too short to hold a header.");
            }

            uint count = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
            int position = 8;

            for (int i = 0; i < count; i++)
            {
                if (position + _uopTileSize > data.Length)
                {
                    throw new InvalidDataException(
                        $"Multi {multiId}: tile {i} of {count} runs past the end of the {data.Length} byte entry.");
                }

                ReadOnlySpan<byte> tile = data[position..];

                ushort itemId = BinaryPrimitives.ReadUInt16LittleEndian(tile);
                short x = BinaryPrimitives.ReadInt16LittleEndian(tile[2..]);
                short y = BinaryPrimitives.ReadInt16LittleEndian(tile[4..]);
                short z = BinaryPrimitives.ReadInt16LittleEndian(tile[6..]);
                ushort flagValue = BinaryPrimitives.ReadUInt16LittleEndian(tile[8..]);
                uint componentCount = BinaryPrimitives.ReadUInt32LittleEndian(tile[10..]);

                long tileSize = _uopTileSize + (long)componentCount * 4;
                if (position + tileSize > data.Length)
                {
                    throw new InvalidDataException(
                        $"Multi {multiId}: tile {i} claims {componentCount} component ids, which runs past the end of the {data.Length} byte entry.");
                }

                if (componentCount > 0 && componentWriter != null)
                {
                    uint[] componentIds = new uint[componentCount];
                    for (int c = 0; c < componentIds.Length; ++c)
                    {
                        componentIds[c] = BinaryPrimitives.ReadUInt32LittleEndian(tile[(_uopTileSize + c * 4)..]);
                    }

                    componentWriter.Write(multiId, i, itemId, x, y, z, componentIds);
                }

                position += (int)tileSize;

                mulWriter.Write(itemId);
                mulWriter.Write(x);
                mulWriter.Write(y);
                mulWriter.Write(z);
                mulWriter.Write((flagValue & _uopTileFlagLow) != 0 ? 0 : 1);
                mulWriter.Write((flagValue & _uopTileFlagHigh) != 0 ? 1 : 0);
            }
        }

        private static byte[] BuildMultiUopEntryFromMul(byte[] mulData, int multiId, MultiComponentSidecar.Table components, PackCounters counters)
        {
            if (mulData.Length % _mulRowSize != 0)
            {
                throw new InvalidDataException(
                    $"Multi {multiId}: {mulData.Length} bytes is not a whole number of 16 byte rows. " +
                    "MultiCollection.uop can only be built from a High Seas (7.0.9+) multi.mul; " +
                    "the older 12 byte row format is not supported.");
            }

            int tileCount = mulData.Length / _mulRowSize;

            // Component ids make the tile records variable length, so resolve them before sizing the buffer.
            uint[][] componentIds = new uint[tileCount][];
            int totalComponents = 0;

            ReadOnlySpan<byte> source = mulData.AsSpan();

            for (int i = 0; i < tileCount; i++)
            {
                ReadOnlySpan<byte> row = source[(i * _mulRowSize)..];

                componentIds[i] = components?.GetComponentIds(
                    multiId,
                    i,
                    BinaryPrimitives.ReadUInt16LittleEndian(row),
                    BinaryPrimitives.ReadInt16LittleEndian(row[2..]),
                    BinaryPrimitives.ReadInt16LittleEndian(row[4..]),
                    BinaryPrimitives.ReadInt16LittleEndian(row[6..])) ?? Array.Empty<uint>();

                totalComponents += componentIds[i].Length;
            }

            byte[] result = new byte[8 + tileCount * _uopTileSize + totalComponents * 4];

            Span<byte> dst = result.AsSpan();
            BinaryPrimitives.WriteUInt32LittleEndian(dst, (uint)multiId);
            BinaryPrimitives.WriteUInt32LittleEndian(dst[4..], (uint)tileCount);
            dst = dst[8..];

            for (int i = 0; i < tileCount; i++)
            {
                ReadOnlySpan<byte> row = source[(i * _mulRowSize)..];

                ushort itemId = BinaryPrimitives.ReadUInt16LittleEndian(row);
                short x = BinaryPrimitives.ReadInt16LittleEndian(row[2..]);
                short y = BinaryPrimitives.ReadInt16LittleEndian(row[4..]);
                short z = BinaryPrimitives.ReadInt16LittleEndian(row[6..]);
                int mulFlag = BinaryPrimitives.ReadInt32LittleEndian(row[8..]);
                int mulExtra = BinaryPrimitives.ReadInt32LittleEndian(row[12..]);

                /*
                 * The uop side has a single 16 bit visibility word where the mul has two 32 bit ints, so only
                 * the two bits EA uses survive. Lossless for every real file - across ten installs multi.mul
                 * flags and extra are only ever 0 or 1 - but a hand authored mul using the community bit
                 * assignments (0x2 Trim, 0x8 Door, 0x20 Wall, ...) has nowhere to put them, so count and report.
                 */
                if ((mulFlag & ~1) != 0 || (mulExtra & ~1) != 0)
                {
                    ++counters.UnrepresentableMultiFlagTiles;
                }

                // Exact inverse of WriteMultiUopEntryToMul.
                ushort uopFlag = (ushort)((mulFlag == 0 ? _uopTileFlagLow : 0) | (mulExtra != 0 ? _uopTileFlagHigh : 0));

                uint[] ids = componentIds[i];

                BinaryPrimitives.WriteUInt16LittleEndian(dst, itemId);
                BinaryPrimitives.WriteInt16LittleEndian(dst[2..], x);
                BinaryPrimitives.WriteInt16LittleEndian(dst[4..], y);
                BinaryPrimitives.WriteInt16LittleEndian(dst[6..], z);
                BinaryPrimitives.WriteUInt16LittleEndian(dst[8..], uopFlag);
                BinaryPrimitives.WriteUInt32LittleEndian(dst[10..], (uint)ids.Length);

                for (int c = 0; c < ids.Length; ++c)
                {
                    BinaryPrimitives.WriteUInt32LittleEndian(dst[(_uopTileSize + c * 4)..], ids[c]);
                }

                dst = dst[(_uopTileSize + ids.Length * 4)..];
            }

            return result;
        }
    }
}