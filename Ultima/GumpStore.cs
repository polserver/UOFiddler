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
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Ultima.Caching;
using Ultima.Helpers;
using Ultima.Uop;

namespace Ultima
{
    /// <summary>
    /// The gumps of one <see cref="UltimaClient"/> (gumpart.mul or gumpartLegacyMUL.uop), with its read
    /// cache and unsaved edits. The index is read when the store is created.
    /// </summary>
    public sealed class GumpStore : IGumpStore, IDisposable
    {
        /// <summary>
        /// Upper bound of the gump id space we build UOP name hashes for. 7.0.98.1 and later ship the
        /// eight odd ids 69971..69985 above the old 0xFFFF ceiling; 7.0.65.4 and older stop at 61458.
        /// </summary>
        private const int _maxGumpIndex = 0x12000;

        /// <summary>
        /// Row count every shipped Gumpidx.mul has, and the floor <see cref="Save"/> writes out.
        /// <see cref="_maxGumpIndex"/> is a lookup bound, not a file length.
        /// </summary>
        private const int _defaultIdxEntryCount = 0x10000;

        private readonly ClientFiles _files;
        private readonly Func<VerdataPatches> _verdata;
        private readonly ClientOptions _options;
        private FileIndex _fileIndex;
        private bool _disposed;

        // LRU read cache replaces the old Bitmap[_fileIndex.IndexLength].
        // User edits go in _replaced (below) and are never evicted.
        private readonly LruBitmapCache _cache;
        private readonly Dictionary<int, Bitmap> _replaced = new Dictionary<int, Bitmap>();
        private bool[] _removed;
        private readonly Dictionary<int, bool> _patched = new Dictionary<int, bool>();
        // Indexes edited since load or since the last save.
        private readonly ModifiedIndexTracker _modified = new ModifiedIndexTracker();


        // Authoritative id range — what _cache.Length used to be before the
        // LRU swap. Sourced from the FileIndex when available, falls back to
        // _maxGumpIndex (the gump id space ceiling) when no client is configured.
        private int _indexLength;

        private const byte _contentUnknown = 0;
        private const byte _contentEmpty = 1;
        private const byte _contentPresent = 2;

        /// <summary>
        /// Per id answer to "does this entry contain a drawable gump", filled in on demand.
        /// </summary>
        /// <remarks>
        /// A stored entry carries its real width/height in the index; a compressed one does not, so
        /// <see cref="FileIndex"/> parks the "dimensions unknown" sentinel 0x0FFFFFFF there, which reads
        /// back as 0x0FFF x 0xFFFF - non zero, therefore "valid". EA ships 0x0 placeholder gumps
        /// (29, 33, 34, 37, 47, 49, 98 ...), so on a compressed client those listed and failed to draw.
        /// </remarks>
        private byte[] _contentState;

        /// <summary>
        /// Compressed bytes read when probing an entry for content - enough to inflate its first few
        /// output bytes, rather than the whole entry.
        /// </summary>
        private const int _contentPeekWindow = 4096;

        public GumpStore(ClientFiles files, Func<VerdataPatches> verdata, ClientOptions options)
        {
            ArgumentNullException.ThrowIfNull(files);
            ArgumentNullException.ThrowIfNull(verdata);
            ArgumentNullException.ThrowIfNull(options);

            _files = files;
            _verdata = verdata;
            _options = options;
            _cache = new LruBitmapCache(options.CacheCapacityGumps);
            LoadIndex();
        }

        /// <summary>
        /// Opens the index and sizes the id-range state. An unreadable file loads as no gumps, so
        /// reads return nothing instead of throwing.
        /// </summary>
        private void LoadIndex()
        {
            try
            {
                _fileIndex?.Dispose();
                _fileIndex = new FileIndex(
                    _files, _verdata, "Gumpidx.mul", "Gumpart.mul", "gumpartLegacyMUL.uop", _maxGumpIndex, 12, ".tga", -1, true);
                _indexLength = _fileIndex.IndexLength > 0 ? (int)_fileIndex.IndexLength : _maxGumpIndex;
            }
            catch
            {
                _fileIndex = FileIndex.CreateEmpty();
                _indexLength = _maxGumpIndex;
            }

            _removed = new bool[_indexLength];
            _contentState = new byte[_indexLength];
        }

        /// <summary>
        /// Override the LRU cap for the Gumps read cache. See
        /// <see cref="ClientOptions.CacheCapacityGumps"/> for the default.
        /// </summary>
        public void SetCacheCapacity(int capacity)
        {
            _cache.SetCapacity(capacity);
        }

        /// <summary>
        /// ReReads gumpart
        /// </summary>
        public void Reload()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            LoadIndex();
            _cache.Clear();
            _replaced.Clear();
            _patched.Clear();
            _modified.Clear();
        }

        public int GetCount()
        {
            return _indexLength;
        }

        /// <summary>
        /// Replaces Gump <see cref="_replaced"/>
        /// </summary>
        /// <param name="index"></param>
        /// <param name="bmp"></param>
        public void ReplaceGump(int index, Bitmap bmp)
        {
            _replaced[index] = bmp;
            _cache.Remove(index);
            _removed[index] = false;
            _patched.Remove(index);
            _contentState[index] = _contentPresent;
            _modified.Mark(index);
        }

        /// <summary>
        /// Removes Gumpindex <see cref="_removed"/>
        /// </summary>
        /// <param name="index"></param>
        public void RemoveGump(int index)
        {
            _removed[index] = true;
            _modified.Mark(index);
        }

        /// <summary>
        /// Tests if the Gump at <paramref name="index"/> was replaced or removed since the gumps were
        /// loaded or last saved.
        /// </summary>
        public bool IsModified(int index)
        {
            return _modified.IsMarked(index);
        }

        /// <summary>
        /// True if the gump is replaced or removed in memory, so <see cref="GetRawGump"/> no longer
        /// matches it. Unlike <see cref="IsModified"/>, a save doesn't clear it.
        /// </summary>
        public bool IsEditedInMemory(int index)
        {
            return index >= 0 && index < _indexLength && (_removed[index] || _replaced.ContainsKey(index));
        }

        /// <summary>
        /// Number of Gumps edited since the gumps were loaded or last saved.
        /// </summary>
        public int ModifiedCount => _modified.Count;

        /// <summary>
        /// Drops every modified mark without touching the edits themselves.
        /// </summary>
        public void ClearModified()
        {
            _modified.Clear();
        }

        /// <summary>
        /// Tests if index is defined
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public bool IsValidIndex(int index)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (_fileIndex == null)
            {
                return false;
            }

            if (index < 0 || index > _indexLength - 1)
            {
                return false;
            }

            if (_removed[index])
            {
                return false;
            }

            if (_replaced.ContainsKey(index) || _cache.TryGet(index, out _))
            {
                return true;
            }

            if (!_fileIndex.Valid(index, out int _, out int extra, out bool _))
            {
                return false;
            }

            if (extra == -1)
            {
                return false;
            }

            byte state = _contentState[index];
            if (state != _contentUnknown)
            {
                return state == _contentPresent;
            }

            return ProbeContent(index, extra);
        }

        /// <summary>
        /// Works out once, and remembers, whether an entry actually holds a drawable gump.
        /// See <see cref="_contentState"/> for why the index alone cannot answer this.
        /// </summary>
        private bool ProbeContent(int index, int packedExtra)
        {
            if (!_fileIndex.TryGetEntry(index, out Entry6D entry) || entry.Lookup < 0)
            {
                _contentState[index] = _contentEmpty;
                return false;
            }

            // The index can answer for stored and verdata patched entries. For zlib it still can: the
            // payload is the eight byte width/height header plus pixels, so a declared length of eight or
            // less is a 0x0 gump. Mythic cannot - there DecompressedLength is the inner stream length.
            // -1 is the unused entry filler, not a patch - it carries the same high bit.
            bool verdataPatched = entry.Length != -1 && (entry.Length & (1 << 31)) != 0;

            if (verdataPatched || entry.Flag == CompressionFlag.None)
            {
                bool stored = ((packedExtra >> 16) & 0xFFFF) > 0 && (packedExtra & 0xFFFF) > 0;
                _contentState[index] = stored ? _contentPresent : _contentEmpty;
                return stored;
            }

            if (entry.Flag == CompressionFlag.Zlib && entry.DecompressedLength <= 8)
            {
                _contentState[index] = _contentEmpty;
                return false;
            }

            if (!_fileIndex.TryRead(index, out FileIndex.EntryBytes bytes))
            {
                return false;
            }

            bool? present;
            using (bytes)
            {
                present = CompressedEntryHasContent(bytes, index);
            }
            if (present == null)
            {
                // Unreadable, not empty: leave the state unknown so a later call retries.
                return false;
            }

            _contentState[index] = present.Value ? _contentPresent : _contentEmpty;

            return present.Value;
        }

        /// <summary>
        /// Inflates just the head of a compressed entry to find out whether it has any pixels. Null means
        /// the entry could not be read, which is not the same answer as an empty gump and is not cached.
        /// </summary>
        private unsafe bool? CompressedEntryHasContent(in FileIndex.EntryBytes bytes, int index)
        {
            int length = bytes.Length;
            if (length <= 0)
            {
                return false;
            }

            int toRead = Math.Min(length, _contentPeekWindow);

            try
            {
                ReadOnlySpan<byte> head = bytes.GetBytes(0, toRead);

                fixed (byte* source = head)
                {
                    using var compressed = new UnmanagedMemoryStream(source, toRead);
                    return HasContent(compressed, bytes.Entry.Flag, index);
                }
            }
            catch (EndOfStreamException)
            {
                // Runs off the end of the file - a permanent property of it.
                return false;
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException)
            {
                // Locked or gone. Say nothing rather than remember a wrong answer.
                return null;
            }
            catch (Exception)
            {
                // Corrupt payload - nothing drawable either way.
                return false;
            }
        }

        /// <summary>
        /// Reads the head of the zlib stream in <paramref name="compressed"/>: false for a 0x0 gump. Throws
        /// on a truncated or corrupt stream.
        /// </summary>
        private bool HasContent(Stream compressed, CompressionFlag flag, int index)
        {
            using (var zlib = new ZLibStream(compressed, CompressionMode.Decompress))
            {
                if (flag == CompressionFlag.Mythic)
                {
                    // Layered zlib(mythic(payload)). The Mythic header carries its own decompressed length, so a
                    // payload of only the eight byte width/height header is a 0x0 gump.
                    Span<byte> mythicHeader = stackalloc byte[4];
                    zlib.ReadExactly(mythicHeader);

                    return MythicDecompress.PeekDecompressedLength(mythicHeader) > 8;
                }

                Span<byte> head = stackalloc byte[8];
                zlib.ReadExactly(head);

                int width = head[0] | (head[1] << 8) | (head[2] << 16) | (head[3] << 24);
                int height = head[4] | (head[5] << 8) | (head[6] << 16) | (head[7] << 24);

                if (width <= 0 || height <= 0)
                {
                    return false;
                }

                _fileIndex.CacheDimensions(index, width, height);

                return true;
            }
        }

        public byte[] GetRawGump(int index, out int width, out int height)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            width = -1;
            height = -1;

            if (!_fileIndex.TryRead(index, out FileIndex.EntryBytes bytes))
            {
                return null;
            }

            using (bytes)
            {
                return GetRawGump(bytes, index, out width, out height);
            }
        }

        private byte[] GetRawGump(in FileIndex.EntryBytes bytes, int index, out int width, out int height)
        {
            width = -1;
            height = -1;

            Entry6D entry = bytes.Entry;
            if (entry.Extra1 == -1)
            {
                return null;
            }

            // Compressed UOPs
            if (entry.Flag >= CompressionFlag.Zlib)
            {
                if (bytes.Patched)
                {
                    throw new InvalidOperationException("Verdata.mul is not supported for compressed UOP");
                }

                int compLen = entry.Length;
                int decSize = entry.DecompressedLength;
                if (decSize <= 8)
                {
                    return null;
                }

                byte[] zlibBuf = ArrayPool<byte>.Shared.Rent(decSize);
                byte[] mythicBuf = null;
                try
                {
                    if (!UopUtils.TryDecompressInto(bytes.GetBytes(0, compLen), zlibBuf, out int zlibLen))
                    {
                        return null;
                    }

                    byte[] payload;
                    int payloadLength;

                    if (entry.Flag == CompressionFlag.Mythic)
                    {
                        uint mythicLen = MythicDecompress.PeekDecompressedLength(zlibBuf.AsSpan(0, zlibLen));
                        if (mythicLen <= 8 || mythicLen > int.MaxValue)
                        {
                            return null;
                        }

                        mythicBuf = ArrayPool<byte>.Shared.Rent((int)mythicLen);
                        if (!MythicDecompress.TryDecompress(
                                zlibBuf.AsSpan(0, zlibLen), mythicBuf.AsSpan(0, (int)mythicLen), out _))
                        {
                            return null;
                        }

                        payload = mythicBuf;
                        payloadLength = (int)mythicLen;
                    }
                    else
                    {
                        payload = zlibBuf;
                        payloadLength = zlibLen;
                    }

                    width = (payload[3] << 24) | (payload[2] << 16) | (payload[1] << 8) | payload[0];
                    height = (payload[7] << 24) | (payload[6] << 16) | (payload[5] << 8) | payload[4];

                    if (width <= 0 || height <= 0)
                    {
                        _contentState[index] = _contentEmpty;
                        return null;
                    }

                    _fileIndex.CacheDimensions(index, width, height);
                    _contentState[index] = _contentPresent;

                    // Returned array holds the payload without the 8-byte header.
                    int resultLen = payloadLength - 8;
                    byte[] result = new byte[resultLen];
                    Buffer.BlockCopy(payload, 8, result, 0, resultLen);

                    return result;
                }
                finally
                {
                    if (mythicBuf != null)
                    {
                        ArrayPool<byte>.Shared.Return(mythicBuf);
                    }

                    ArrayPool<byte>.Shared.Return(zlibBuf);
                }
            }

            width = entry.Extra1;
            height = entry.Extra2;

            if (width <= 0 || height <= 0)
            {
                return null;
            }

            return bytes.GetBytes().ToArray();
        }

        /// <summary>
        /// Returns Bitmap of index and applies Hue
        /// </summary>
        /// <param name="index"></param>
        /// <param name="hue"></param>
        /// <param name="onlyHueGrayPixels"></param>
        /// <param name="patched"></param>
        /// <returns></returns>
        public Bitmap GetGump(int index, Hue hue, bool onlyHueGrayPixels, out bool patched)
        {
            // Decode through the regular path so this overload inherits the index/removed/
            // replaced checks and the UOP (zlib / Mythic) handling. The previous hand-rolled
            // RLE decoder here still used the legacy Seek overload, so it walked compressed
            // UOP bytes as if they were raw RLE and ran the pixel pointer off the buffer.
            Bitmap gump = GetGump(index, out patched);

            if (gump == null)
            {
                return null;
            }

            if (hue == null)
            {
                return gump;
            }

            // GetGump can hand back a cached or replaced instance, so hue a private copy.
            var hued = gump.Clone(new Rectangle(0, 0, gump.Width, gump.Height), gump.PixelFormat);

            hue.ApplyTo(hued, onlyHueGrayPixels);

            return hued;
        }

        /// <summary>
        /// Returns Bitmap of index
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public Bitmap GetGump(int index)
        {
            return GetGump(index, out bool _);
        }

        /// <summary>
        /// Decodes a gump into a caller-supplied pixel buffer. Lets the caller
        /// reuse a single shared destination across many decodes (e.g. a
        /// listview rendering thumbnails) instead of paying the per-call
        /// `new Bitmap(...)` + GDI handle + LockBits cost.
        ///
        /// `destination` must be at least <paramref name="width"/> *
        /// <paramref name="height"/> ushorts; the buffer is filled with
        /// Format16bppArgb1555 pixels. Returns false if the gump is missing,
        /// removed, the entry has invalid dimensions, or the buffer is too
        /// small. width / height are out parameters and are filled even when
        /// the buffer is too small, so callers can resize and retry.
        ///
        /// Cache semantics: this method does not write to or read from
        /// _cache — every call decodes from disk. Use GetGump when you want
        /// the standard bitmap cache.
        /// </summary>
        public unsafe bool TryGetGumpPixels(int index, Span<ushort> destination, out int width, out int height, out bool patched)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            width = 0;
            height = 0;
            patched = _patched.ContainsKey(index) && _patched[index];

            if (index < 0 || index > _indexLength - 1)
            {
                return false;
            }

            if (_removed[index])
            {
                return false;
            }

            if (!_fileIndex.TryRead(index, out FileIndex.EntryBytes bytes))
            {
                patched = false;
                return false;
            }

            using (bytes)
            {
                patched = bytes.Patched;
                return TryGetGumpPixels(bytes, index, destination, out width, out height);
            }
        }

        private unsafe bool TryGetGumpPixels(in FileIndex.EntryBytes bytes, int index, Span<ushort> destination,
            out int width, out int height)
        {
            width = 0;
            height = 0;

            Entry6D entry = bytes.Entry;
            if (entry.Extra1 == -1)
            {
                return false;
            }

            if (bytes.Patched)
            {
                _patched[index] = true;
            }

            byte[] zlibBuf = null;
            byte[] mythicBuf = null;
            try
            {
                ReadOnlySpan<byte> data = bytes.GetBytes();
                width = entry.Extra1;
                height = entry.Extra2;

                if (entry.Flag >= CompressionFlag.Zlib)
                {
                    int decSize = entry.DecompressedLength;
                    if (decSize <= 8)
                    {
                        return false;
                    }

                    zlibBuf = ArrayPool<byte>.Shared.Rent(decSize);
                    if (!UopUtils.TryDecompressInto(data, zlibBuf, out int zlibLen))
                    {
                        return false;
                    }

                    if (entry.Flag == CompressionFlag.Mythic)
                    {
                        uint mythicLen = MythicDecompress.PeekDecompressedLength(zlibBuf.AsSpan(0, zlibLen));
                        if (mythicLen <= 8 || mythicLen > int.MaxValue)
                        {
                            return false;
                        }

                        mythicBuf = ArrayPool<byte>.Shared.Rent((int)mythicLen);
                        if (!MythicDecompress.TryDecompress(
                                zlibBuf.AsSpan(0, zlibLen), mythicBuf.AsSpan(0, (int)mythicLen), out _))
                        {
                            return false;
                        }

                        data = mythicBuf.AsSpan(0, (int)mythicLen);
                    }
                    else
                    {
                        data = zlibBuf.AsSpan(0, zlibLen);

                        // A payload shorter than its 8-byte header has nothing to draw.
                        if (zlibLen < 8)
                        {
                            return false;
                        }
                    }

                    // Header: 4-byte width then 4-byte height (little-endian), pixel data at offset 8.
                    width = data[0] | (data[1] << 8) | (data[2] << 16) | (data[3] << 24);
                    height = data[4] | (data[5] << 8) | (data[6] << 16) | (data[7] << 24);
                    data = data.Slice(8);

                    if (width > 0 && height > 0)
                    {
                        _fileIndex.CacheDimensions(index, width, height);
                        _contentState[index] = _contentPresent;
                    }
                    else
                    {
                        _contentState[index] = _contentEmpty;
                    }
                }

                if (width <= 0 || height <= 0 || destination.Length < width * height)
                {
                    return false;
                }

                fixed (ushort* destPtr = destination)
                {
                    return GumpCodec.DecodeRle(data, destPtr, width, height, width);
                }
            }
            finally
            {
                if (mythicBuf != null)
                {
                    ArrayPool<byte>.Shared.Return(mythicBuf);
                }
                if (zlibBuf != null)
                {
                    ArrayPool<byte>.Shared.Return(zlibBuf);
                }
            }
        }

        /// <summary>
        /// Returns the dimensions of a gump without decoding pixel data.
        /// Cheaper than TryGetGumpPixels when the caller only needs to size a
        /// destination buffer. For UOP-compressed entries we still have to
        /// decompress to recover width/height — those are paid for on the
        /// first hit and cached via entry.Extra1/Extra2.
        /// </summary>
        public bool TryGetGumpDimensions(int index, out int width, out int height)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            width = 0;
            height = 0;
            if (index < 0 || index >= _indexLength || _fileIndex.FileAccessor == null)
            {
                return false;
            }

            if (!_fileIndex.TryGetEntry(index, out Entry6D entry) || entry.Lookup < 0 || entry.Extra1 == -1)
            {
                return false;
            }

            // For uncompressed entries the index already knows width/height.
            if (entry.Flag < CompressionFlag.Zlib)
            {
                width = entry.Extra1;
                height = entry.Extra2;
                return width > 0 && height > 0;
            }

            // Compressed entries need a one-shot decode to recover dims.
            // Falls through to TryGetGumpPixels with a 0-length destination
            // which returns false but populates width/height.
            return TryGetGumpPixels(index, Span<ushort>.Empty, out width, out height, out _);
        }

        /// <summary>
        /// Returns Bitmap of index and if verdata patched
        /// </summary>
        /// <param name="index"></param>
        /// <param name="patched"></param>
        /// <returns></returns>
        public unsafe Bitmap GetGump(int index, out bool patched)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            patched = _patched.ContainsKey(index) && _patched[index];

            if (index < 0 || index > _indexLength - 1)
            {
                return null;
            }

            if (_removed[index])
            {
                return null;
            }

            if (_replaced.TryGetValue(index, out Bitmap replaced))
            {
                return replaced;
            }

            if (_cache.TryGet(index, out Bitmap cached))
            {
                return cached;
            }

            return ReadGump(index, _options.CacheData, ref patched);
        }

        /// <summary>
        /// Decodes gump <paramref name="index"/> from the file, caching it only when <paramref name="cache"/>
        /// is true. <paramref name="patched"/> is set as <see cref="GetGump(int, out bool)"/> sets it.
        /// </summary>
        private Bitmap ReadGump(int index, bool cache, ref bool patched)
        {
            if (!_fileIndex.TryRead(index, out FileIndex.EntryBytes bytes))
            {
                patched = false;
                return null;
            }

            using (bytes)
            {
                patched = bytes.Patched;
                return DecodeGump(bytes, index, cache);
            }
        }

        /// <summary>
        /// The bitmap a save writes for gump <paramref name="index"/> (in range), as <see cref="GetGump(int)"/>
        /// returns it: null when removed, else the replaced or cached instance. Any other gump is decoded
        /// without caching it and also returned in <paramref name="decoded"/>, which the caller disposes;
        /// caching every gump a save reads would flush the read cache and leave each evicted bitmap undisposed.
        /// </summary>
        private Bitmap GetForSave(int index, out Bitmap decoded)
        {
            decoded = null;

            if (_removed[index])
            {
                return null;
            }

            if (_replaced.TryGetValue(index, out Bitmap bmp) || _cache.TryGet(index, out bmp))
            {
                return bmp;
            }

            bool patched = false;
            decoded = ReadGump(index, false, ref patched);
            return decoded;
        }

        private unsafe Bitmap DecodeGump(in FileIndex.EntryBytes bytes, int index, bool cache)
        {
            Entry6D entry = bytes.Entry;
            if (entry.Extra1 == -1)
            {
                return null;
            }

            if (bytes.Patched)
            {
                _patched[index] = true;
            }

            byte[] zlibBuf = null;
            byte[] mythicBuf = null;
            try
            {
                ReadOnlySpan<byte> data = bytes.GetBytes();

                uint width = (uint)entry.Extra1;
                uint height = (uint)entry.Extra2;

                // Compressed UOPs
                if (entry.Flag >= CompressionFlag.Zlib)
                {
                    int decSize = entry.DecompressedLength;
                    if (decSize <= 8)
                    {
                        return null;
                    }

                    zlibBuf = ArrayPool<byte>.Shared.Rent(decSize);
                    if (!UopUtils.TryDecompressInto(data, zlibBuf, out int zlibLen))
                    {
                        return null;
                    }

                    if (entry.Flag == CompressionFlag.Mythic)
                    {
                        uint mythicLen = MythicDecompress.PeekDecompressedLength(zlibBuf.AsSpan(0, zlibLen));
                        if (mythicLen <= 8 || mythicLen > int.MaxValue)
                        {
                            return null;
                        }

                        mythicBuf = ArrayPool<byte>.Shared.Rent((int)mythicLen);
                        if (!MythicDecompress.TryDecompress(
                                zlibBuf.AsSpan(0, zlibLen), mythicBuf.AsSpan(0, (int)mythicLen), out _))
                        {
                            return null;
                        }

                        data = mythicBuf.AsSpan(0, (int)mythicLen);
                    }
                    else
                    {
                        data = zlibBuf.AsSpan(0, zlibLen);

                        // A payload shorter than its 8-byte header has nothing to draw.
                        if (zlibLen < 8)
                        {
                            return null;
                        }
                    }

                    width = (uint)(data[0] | (data[1] << 8) | (data[2] << 16) | (data[3] << 24));
                    height = (uint)(data[4] | (data[5] << 8) | (data[6] << 16) | (data[7] << 24));
                    data = data.Slice(8);

                    if (width > 0 && height > 0 && width <= 0xFFFF && height <= 0xFFFF)
                    {
                        _fileIndex.CacheDimensions(index, (int)width, (int)height);
                        _contentState[index] = _contentPresent;
                    }
                    else
                    {
                        _contentState[index] = _contentEmpty;
                    }
                }

                if (width <= 0 || height <= 0)
                {
                    return null;
                }

                if (width > 0xFFFF || height > 0xFFFF)
                {
                    return null;
                }

                try
                {
                    var bmp = new Bitmap((int)width, (int)height, PixelFormat.Format16bppArgb1555);
                    BitmapData bd = bmp.LockBits(
                        new Rectangle(0, 0, (int)width, (int)height), ImageLockMode.WriteOnly, PixelFormat.Format16bppArgb1555);

                    bool decoded;
                    try
                    {
                        decoded = GumpCodec.DecodeRle(data, (ushort*)bd.Scan0, (int)width, (int)height, bd.Stride >> 1);
                    }
                    finally
                    {
                        bmp.UnlockBits(bd);
                    }

                    if (!decoded)
                    {
                        bmp.Dispose();
                        return null;
                    }

                    if (cache)
                    {
                        _cache.Set(index, bmp);
                    }

                    return bmp;
                }
                catch (Exception)
                {
                    // ignored
                    return null;
                }
            }
            finally
            {
                if (mythicBuf != null)
                {
                    ArrayPool<byte>.Shared.Return(mythicBuf);
                }

                if (zlibBuf != null)
                {
                    ArrayPool<byte>.Shared.Return(zlibBuf);
                }
            }
        }

        /// <summary>
        /// Preloads all gumps in parallel, populating the LRU bitmap cache.
        /// Workers read the mapped .uop / .mul without a shared stream position, so the
        /// expensive part — zlib + Mythic decompression and RLE decode — runs
        /// concurrently across CPU cores. Per-bitmap work is unchanged; only
        /// the orchestration is parallel.
        ///
        /// Set <paramref name="parallelism"/> to 0 to use ProcessorCount.
        /// <paramref name="progressCallback"/> is invoked from worker threads
        /// with the cumulative count of completed gumps; the caller is
        /// responsible for marshalling to the UI thread if needed.
        /// </summary>
        public void PreloadParallel(int parallelism, Action<int> progressCallback)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (_fileIndex?.FileAccessor == null)
            {
                return;
            }

            string mulPath = _fileIndex.MulPath;
            if (string.IsNullOrEmpty(mulPath) || !File.Exists(mulPath))
            {
                return;
            }

            int total = _indexLength;
            if (total <= 0)
            {
                return;
            }

            if (parallelism <= 0)
            {
                parallelism = Environment.ProcessorCount;
            }

            int done = 0;
            int reportEvery = Math.Max(1, total / 200);

            var options = new ParallelOptions { MaxDegreeOfParallelism = parallelism };

            Parallel.For(
                0, total, options,
                index =>
                {
                    DecodeAndCacheOne(index);

                    // Each count is handed out once, so every reportEvery-th one reports exactly once.
                    int doneNow = Interlocked.Increment(ref done);
                    if (progressCallback != null && doneNow % reportEvery == 0)
                    {
                        progressCallback(doneNow);
                    }
                });

            progressCallback?.Invoke(total);
        }

        private unsafe void DecodeAndCacheOne(int index)
        {
            if (_removed[index] || _replaced.ContainsKey(index))
            {
                return;
            }

            // Cheap precheck — if the cache already has it (e.g. from a prior
            // single-shot GetGump), don't redecode.
            if (_cache.TryGet(index, out _))
            {
                return;
            }

            // Read once: Reload swaps the index, and a lease keeps this one's mapping alive until done.
            FileIndex fileIndex = _fileIndex;
            if (!fileIndex.TryGetEntry(index, out Entry6D entry) || entry.Lookup < 0 || entry.Extra1 == -1)
            {
                return;
            }

            // Negative length: unused entry or verdata patch, which GetGump reads from verdata.mul.
            if (entry.Length <= 0)
            {
                return;
            }

            byte[] zlibBuf = null;
            byte[] mythicBuf = null;
            FileIndex.EntryBytes bytes = default;
            try
            {
                if (!fileIndex.TryRead(index, out bytes))
                {
                    return;
                }

                entry = bytes.Entry;
                ReadOnlySpan<byte> data = bytes.GetBytes();
                uint width = (uint)entry.Extra1;
                uint height = (uint)entry.Extra2;

                if (entry.Flag >= CompressionFlag.Zlib)
                {
                    int decSize = entry.DecompressedLength;
                    if (decSize <= 8)
                    {
                        return;
                    }

                    zlibBuf = ArrayPool<byte>.Shared.Rent(decSize);
                    if (!UopUtils.TryDecompressInto(data, zlibBuf, out int zlibLen))
                    {
                        return;
                    }

                    if (entry.Flag == CompressionFlag.Mythic)
                    {
                        uint mythicLen = MythicDecompress.PeekDecompressedLength(zlibBuf.AsSpan(0, zlibLen));
                        if (mythicLen <= 8 || mythicLen > int.MaxValue)
                        {
                            return;
                        }

                        mythicBuf = ArrayPool<byte>.Shared.Rent((int)mythicLen);
                        if (!MythicDecompress.TryDecompress(
                                zlibBuf.AsSpan(0, zlibLen), mythicBuf.AsSpan(0, (int)mythicLen), out _))
                        {
                            return;
                        }

                        data = mythicBuf.AsSpan(0, (int)mythicLen);
                    }
                    else
                    {
                        data = zlibBuf.AsSpan(0, zlibLen);

                        // A payload shorter than its 8-byte header has nothing to draw.
                        if (zlibLen < 8)
                        {
                            return;
                        }
                    }

                    width = (uint)(data[0] | (data[1] << 8) | (data[2] << 16) | (data[3] << 24));
                    height = (uint)(data[4] | (data[5] << 8) | (data[6] << 16) | (data[7] << 24));
                    data = data.Slice(8);
                }

                if (width == 0 || height == 0 || width > 0xFFFF || height > 0xFFFF)
                {
                    return;
                }

                Bitmap bmp;
                try
                {
                    bmp = new Bitmap((int)width, (int)height, PixelFormat.Format16bppArgb1555);
                }
                catch
                {
                    return;
                }

                BitmapData bd = bmp.LockBits(
                    new Rectangle(0, 0, (int)width, (int)height), ImageLockMode.WriteOnly, PixelFormat.Format16bppArgb1555);
                bool decoded;
                try
                {
                    decoded = GumpCodec.DecodeRle(data, (ushort*)bd.Scan0, (int)width, (int)height, bd.Stride >> 1);
                }
                finally
                {
                    bmp.UnlockBits(bd);
                }

                if (!decoded)
                {
                    bmp.Dispose();
                    return;
                }

                if (_options.CacheData)
                {
                    _cache.Set(index, bmp);
                }
            }
            catch
            {
                // Skip this index; preload should not abort the whole sweep.
            }
            finally
            {
                if (mythicBuf != null)
                {
                    ArrayPool<byte>.Shared.Return(mythicBuf);
                }

                if (zlibBuf != null)
                {
                    ArrayPool<byte>.Shared.Return(zlibBuf);
                }

                bytes.Dispose();
            }
        }

        public unsafe void Save(string path, IProgress<int> progress = null)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            string idx = Path.Combine(path, "Gumpidx.mul");
            string mul = Path.Combine(path, "Gumpart.mul");

            // Three ints per entry (lookup, length, extra), written in one call at the end.
            int[] idxRecords = new int[_indexLength * 3];
            // One uint per row offset and per run: the color in the low half, the run length in the high.
            uint[] entry = ArrayPool<uint>.Shared.Rent(4096);
            try
            {
                using (FileStream fsidx = new FileStream(idx, FileMode.Create, FileAccess.Write, FileShare.Write))
                using (FileStream fsmul = new FileStream(
                    mul, FileMode.Create, FileAccess.Write, FileShare.Write, SaveBufferSize))
                {
                    int lastRealIndex = -1;
                    // Offset of the next entry in Gumpart.mul.
                    int position = 0;

                    for (int index = 0; index < _indexLength; index++)
                    {
                        progress?.Report(index + 1);
                        Bitmap bmp = GetForSave(index, out Bitmap decoded);
                        int record = index * 3;
                        if (bmp == null)
                        {
                            idxRecords[record] = -1; // lookup
                            idxRecords[record + 1] = 0; // length
                            idxRecords[record + 2] = 0; // extra
                            continue;
                        }

                        int width = bmp.Width;
                        int height = bmp.Height;
                        int words;
                        try
                        {
                            BitmapData bd = bmp.LockBits(
                                new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly,
                                PixelFormat.Format16bppArgb1555);
                            try
                            {
                                words = EncodeGump(bd, width, height, ref entry);
                            }
                            finally
                            {
                                bmp.UnlockBits(bd);
                            }
                        }
                        finally
                        {
                            decoded?.Dispose();
                        }

                        lastRealIndex = index;

                        int length = words * 4;
                        fsmul.Write(MemoryMarshal.AsBytes(entry.AsSpan(0, words)));

                        idxRecords[record] = position; // lookup
                        idxRecords[record + 1] = length;
                        idxRecords[record + 2] = (width << 16) + height;
                        position += length;
                    }

                    // Drop the sentinel rows past the last real gump. Truncate only - extending would append rows of
                    // zeroes, which read as an entry at offset 0 rather than as an unused id.
                    long rows = Math.Min(_indexLength, Math.Max(_defaultIdxEntryCount, lastRealIndex + 1));
                    fsidx.Write(MemoryMarshal.AsBytes(idxRecords.AsSpan(0, (int)(rows * 3))));
                }
            }
            finally
            {
                if (entry != null)
                {
                    ArrayPool<uint>.Shared.Return(entry);
                }
            }

            _modified.Clear();
        }

        /// <summary>
        /// The gumps are read from a gumpartLegacyMUL.uop, so a UOP save can copy untouched entries as
        /// that file stores them (see <see cref="GumpUopSaver"/>).
        /// </summary>
        internal bool IsUopBacked => _fileIndex?.FileAccessor is UopFileAccessor;

        /// <summary>
        /// The file the gumps are read from, or null.
        /// </summary>
        internal string SourcePath => _fileIndex?.MulPath;

        /// <summary>
        /// What a save writes for gump <paramref name="index"/>: nothing, the entry the client's UOP stores
        /// (when <see cref="TryOpenStoredUopEntry"/> takes it) or an entry encoded from its bitmap. The
        /// entries written are exactly those <see cref="Save"/> writes.
        /// </summary>
        internal GumpSaveSource ClassifyForSave(int index)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (index < 0 || index >= _indexLength || _removed[index])
            {
                return GumpSaveSource.Absent;
            }

            if (_replaced.TryGetValue(index, out Bitmap replaced))
            {
                return replaced == null ? GumpSaveSource.Absent : GumpSaveSource.Encoded;
            }

            if (TryOpenStoredUopEntry(index, out StoredUopEntry stored))
            {
                stored.Dispose();
                return GumpSaveSource.Stored;
            }

            Bitmap bmp = GetForSave(index, out Bitmap decoded);
            decoded?.Dispose();
            return bmp == null ? GumpSaveSource.Absent : GumpSaveSource.Encoded;
        }

        /// <summary>
        /// The entry of gump <paramref name="index"/> as the client's UOP stores it, when copying it gives a
        /// gump <see cref="GetGump(int)"/> decodes: not removed or replaced, not a verdata patch, a known
        /// compression flag, sizes that agree, and a non-empty gump. Dispose the entry when done.
        /// </summary>
        /// <remarks>
        /// A stored entry is checked in full (its width/height prefix and its RLE). A zlib entry is checked
        /// by its inflated width/height, a Mythic one by the decompressed length its stream opens with, which
        /// is 8 for the 0x0 placeholders; their pixels are not decoded, which is what makes the copy cheap.
        /// </remarks>
        internal bool TryOpenStoredUopEntry(int index, out StoredUopEntry stored)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            stored = default;

            if (!IsUopBacked || index < 0 || index >= _indexLength || _removed[index] || _replaced.ContainsKey(index))
            {
                return false;
            }

            // A negative length is an unused id (-1) or a verdata patch (high bit): neither is a UOP entry.
            if (!_fileIndex.TryGetEntry(index, out Entry6D entry) || entry.Lookup < 0 || entry.Length < 0)
            {
                return false;
            }

            long start;
            int length;

            switch (entry.Flag)
            {
                case CompressionFlag.None:
                    // The accessor moved Lookup and Length past the width/height prefix; the entry includes it.
                    if (entry.Lookup < 8 || entry.DecompressedLength != entry.Length + 8)
                    {
                        return false;
                    }

                    start = entry.Lookup - 8L;
                    length = entry.Length + 8;
                    break;
                case CompressionFlag.Zlib:
                case CompressionFlag.Mythic:
                    if (entry.DecompressedLength <= 8)
                    {
                        return false;
                    }

                    start = entry.Lookup;
                    length = entry.Length;
                    break;
                default:
                    return false;
            }

            if (!_fileIndex.TryAcquireData(out MappedFile.Lease lease))
            {
                return false;
            }

            bool taken = false;
            try
            {
                if (!lease.TryGetSpan(start, length, out ReadOnlySpan<byte> payload)
                    || !IsCopyable(entry, payload))
                {
                    return false;
                }

                stored = new StoredUopEntry(lease, start, length, entry.Flag, entry.DecompressedLength);
                taken = true;
                return true;
            }
            finally
            {
                if (!taken)
                {
                    lease.Dispose();
                }
            }
        }

        /// <summary>
        /// Whether a UOP entry's stored bytes hold a gump that <see cref="GetGump(int)"/> would decode,
        /// as far as that can be told without decompressing it. See <see cref="TryOpenStoredUopEntry"/>.
        /// </summary>
        private static bool IsCopyable(in Entry6D entry, ReadOnlySpan<byte> payload)
        {
            if (entry.Flag == CompressionFlag.None)
            {
                int width = BinaryPrimitives.ReadInt32LittleEndian(payload);
                int height = BinaryPrimitives.ReadInt32LittleEndian(payload[4..]);

                return width == entry.Extra1 && height == entry.Extra2
                       && IsDrawableSize(width, height)
                       && GumpCodec.IsDecodableRle(payload[8..], width, height);
            }

            Span<byte> head = stackalloc byte[8];

            if (entry.Flag == CompressionFlag.Mythic)
            {
                if (!TryInflateHead(payload, head[..4]))
                {
                    return false;
                }

                uint mythicLength = MythicDecompress.PeekDecompressedLength(head[..4]);
                return mythicLength > 8 && mythicLength <= int.MaxValue;
            }

            return TryInflateHead(payload, head)
                   && IsDrawableSize(BinaryPrimitives.ReadInt32LittleEndian(head), BinaryPrimitives.ReadInt32LittleEndian(head[4..]));
        }

        private static bool IsDrawableSize(int width, int height)
        {
            return width > 0 && height > 0 && width <= 0xFFFF && height <= 0xFFFF;
        }

        /// <summary>
        /// Inflates the first <paramref name="head"/>.Length bytes of the zlib stream in
        /// <paramref name="compressed"/>. False when the stream is shorter or corrupt.
        /// </summary>
        private static unsafe bool TryInflateHead(ReadOnlySpan<byte> compressed, Span<byte> head)
        {
            try
            {
                fixed (byte* source = compressed)
                {
                    using UnmanagedMemoryStream stream = new UnmanagedMemoryStream(source, compressed.Length);
                    using ZLibStream zlib = new ZLibStream(stream, CompressionMode.Decompress);
                    zlib.ReadExactly(head);
                    return true;
                }
            }
            catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
            {
                return false;
            }
        }

        /// <summary>
        /// Gump <paramref name="index"/> encoded as <see cref="Save"/> writes it to gumpart.mul, with its size;
        /// null where Save writes nothing.
        /// </summary>
        internal unsafe byte[] EncodeForSave(int index, out int width, out int height)
        {
            width = 0;
            height = 0;

            if (index < 0 || index >= _indexLength || _removed[index])
            {
                return null;
            }

            Bitmap bmp = GetForSave(index, out Bitmap decoded);
            if (bmp == null)
            {
                return null;
            }

            width = bmp.Width;
            height = bmp.Height;

            uint[] buffer = ArrayPool<uint>.Shared.Rent(4096);
            try
            {
                BitmapData bd = bmp.LockBits(
                    new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format16bppArgb1555);
                int words;
                try
                {
                    words = EncodeGump(bd, width, height, ref buffer);
                }
                finally
                {
                    bmp.UnlockBits(bd);
                }

                return MemoryMarshal.AsBytes(buffer.AsSpan(0, words)).ToArray();
            }
            finally
            {
                ArrayPool<uint>.Shared.Return(buffer);
                decoded?.Dispose();
            }
        }

        /// <summary>
        /// Buffer size of the file streams <see cref="Save"/> writes through.
        /// </summary>
        private const int SaveBufferSize = 1 << 20;

        /// <summary>
        /// Encodes a locked gump into <paramref name="buffer"/> (grown from the pool as needed): a table
        /// of row offsets in dwords from the entry start, then per row the (color, run) pairs of equal
        /// pixels, colors other than 0 with bit 15 flipped. Returns the dword count.
        /// </summary>
        private static unsafe int EncodeGump(BitmapData bd, int width, int height, ref uint[] buffer)
        {
            EnsureCapacity(ref buffer, 0, height);

            ushort* line = (ushort*)bd.Scan0;
            int delta = bd.Stride >> 1;
            int count = height;
            for (int y = 0; y < height; ++y, line += delta)
            {
                // A row is at most one run per pixel.
                EnsureCapacity(ref buffer, count, width);
                uint[] dest = buffer;
                dest[y] = (uint)count;

                ushort* cur = line;
                int x = 0;
                while (x < width)
                {
                    int run = 1;
                    ushort c = cur[x];
                    while ((x + run) < width && cur[x + run] == c)
                    {
                        ++run;
                    }

                    uint color = c == 0 ? 0u : (ushort)(c ^ 0x8000);
                    dest[count++] = color | ((uint)(ushort)run << 16);
                    x += run;
                }
            }

            return count;
        }

        /// <summary>
        /// Grows <paramref name="buffer"/> so that <paramref name="more"/> items fit after the first
        /// <paramref name="used"/>, which are kept.
        /// </summary>
        private static void EnsureCapacity(ref uint[] buffer, int used, int more)
        {
            long required = (long)used + more;
            if (buffer.Length >= required)
            {
                return;
            }

            uint[] grown = ArrayPool<uint>.Shared.Rent((int)Math.Max(required, 2L * buffer.Length));
            buffer.AsSpan(0, used).CopyTo(grown);
            ArrayPool<uint>.Shared.Return(buffer);
            buffer = grown;
        }

        /// <summary>
        /// Releases the gump files. Edits made with <see cref="ReplaceGump"/> belong to the caller and are kept.
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _fileIndex?.Dispose();
            _cache.Dispose();
        }
    }
}
