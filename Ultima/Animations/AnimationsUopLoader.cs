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
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using Ultima.Caching;
using Ultima.Hues;
using Ultima.IO;
using Ultima.Uop;

namespace Ultima.Animations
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

        /// <summary>
        /// Which actions 0..79 of a body have frames, and its frame file name, worked out from the tables on
        /// first use. Guarded by <see cref="_actionsLock"/>; cleared whenever the tables are.
        /// </summary>
        private readonly Dictionary<int, BodyActions> _bodyActions = new();
        private readonly Lock _actionsLock = new();

        /// <summary>
        /// Guards the decoded entry below. A body action is one entry holding all five directions, and
        /// callers ask for its directions one after another, so the last decoded entry is kept instead of
        /// inflating the same bytes again for every direction.
        /// </summary>
        private readonly Lock _entryLock = new();
        private ZLibDecoder _decoder;
        private byte[] _entryBuffer;

        // The palette frames are decoded with; AnimationFrame keeps no reference to it. Used under _entryLock.
        private ushort[] _palette;
        private int _entryLength;
        private ulong _entryHash;

        private struct UopEntry
        {
            public int FileIndex;
            public long Position;
            public int CompressedSize;
            public int DecompressedSize;
            public short CompressionFlag;
        }

        private readonly struct BodyActions
        {
            public BodyActions(ulong low, ulong high, string fileName)
            {
                Low = low;
                High = high;
                FileName = fileName;
            }

            /// <summary>Actions 0..63, one bit each.</summary>
            public ulong Low { get; }

            /// <summary>Actions 64..79 in the low bits.</summary>
            public ulong High { get; }

            public string FileName { get; }

            public bool IsDefined(int action)
            {
                return action < 64 ? (Low & (1UL << action)) != 0 : (High & (1UL << (action - 64))) != 0;
            }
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
            ClearBodyActions();
            _isLoaded = false;
            ReleaseEntry();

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
            ReleaseEntry();
        }

        private void ReleaseEntry()
        {
            lock (_entryLock)
            {
                SetEntry(0, null, 0);
                _decoder?.Dispose();
                _decoder = null;
            }
        }

        /// <summary>
        /// Makes <paramref name="buffer"/>, rented from the shared pool, the kept entry and returns the
        /// previous one to the pool.
        /// </summary>
        private void SetEntry(ulong hash, byte[] buffer, int length)
        {
            if (_entryBuffer != null)
            {
                ArrayPool<byte>.Shared.Return(_entryBuffer);
            }

            _entryBuffer = buffer;
            _entryLength = length;
            _entryHash = hash;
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
                        (bool ok, byte[] dec) = UopUtils.Decompress(buffer, entry.DecompressedSize);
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

            if (action >= 0 && action < _maxAnimActions)
            {
                return GetBodyActions(body).IsDefined(action);
            }

            return IsResolvedActionDefined(body, action);
        }

        private bool IsResolvedActionDefined(int body, int action)
        {
            int resolved = GetResolvedAction(body, action);
            return _hashTable.ContainsKey(UopNameHasher.HashAnimationFrame(body, resolved));
        }

        public List<int> GetDefinedActions(int body)
        {
            var result = new List<int>();
            if (!_isLoaded)
            {
                return result;
            }

            BodyActions actions = GetBodyActions(body);
            for (int i = 0; i < _maxAnimActions; i++)
            {
                if (actions.IsDefined(i))
                {
                    result.Add(i);
                }
            }

            return result;
        }

        /// <summary>
        /// The defined actions and frame file name of <paramref name="body"/>, from the cache or worked out
        /// from the tables and cached.
        /// </summary>
        private BodyActions GetBodyActions(int body)
        {
            lock (_actionsLock)
            {
                if (_bodyActions.TryGetValue(body, out BodyActions cached))
                {
                    return cached;
                }
            }

            ulong low = 0;
            ulong high = 0;
            string fileName = null;
            for (int action = 0; action < _maxAnimActions; action++)
            {
                if (IsResolvedActionDefined(body, action))
                {
                    if (action < 64)
                    {
                        low |= 1UL << action;
                    }
                    else
                    {
                        high |= 1UL << (action - 64);
                    }
                }

                // The file name goes by the action's own entry, not the one it resolves to.
                if (fileName == null && _hashTable.TryGetValue(UopNameHasher.HashAnimationFrame(body, action), out UopEntry entry))
                {
                    fileName = $"AnimationFrame{entry.FileIndex + 1}.uop";
                }
            }

            BodyActions result = new BodyActions(low, high, fileName ?? "AnimationFrame*.uop");
            lock (_actionsLock)
            {
                _bodyActions[body] = result;
            }

            return result;
        }

        private void ClearBodyActions()
        {
            lock (_actionsLock)
            {
                _bodyActions.Clear();
            }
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
            return GetBodyActions(body).FileName;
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
            ulong hash = UopNameHasher.HashAnimationFrame(body, resolved);

            if (!_hashTable.TryGetValue(hash, out var entry))
            {
                return null;
            }

            bool flip = direction > 4;
            int readDir = direction <= 4 ? direction : direction - ((direction - 4) * 2);

            AnimationFrame[] frames;
            lock (_entryLock)
            {
                if (!TryGetEntryData(hash, entry, out ReadOnlySpan<byte> data))
                {
                    return null;
                }

                _palette ??= new ushort[AnimationStore.PaletteCapacity];
                frames = ParseUopFrames(data, readDir, flip, _palette);
            }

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
                    if (frame?.HasImage == true && frame != AnimationFrame.Empty)
                    {
                        frame.ApplyHue(hueObj, onlyGray);
                    }
                }
            }

            AnimationFrame[] result = firstFrame && frames.Length > 1
                ? new[] { frames[0] }
                : frames;

            _cache.Set(cacheKey, result);

            return result;
        }

        /// <summary>
        /// The decoded bytes of the entry named <paramref name="hash"/>: the kept entry when it is that one,
        /// otherwise read and decoded into a pooled buffer that becomes the kept entry. Call under
        /// <see cref="_entryLock"/>; the span is valid until the next call.
        /// </summary>
        private bool TryGetEntryData(ulong hash, UopEntry entry, out ReadOnlySpan<byte> data)
        {
            if (_entryBuffer != null && _entryHash == hash)
            {
                data = _entryBuffer.AsSpan(0, _entryLength);
                return true;
            }

            data = default;

            int idx = entry.FileIndex;
            if (idx < 0 || idx >= _uopFiles.Length || _uopFiles[idx] == null)
            {
                return false;
            }

            FileStream fileStream = _uopFiles[idx];
            int size = entry.CompressedSize;
            byte[] stored = ArrayPool<byte>.Shared.Rent(size);

            lock (fileStream)
            {
                fileStream.Seek(entry.Position, SeekOrigin.Begin);
                int read = fileStream.Read(stored, 0, size);

                // A payload the file cuts short reads as far as the file goes and leaves the rest zero.
                stored.AsSpan(read, size - read).Clear();
            }

            if (entry.CompressionFlag == 0)
            {
                SetEntry(hash, stored, size);
                data = stored.AsSpan(0, size);
                return true;
            }

            bool inflatedOk = TryInflate(stored.AsSpan(0, size), entry.DecompressedSize, out byte[] inflated, out int inflatedLength);
            ArrayPool<byte>.Shared.Return(stored);
            if (!inflatedOk)
            {
                return false;
            }

            if (entry.CompressionFlag == (int)CompressionFlag.Mythic)
            {
                // Flag 3 is zlib wrapped around a Mythic stream, the same layering gumpart uses. No shipped
                // AnimationFrame*.uop uses it, but ignoring it hands Mythic bytes to the frame parser as pixels.
                bool mythicOk = TryDecodeMythic(inflated.AsSpan(0, inflatedLength), out byte[] mythic, out int mythicLength);
                ArrayPool<byte>.Shared.Return(inflated);
                if (!mythicOk)
                {
                    return false;
                }

                inflated = mythic;
                inflatedLength = mythicLength;
            }

            SetEntry(hash, inflated, inflatedLength);
            data = inflated.AsSpan(0, inflatedLength);
            return true;
        }

        /// <summary>
        /// Inflates a zlib entry straight into a pooled buffer of its declared decompressed size. A size the
        /// table gets wrong, or a stream that does not end cleanly, goes through the stream decoder instead,
        /// which keeps whatever the stream yields.
        /// </summary>
        private bool TryInflate(ReadOnlySpan<byte> compressed, int declaredLength, out byte[] buffer, out int length)
        {
            // Deflate cannot expand past about 1032:1: a declared size beyond that is wrong, and not rented.
            if (declaredLength > 0 && declaredLength <= compressed.Length * 1032L)
            {
                buffer = ArrayPool<byte>.Shared.Rent(declaredLength);
                _decoder ??= new ZLibDecoder();
                if (UopUtils.TryInflate(compressed, buffer.AsSpan(0, declaredLength), out length, _decoder))
                {
                    return true;
                }

                ArrayPool<byte>.Shared.Return(buffer);
            }

            (bool ok, byte[] data) = UopUtils.Decompress(compressed.ToArray(), declaredLength);
            if (!ok)
            {
                buffer = null;
                length = 0;
                return false;
            }

            buffer = ArrayPool<byte>.Shared.Rent(data.Length);
            data.CopyTo(buffer, 0);
            length = data.Length;
            return true;
        }

        private static bool TryDecodeMythic(ReadOnlySpan<byte> source, out byte[] buffer, out int length)
        {
            buffer = null;
            length = 0;

            uint mythicLength = MythicDecompress.PeekDecompressedLength(source);
            if (mythicLength == 0 || mythicLength > int.MaxValue)
            {
                return false;
            }

            byte[] mythic = ArrayPool<byte>.Shared.Rent((int)mythicLength);
            if (!MythicDecompress.TryDecompress(source, mythic.AsSpan(0, (int)mythicLength), out _))
            {
                ArrayPool<byte>.Shared.Return(mythic);
                return false;
            }

            buffer = mythic;
            length = (int)mythicLength;
            return true;
        }

        private static AnimationFrame[] ParseUopFrames(ReadOnlySpan<byte> data, int direction, bool flip, ushort[] palette)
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

            // Every header is read here first, so a table the data cuts short fails before any frame is decoded.
            int filledCount = 0;
            FilledFrames walk = new FilledFrames(data, (int)dataStart, frameCount);
            while (walk.MoveNext())
            {
                filledCount++;
            }

            int realFrameCount = (int)Math.Round(filledCount / (float)_maxDirections);
            if (realFrameCount <= 0)
            {
                return null;
            }

            // The frames of the direction: the run of entries from its first one up to the first entry of a
            // later direction.
            int resultCount = 0;
            walk = new FilledFrames(data, (int)dataStart, frameCount);
            while (walk.MoveNext())
            {
                int frameDir = (walk.FrameId - 1) / realFrameCount;
                if (frameDir < direction)
                {
                    continue;
                }

                if (frameDir > direction)
                {
                    break;
                }

                resultCount++;
            }

            if (resultCount == 0)
            {
                return null;
            }

            AnimationFrame[] result = new AnimationFrame[resultCount];
            int next = 0;
            walk = new FilledFrames(data, (int)dataStart, frameCount);
            while (walk.MoveNext() && next < resultCount)
            {
                int frameDir = (walk.FrameId - 1) / realFrameCount;
                if (frameDir < direction)
                {
                    continue;
                }

                if (frameDir > direction)
                {
                    break;
                }

                if (walk.Position == 0)
                {
                    result[next++] = AnimationFrame.Empty;
                    continue;
                }

                reader.Seek(walk.Position + walk.PixelOffset);

                // Palette is ARGB1555 stored with bit 15 cleared; set alpha bit on all non-zero entries.
                // Index 0 stays 0 (transparent); all others get bit 15 set to make them opaque.
                for (int i = 0; i < AnimationStore.PaletteCapacity; i++)
                {
                    ushort raw = reader.ReadUInt16();
                    palette[i] = raw == 0 ? (ushort)0 : (ushort)(raw | 0x8000);
                }

                result[next++] = new AnimationFrame(palette, data, reader.Position, flip);
            }

            return result;
        }

        /// <summary>
        /// The frame headers of a UOP entry in table order, with a placeholder (position 0, offset 0) for
        /// every frame id missing between two headers.
        /// </summary>
        private ref struct FilledFrames
        {
            private SpanReader _reader;
            private int _headersLeft;
            private int _lastId;
            private bool _pending;
            private long _pendingPosition;
            private ushort _pendingId;
            private uint _pendingOffset;

            public FilledFrames(ReadOnlySpan<byte> data, int dataStart, int frameCount)
            {
                _reader = new SpanReader(data);
                _reader.Seek(dataStart);
                _headersLeft = frameCount;
                _lastId = 1;
                _pending = false;
                _pendingPosition = 0;
                _pendingId = 0;
                _pendingOffset = 0;
                Position = 0;
                FrameId = 0;
                PixelOffset = 0;
            }

            /// <summary>Where the header starts in the entry; 0 for a placeholder.</summary>
            public long Position { get; private set; }

            public ushort FrameId { get; private set; }

            public uint PixelOffset { get; private set; }

            public bool MoveNext()
            {
                if (!_pending)
                {
                    if (_headersLeft == 0)
                    {
                        return false;
                    }

                    _headersLeft--;
                    _pendingPosition = _reader.Position;
                    _reader.ReadUInt16(); // group
                    _pendingId = _reader.ReadUInt16();
                    _reader.ReadInt64(); // unknown
                    _pendingOffset = _reader.ReadUInt32();
                    _pending = true;
                }

                if (_pendingId - _lastId > 1)
                {
                    _lastId++;
                    Position = 0;
                    FrameId = (ushort)_lastId;
                    PixelOffset = 0;
                    return true;
                }

                Position = _pendingPosition;
                FrameId = _pendingId;
                PixelOffset = _pendingOffset;
                _lastId = _pendingId;
                _pending = false;
                return true;
            }
        }

    }
}
