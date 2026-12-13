/***************************************************************************
 *
 * $Author: UOFiddler Contributors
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
using Ultima.Caching;
using Ultima.Helpers;
using Ultima.Uop;

namespace Ultima
{
    /// <summary>
    /// The AnimationFrame1..6.uop and AnimationSequence.uop of one client, owned by its <see cref="AnimationStore"/>.
    /// Decoded frames go into the store's cache.
    /// </summary>
    internal sealed class AnimationsUopLoader : IDisposable
    {
        internal const int _maxAnimActions = 80;
        private const int _maxDirections = 5;

        /// <summary>"AMOU", the first four bytes of every animation frame payload.</summary>
        private const uint _frameMagic = 0x554F4D41;

        /// <summary>
        /// Size of the fixed part of one AnimationSequence group record: the four leading fields,
        /// the per frame bytes and the reserved block. Two variable length lists follow it.
        /// </summary>
        private const int _sequenceGroupFixedSize = 64;

        /// <summary>Size of one property record hanging off a group: six ints, two shorts and a float.</summary>
        private const int _sequenceGroupPropSize = 32;

        private readonly ClientFiles _files;
        private readonly IMobTypeStore _mobTypes;
        private readonly Func<IHueStore> _hues;
        private readonly LruAnimationCache _cache;
        private FileStream[] _uopFiles = new FileStream[6];
        private readonly Dictionary<ulong, UopEntry> _hashTable = new();
        private readonly Dictionary<int, int[]> _sequenceReplacements = new();
        private bool _isLoaded;

        private struct UopEntry
        {
            public int FileIndex;
            public long Position;
            public int CompressedSize;
            public int DecompressedSize;
            public short CompressionFlag;
        }

        public AnimationsUopLoader(ClientFiles files, IMobTypeStore mobTypes, Func<IHueStore> hues, LruAnimationCache cache)
        {
            _files = files;
            _mobTypes = mobTypes;
            _hues = hues;
            _cache = cache;
            Initialize();
        }

        public bool IsLoaded => _isLoaded;

        public void Reload()
        {
            CloseFiles();

            _uopFiles = new FileStream[6];
            _hashTable.Clear();
            _sequenceReplacements.Clear();
            _isLoaded = false;

            Initialize();
        }

        private void CloseFiles()
        {
            if (_uopFiles != null)
            {
                foreach (var f in _uopFiles)
                {
                    f?.Close();
                }
            }
        }

        /// <summary>
        /// Closes the frame files. Lookups that need no file keep answering from the loaded tables.
        /// </summary>
        public void Dispose()
        {
            CloseFiles();
            _uopFiles = new FileStream[6];
        }

        private void Initialize()
        {
            LoadUopFiles();
            _mobTypes.Reload();
            LoadAnimationSequence();
            _isLoaded = _uopFiles.Any(f => f != null);
        }

        private void LoadUopFiles()
        {
            for (int i = 0; i < _uopFiles.Length; i++)
            {
                string path = _files.GetFilePath($"AnimationFrame{i + 1}.uop");
                if (path == null)
                {
                    continue;
                }

                try
                {
                    _uopFiles[i] = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                    BuildHashTable(_uopFiles[i], i);
                }
                catch
                {
                    _uopFiles[i]?.Dispose();
                    _uopFiles[i] = null;
                }
            }
        }

        private void BuildHashTable(FileStream fs, int fileIdx)
        {
            ReadTable(new UopTableReader(fs), _hashTable, fileIdx);
        }

        /// <summary>
        /// Adds every entry of the table to <paramref name="entries"/>, then disposes the reader. A file
        /// without the UOP magic adds nothing; a table cut short adds the entries before the cut, then throws.
        /// </summary>
        private static void ReadTable(UopTableReader table, Dictionary<ulong, UopEntry> entries, int fileIdx)
        {
            try
            {
                if (!table.ReadHeader())
                {
                    return;
                }

                while (table.MoveNext(out UopTableEntry entry))
                {
                    if (entry.Offset == 0)
                    {
                        continue;
                    }

                    // compressedLength is the byte count on disk; decompressedLength only matches it while
                    // the entry is stored.
                    entries[entry.Hash] = new UopEntry
                    {
                        FileIndex = fileIdx,
                        Position = entry.Offset + entry.HeaderLength,
                        CompressedSize = entry.CompressedLength,
                        DecompressedSize = entry.DecompressedLength,
                        CompressionFlag = entry.Flag,
                    };
                }
            }
            finally
            {
                table.Dispose();
            }
        }

        private void LoadAnimationSequence()
        {
            string path = _files.GetFilePath("AnimationSequence.uop");
            if (path == null)
            {
                return;
            }

            try
            {
                using MappedFile file = new MappedFile(path);
                if (file.Length > int.MaxValue)
                {
                    // No client's sequence file comes near this; the table walk needs one span.
                    return;
                }

                ReadOnlySpan<byte> bytes = file.GetSpan(0, (int)file.Length);

                Dictionary<ulong, UopEntry> seqEntries = new Dictionary<ulong, UopEntry>();
                ReadTable(new UopTableReader(bytes), seqEntries, -1);

                // Scan all plausible body IDs for sequence entries
                UopNameHasher sequenceNames = new UopNameHasher("build/animationsequence/", 8, ".bin");
                for (int animId = 0; animId < AnimationStore.MaxAnimationValue; animId++)
                {
                    ulong hash = sequenceNames.Hash(animId);
                    if (!seqEntries.TryGetValue(hash, out UopEntry entry))
                    {
                        continue;
                    }

                    if (entry.Position < 0)
                    {
                        // The stream seek to it failed, ending the scan.
                        throw new IOException("An attempt was made to move the position before the beginning of the stream.");
                    }

                    int size = entry.CompressedSize;
                    if (entry.CompressionFlag < 1 && size >= 0 && entry.Position <= bytes.Length - size)
                    {
                        ParseSequenceEntry(animId, bytes.Slice((int)entry.Position, size));
                        continue;
                    }

                    // As the stream read did: a payload the file cuts short reads as far as the file goes and
                    // leaves the rest zero; a negative size throws, ending the scan.
                    byte[] buffer = new byte[size];
                    if (entry.Position < bytes.Length)
                    {
                        ReadOnlySpan<byte> stored = bytes[(int)entry.Position..];
                        stored[..Math.Min(stored.Length, buffer.Length)].CopyTo(buffer);
                    }

                    if (entry.CompressionFlag >= 1)
                    {
                        (bool ok, byte[] dec) = UopUtils.Decompress(buffer);
                        if (!ok)
                        {
                            continue;
                        }

                        buffer = dec;
                    }

                    ParseSequenceEntry(animId, buffer);
                }
            }
            catch
            {
                // AnimationSequence.uop is optional; parsing failures are non-fatal
            }
        }

        /// <summary>
        /// Builds the action replacement table for one body from its AnimationSequence entry.
        /// </summary>
        /// <remarks>
        /// Group records are variable length. The 72 byte stride this used to assume is only the
        /// degenerate case where both trailing lists are empty: the fixed part is 64 bytes and the
        /// two counted lists add 8 more when both counts are zero. Three bodies of a shipped client
        /// - 400, 666 and 1253 in 7.0.114.4 - carry property records and are longer than that.
        /// <para>
        /// The walk also used to be skipped outright when the group count was 48 or 68. Those are
        /// legitimate counts, not sentinels - they are simply the counts of the bodies that carry
        /// property records, which is what a fixed stride cannot walk. Reading them properly means
        /// body 666 resolves 67 to 66, and body 1253 resolves 2 to 0, 3 to 1 and 42 to 38.
        /// </para>
        /// </remarks>
        private void ParseSequenceEntry(int animId, ReadOnlySpan<byte> data)
        {
            if (data.Length < 56)
            {
                return;
            }

            SpanReader reader = new SpanReader(data);

            reader.ReadUInt32(); // animId stored in file
            reader.Skip(48); // skip 12 × u32

            int groupCount = reader.ReadInt32();

            int[] replacements = new int[_maxAnimActions];
            for (int i = 0; i < _maxAnimActions; i++)
            {
                replacements[i] = i;
            }

            for (int i = 0; i < groupCount; i++)
            {
                if (!ReadSequenceGroup(ref reader, replacements))
                {
                    break;
                }
            }

            _sequenceReplacements[animId] = replacements;
        }

        /// <summary>
        /// Reads one group record, recording the alias it declares.
        /// </summary>
        /// <remarks>
        /// A replacement group of -1 means the body has its own frames for that group; any other
        /// value borrows another group's, and then the frame count is zero.
        /// </remarks>
        /// <returns>False when the record runs past the payload, which stops the walk.</returns>
        private static bool ReadSequenceGroup(ref SpanReader reader, int[] replacements)
        {
            if (reader.Remaining < _sequenceGroupFixedSize)
            {
                return false;
            }

            int group = reader.ReadInt32();
            int frameCount = reader.ReadInt32();
            int replacementGroup = reader.ReadInt32();

            // The frame rate, the per frame bytes and the reserved ints that make up the rest of the
            // fixed part carry nothing the replacement table needs.
            reader.Skip(_sequenceGroupFixedSize - (3 * sizeof(int)));

            if (frameCount == 0 && group >= 0 && group < _maxAnimActions && replacementGroup >= 0)
            {
                replacements[group] = replacementGroup;
            }

            return TrySkipList(ref reader, _sequenceGroupPropSize) && TrySkipList(ref reader, sizeof(int));
        }

        /// <summary>
        /// Skips one counted list, checking the count against the bytes left before seeking past it,
        /// so a malformed entry cannot walk the reader off the payload.
        /// </summary>
        private static bool TrySkipList(ref SpanReader reader, int itemSize)
        {
            if (reader.Remaining < sizeof(int))
            {
                return false;
            }

            int count = reader.ReadInt32();

            if (count < 0 || (long)count * itemSize > reader.Remaining)
            {
                return false;
            }

            reader.Skip((long)count * itemSize);

            return true;
        }

        public bool IsUopBody(int body)
        {
            if (!_isLoaded)
            {
                return false;
            }

            // Preserved-as-was: 0x10000u UOP-marker bit. Originating from a
            // sentinel in mobtypes.txt flags; pre-existing behavior was to
            // gate UOP-body detection on this bit. Not in scope to revise.
            return (_mobTypes.GetFlags(body) & 0x10000u) != 0;
        }

        public int GetAnimationType(int body)
        {
            return _mobTypes.TryGet(body, out MobType type, out _) ? (int)type : 0;
        }

        public bool IsActionDefined(int body, int action)
        {
            if (!_isLoaded)
            {
                return false;
            }

            int resolved = GetResolvedAction(body, action);
            ulong hash = UopUtils.HashFileName($"build/animationlegacyframe/{body:D6}/{resolved:D2}.bin");
            return _hashTable.ContainsKey(hash);
        }

        public List<int> GetDefinedActions(int body)
        {
            var result = new List<int>();
            if (!_isLoaded)
            {
                return result;
            }

            for (int i = 0; i < _maxAnimActions; i++)
            {
                if (IsActionDefined(body, i))
                {
                    result.Add(i);
                }
            }

            return result;
        }

        public IEnumerable<int> GetAllUopBodyIds()
        {
            return _mobTypes.GetDefinedBodies()
                .Where(id => (_mobTypes.GetFlags(id) & 0x10000u) != 0)
                .OrderBy(id => id);
        }

        public IEnumerable<int> GetAllMobTypeBodyIds()
        {
            return _mobTypes.GetDefinedBodies().OrderBy(id => id);
        }

        public string GetUopFileName(int body)
        {
            for (int action = 0; action < _maxAnimActions; action++)
            {
                ulong hash = UopUtils.HashFileName($"build/animationlegacyframe/{body:D6}/{action:D2}.bin");
                if (_hashTable.TryGetValue(hash, out var entry))
                {
                    return $"AnimationFrame{entry.FileIndex + 1}.uop";
                }
            }

            return "AnimationFrame*.uop";
        }

        private int GetResolvedAction(int body, int action)
        {
            if (_sequenceReplacements.TryGetValue(body, out int[] repl) && action < repl.Length)
            {
                return repl[action];
            }

            return action;
        }

        public AnimationFrame[] GetAnimation(int body, int action, int direction,
            ref int hue, bool preserveHue, bool firstFrame)
        {
            if (!_isLoaded)
            {
                return null;
            }

            // UOP path leaves `hue` unchanged for the caller, so the key uses
            // the raw input hue and the hit path does not touch `hue`.
            long cacheKey = AnimationStore.BuildAnimationKey(body, action, direction, 0, firstFrame, hue, isUop: true);
            if (_cache.TryGet(cacheKey, out AnimationFrame[] cachedFrames))
            {
                return cachedFrames;
            }

            int resolved = GetResolvedAction(body, action);
            ulong hash = UopUtils.HashFileName($"build/animationlegacyframe/{body:D6}/{resolved:D2}.bin");

            if (!_hashTable.TryGetValue(hash, out var entry))
            {
                return null;
            }

            bool flip = direction > 4;
            int readDir = direction <= 4 ? direction : direction - ((direction - 4) * 2);

            byte[] data = ReadEntryData(entry);
            if (data == null)
            {
                return null;
            }

            AnimationFrame[] frames = ParseUopFrames(data, readDir, flip);
            if (frames == null || frames.Length == 0)
            {
                return null;
            }

            int hueIdx = (hue & 0x3FFF) - 1;
            bool onlyGray = (hue & 0x8000) != 0;
            if (hueIdx >= 0 && hueIdx < _hues().List.Length)
            {
                var hueObj = _hues().List[hueIdx];
                foreach (var frame in frames)
                {
                    if (frame?.Bitmap != null && frame != AnimationFrame.Empty)
                    {
                        hueObj.ApplyTo(frame.Bitmap, onlyGray);
                    }
                }
            }

            AnimationFrame[] result = firstFrame && frames.Length > 1
                ? new[] { frames[0] }
                : frames;

            _cache.Set(cacheKey, result);

            return result;
        }

        private byte[] ReadEntryData(UopEntry entry)
        {
            int idx = entry.FileIndex;
            if (idx < 0 || idx >= _uopFiles.Length || _uopFiles[idx] == null)
            {
                return null;
            }

            var fileStream = _uopFiles[idx];
            byte[] buffer;

            lock (fileStream)
            {
                fileStream.Seek(entry.Position, SeekOrigin.Begin);
                buffer = new byte[entry.CompressedSize];
                _ = fileStream.Read(buffer, 0, buffer.Length);
            }

            if (entry.CompressionFlag == 0)
            {
                return buffer;
            }

            var (ok, data) = UopUtils.Decompress(buffer);
            if (!ok)
            {
                return null;
            }

            if (entry.CompressionFlag != (int)CompressionFlag.Mythic)
            {
                return data;
            }

            // Flag 3 is zlib wrapped around a Mythic stream, the same layering gumpart uses. No shipped
            // AnimationFrame*.uop uses it, but ignoring it hands Mythic bytes to the frame parser as pixels.
            uint mythicLength = MythicDecompress.PeekDecompressedLength(data);
            if (mythicLength == 0 || mythicLength > int.MaxValue)
            {
                return null;
            }

            var mythic = new byte[(int)mythicLength];

            return MythicDecompress.TryDecompress(data, mythic, out _) ? mythic : null;
        }

        private static AnimationFrame[] ParseUopFrames(byte[] data, int direction, bool flip)
        {
            // The header is 40 bytes; frame count and table offset sit at 32 and 36
            if (data.Length < 40)
            {
                return null;
            }

            SpanReader reader = new SpanReader(data);

            if (reader.ReadUInt32() != _frameMagic)
            {
                return null;
            }

            reader.Seek(32);
            int frameCount = reader.ReadInt32();
            uint dataStart = reader.ReadUInt32();

            if (frameCount <= 0 || dataStart >= data.Length)
            {
                return null;
            }

            reader.Seek(dataStart);

            var headers = new List<(long pos, ushort frameId, uint pixelOffset)>(frameCount);
            for (int i = 0; i < frameCount; i++)
            {
                long pos = reader.Position;
                reader.ReadUInt16(); // group
                ushort frameId = reader.ReadUInt16();
                reader.ReadInt64(); // unknown
                uint pixelOffset = reader.ReadUInt32();
                headers.Add((pos, frameId, pixelOffset));
            }

            // Gap-fill missing frame IDs with placeholder entries
            var filled = new List<(long pos, ushort frameId, uint pixelOffset)>(headers.Count);
            int lastId = 1;
            foreach (var (pos, frameId, pixelOffset) in headers)
            {
                while (frameId - lastId > 1)
                {
                    lastId++;
                    filled.Add((0L, (ushort)lastId, 0u));
                }

                filled.Add((pos, frameId, pixelOffset));
                lastId = frameId;
            }

            int realFrameCount = (int)Math.Round(filled.Count / (float)_maxDirections);
            if (realFrameCount <= 0)
            {
                return null;
            }

            var result = new List<AnimationFrame>();
            var palette = new ushort[AnimationStore.PaletteCapacity];

            foreach (var (pos, frameId, pixelOffset) in filled)
            {
                int frameDir = (frameId - 1) / realFrameCount;
                if (frameDir < direction)
                {
                    continue;
                }

                if (frameDir > direction)
                {
                    break;
                }

                if (pos == 0)
                {
                    result.Add(AnimationFrame.Empty);
                    continue;
                }

                reader.Seek(pos + pixelOffset);

                // Palette is ARGB1555 stored with bit 15 cleared; set alpha bit on all non-zero entries.
                // Index 0 stays 0 (transparent); all others get bit 15 set to make them opaque.
                for (int i = 0; i < AnimationStore.PaletteCapacity; i++)
                {
                    ushort raw = reader.ReadUInt16();
                    palette[i] = raw == 0 ? (ushort)0 : (ushort)(raw | 0x8000);
                }

                result.Add(new AnimationFrame(palette, data, reader.Position, flip));
            }

            return result.Count > 0 ? result.ToArray() : null;
        }

    }
}
