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
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using Ultima.Caching;
using Ultima.Helpers;

namespace Ultima
{
    /// <summary>
    /// The land tiles and statics of one <see cref="UltimaClient"/> (art.mul or artLegacyMUL.uop),
    /// with its read cache and unsaved edits. The index is read when the store is created.
    /// </summary>
    public sealed class ArtStore : IArtStore, IDisposable
    {
        private readonly ClientFiles _files;
        private readonly Func<VerdataPatches> _verdata;
        private readonly ClientOptions _options;

        private FileIndex _fileIndex;
        // LRU read cache replaces the old Bitmap[0x14000]. Sized via
        // ClientOptions.CacheCapacityArt so the host can tune for low-RAM machines.
        // User edits go in _replaced (below) — they are NOT subject to eviction.
        private readonly LruBitmapCache _cache;
        // User-edited bitmaps. Pinned (no eviction) so a Replace+Save round
        // trip can never lose modifications regardless of LRU pressure.
        private readonly Dictionary<int, Bitmap> _replaced = new Dictionary<int, Bitmap>();
        private bool[] _removed;
        private readonly Dictionary<int, bool> _patched = new Dictionary<int, bool>();
        // Indexes edited since load or since the last save, in the same combined index space the
        // Replace/Remove methods use (land = index & 0x3FFF, static = legal item id + 0x4000).
        private readonly ModifiedIndexTracker _modified = new ModifiedIndexTracker();

        private readonly object _readLock = new object();
        private bool _disposed;

        private struct ImageData
        {
            public int Position;
            public int Length;
        }

        public ArtStore(ClientFiles files, Func<VerdataPatches> verdata, ClientOptions options)
        {
            ArgumentNullException.ThrowIfNull(files);
            ArgumentNullException.ThrowIfNull(verdata);
            ArgumentNullException.ThrowIfNull(options);

            _files = files;
            _verdata = verdata;
            _options = options;
            _fileIndex = CreateIndex();
            _cache = new LruBitmapCache(options.CacheCapacityArt);
            _removed = new bool[0x14000];
        }

        public bool Modified { get; set; }

        private FileIndex CreateIndex()
        {
            return new FileIndex(_files, _verdata, "Artidx.mul", "Art.mul", "artLegacyMUL.uop", 0x14000, 4, ".tga", 0x13FDC, false);
        }

        /// <summary>
        /// Override the LRU cap for the Art read cache. Lower values bound
        /// the working set on memory-constrained machines at the cost of
        /// more re-decodes during long browsing sessions.
        /// </summary>
        public void SetCacheCapacity(int capacity)
        {
            _cache.SetCapacity(capacity);
        }

        public int GetMaxItemId()
        {
            // High Seas
            if (GetIdxLength() >= 0x13FDC)
            {
                return 0xFFDC;
            }

            // Stygian Abyss
            if (GetIdxLength() == 0xC000)
            {
                return 0x7FFF;
            }

            // ML and older
            return 0x3FFF;
        }

        public bool IsUOAHS()
        {
            return GetIdxLength() >= 0x13FDC;
        }

        public ushort GetLegalItemId(int itemId, bool checkMaxId = true)
        {
            if (itemId < 0)
            {
                return 0;
            }

            if (!checkMaxId)
            {
                return (ushort)itemId;
            }

            int max = GetMaxItemId();
            if (itemId > max)
            {
                return 0;
            }

            return (ushort)itemId;
        }

        public int GetIdxLength()
        {
            return (int)(_fileIndex.IdxLength / 12);
        }

        /// <summary>
        /// ReReads Art.mul
        /// </summary>
        public void Reload()
        {
            lock (_readLock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);

                _fileIndex?.Dispose();
                _fileIndex = CreateIndex();
            }

            _cache.Clear();
            _replaced.Clear();
            _removed = new bool[0x14000];
            _patched.Clear();
            _modified.Clear();
            Modified = false;
        }

        /// <summary>
        /// Sets bmp of index in <see cref="_cache"/> of Static
        /// </summary>
        /// <param name="index"></param>
        /// <param name="bmp"></param>
        /// <exception cref="ArgumentException">Thrown when the bitmap is too large for the MUL format</exception>
        public void ReplaceStatic(int index, Bitmap bmp)
        {
            index = GetLegalItemId(index);
            index += 0x4000;

            if (bmp != null && !ArtCodec.ValidateStaticSize(bmp, out int estimatedSize))
            {
                throw new ArgumentException(
                    $"Image is too large for MUL format. Estimated size: {estimatedSize} ushorts (max: 65535). " +
                    $"Image dimensions: {bmp.Width}x{bmp.Height}. " +
                    "Consider using a smaller image or one with more transparent pixels.");
            }

            _replaced[index] = bmp;
            _cache.Remove(index);
            _removed[index] = false;

            _patched.Remove(index);

            _modified.Mark(index);
            Modified = true;
        }

        /// <summary>
        /// Sets bmp of index in <see cref="_replaced"/> of Land
        /// </summary>
        /// <param name="index"></param>
        /// <param name="bmp"></param>
        /// <exception cref="ArgumentException">Thrown when the bitmap is not 44x44</exception>
        public void ReplaceLand(int index, Bitmap bmp)
        {
            // Save encodes land as a fixed 44x44 block straight from the bitmap's memory.
            if (bmp != null && (bmp.Width != 44 || bmp.Height != 44))
            {
                throw new ArgumentException($"Land tiles must be 44x44 pixels, got {bmp.Width}x{bmp.Height}.", nameof(bmp));
            }

            index &= 0x3FFF;
            _replaced[index] = bmp;
            _cache.Remove(index);
            _removed[index] = false;

            _patched.Remove(index);

            _modified.Mark(index);
            Modified = true;
        }

        /// <summary>
        /// Removes Static index <see cref="_removed"/>
        /// </summary>
        /// <param name="index"></param>
        public void RemoveStatic(int index)
        {
            index = GetLegalItemId(index);
            index += 0x4000;
            _removed[index] = true;
            _modified.Mark(index);
            Modified = true;
        }

        /// <summary>
        /// Removes Land index <see cref="_removed"/>
        /// </summary>
        /// <param name="index"></param>
        public void RemoveLand(int index)
        {
            index &= 0x3FFF;
            _removed[index] = true;
            _modified.Mark(index);
            Modified = true;
        }

        /// <summary>
        /// Tests if the Static at <paramref name="index"/> was replaced or removed since the art was
        /// loaded or last saved.
        /// </summary>
        public bool IsStaticModified(int index)
        {
            return _modified.IsMarked(GetLegalItemId(index) + 0x4000);
        }

        /// <summary>
        /// Tests if the Land tile at <paramref name="index"/> was replaced or removed since the art was
        /// loaded or last saved.
        /// </summary>
        public bool IsLandModified(int index)
        {
            return _modified.IsMarked(index & 0x3FFF);
        }

        /// <summary>
        /// Tests if the Static at <paramref name="index"/> is replaced or removed in memory, whether saved
        /// since or not. <see cref="GetStatic(int, bool)"/> returns that edit, while
        /// <see cref="TryGetStaticPixels"/> always decodes the file.
        /// </summary>
        public bool IsStaticEditedInMemory(int index, bool checkMaxId = true)
        {
            index = GetLegalItemId(index, checkMaxId) + 0x4000;
            return _removed[index] || _replaced.ContainsKey(index);
        }

        /// <summary>
        /// Tests if the Land tile at <paramref name="index"/> is replaced or removed in memory, whether saved
        /// since or not. <see cref="GetLand(int)"/> returns that edit, while <see cref="TryGetLandPixels"/>
        /// always decodes the file.
        /// </summary>
        public bool IsLandEditedInMemory(int index)
        {
            index &= 0x3FFF;
            return _removed[index] || _replaced.ContainsKey(index);
        }

        /// <summary>
        /// Number of Land tiles and Statics edited since the art was loaded or last saved.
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
        /// Tests if Static is defined (width and height check)
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public bool IsValidStatic(int index)
        {
            index = GetLegalItemId(index);
            index += 0x4000;

            if (_removed[index])
            {
                return false;
            }

            if (_replaced.ContainsKey(index) || _cache.TryGet(index, out _))
            {
                return true;
            }

            // Serializes against Reload and Dispose, which replace and close _fileIndex.
            lock (_readLock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);

                if (!_fileIndex.TryRead(index, out FileIndex.EntryBytes entry))
                {
                    return false;
                }

                using (entry)
                {
                    ReadOnlySpan<byte> size = entry.GetBytes(4, 4);

                    short width = (short)(size[0] | (size[1] << 8));
                    short height = (short)(size[2] | (size[3] << 8));

                    return width > 0 && height > 0;
                }
            }
        }

        /// <summary>
        /// <see cref="IsValidStatic"/> for every item id from 0 to <see cref="GetMaxItemId"/> at once:
        /// element <c>i</c> is <c>IsValidStatic(i)</c>. Entries in the art file are read in file order,
        /// straight from the mapped file; verdata patches and entries the file cuts short take the per-id path.
        /// </summary>
        public bool[] GetValidStatics()
        {
            int max = GetMaxItemId();
            bool[] valid = new bool[max + 1];

            lock (_readLock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);

                long[] offsets = new long[valid.Length];
                int[] ids = new int[valid.Length];
                int count = 0;
                List<int> perId = null;

                for (int id = 0; id <= max; ++id)
                {
                    int index = id + 0x4000;

                    if (_removed[index])
                    {
                        continue;
                    }

                    if (_replaced.ContainsKey(index) || _cache.TryGet(index, out _))
                    {
                        valid[id] = true;
                        continue;
                    }

                    switch (_fileIndex.Locate(index, out Entry6D entry))
                    {
                        case FileIndex.EntrySource.File:
                            offsets[count] = entry.Lookup;
                            ids[count] = id;
                            ++count;
                            break;
                        case FileIndex.EntrySource.Verdata:
                            (perId ??= new List<int>()).Add(id);
                            break;
                    }
                }

                if (count > 0)
                {
                    ReadValidStatics(offsets, ids, count, valid, ref perId);
                }

                if (perId != null)
                {
                    foreach (int id in perId)
                    {
                        valid[id] = IsValidStatic(id);
                    }
                }
            }

            return valid;
        }

        /// <summary>
        /// Sets <paramref name="valid"/> for the art file entries at <paramref name="offsets"/> (the first
        /// <paramref name="count"/>, reordered here) by reading each width/height at offset 4. Entries
        /// whose header runs past the end of the file go to <paramref name="perId"/>. Call under _readLock.
        /// </summary>
        private void ReadValidStatics(long[] offsets, int[] ids, int count, bool[] valid, ref List<int> perId)
        {
            // File order touches each page of the mapping once.
            Array.Sort(offsets, ids, 0, count);

            if (!_fileIndex.TryAcquireData(out MappedFile.Lease data))
            {
                return;
            }

            using (data)
            {
                for (int i = 0; i < count; ++i)
                {
                    if (!data.TryGetSpan(offsets[i], 8, out ReadOnlySpan<byte> header))
                    {
                        // IsValidStatic fails on these the way it always has.
                        (perId ??= new List<int>()).Add(ids[i]);
                        continue;
                    }

                    short width = (short)(header[4] | (header[5] << 8));
                    short height = (short)(header[6] | (header[7] << 8));
                    valid[ids[i]] = width > 0 && height > 0;
                }
            }
        }

        /// <summary>
        /// Tests if LandTile is defined
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public bool IsValidLand(int index)
        {
            index &= 0x3FFF;
            if (_removed[index])
            {
                return false;
            }

            if (_replaced.ContainsKey(index) || _cache.TryGet(index, out _))
            {
                return true;
            }

            return _fileIndex.Valid(index, out int _, out int _, out bool _);
        }

        /// <summary>
        /// Returns Bitmap of LandTile (with Cache)
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public Bitmap GetLand(int index)
        {
            return GetLand(index, out bool _);
        }

        /// <summary>
        /// Returns Bitmap of LandTile (with Cache) and verdata bool
        /// </summary>
        /// <param name="index"></param>
        /// <param name="patched"></param>
        /// <returns></returns>
        public Bitmap GetLand(int index, out bool patched)
        {
            index &= 0x3FFF;
            patched = _patched.ContainsKey(index) && _patched[index];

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

            Bitmap bmp = ReadLand(index, ref patched);
            if (_options.CacheData && bmp != null)
            {
                _cache.Set(index, bmp);
            }

            return bmp;
        }

        /// <summary>
        /// Decodes land tile <paramref name="index"/> (already masked) from the file, without looking at or
        /// filling the cache. <paramref name="patched"/> is set as <see cref="GetLand(int, out bool)"/> sets it.
        /// </summary>
        private Bitmap ReadLand(int index, ref bool patched)
        {
            // The file stream is shared; seek and read must not interleave with another thread.
            lock (_readLock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);

                if (!_fileIndex.TryRead(index, out FileIndex.EntryBytes entry))
                {
                    patched = false;
                    return null;
                }

                using (entry)
                {
                    patched = entry.Patched;
                    if (patched)
                    {
                        _patched[index] = true;
                    }

                    return LoadLand(entry);
                }
            }
        }

        // ReSharper disable once UnusedMember.Global
        public byte[] GetRawLand(int index)
        {
            index &= 0x3FFF;

            // The file stream is shared; seek and read must not interleave with another thread.
            lock (_readLock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);

                if (!_fileIndex.TryRead(index, out FileIndex.EntryBytes entry))
                {
                    return null;
                }

                using (entry)
                {
                    return entry.GetBytes().ToArray();
                }
            }
        }

        /// <summary>
        /// Returns Bitmap of Static (with Cache)
        /// </summary>
        /// <param name="index"></param>
        /// <param name="checkMaxId"></param>
        /// <returns></returns>
        public Bitmap GetStatic(int index, bool checkMaxId = true)
        {
            return GetStatic(index, out bool _, checkMaxId);
        }

        /// <summary>
        /// Returns Bitmap of Static (with Cache) and verdata bool
        /// </summary>
        /// <param name="index"></param>
        /// <param name="patched"></param>
        /// <param name="checkMaxId"></param>
        /// <returns></returns>
        public Bitmap GetStatic(int index, out bool patched, bool checkMaxId = true)
        {
            index = GetLegalItemId(index, checkMaxId);
            index += 0x4000;

            patched = _patched.ContainsKey(index) && _patched[index];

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

            Bitmap bmp = ReadStatic(index, ref patched);
            if (_options.CacheData && bmp != null)
            {
                _cache.Set(index, bmp);
            }

            return bmp;
        }

        /// <summary>
        /// Decodes the static at combined index <paramref name="index"/> (legal item id + 0x4000) from the
        /// file, without looking at or filling the cache. <paramref name="patched"/> is set as
        /// <see cref="GetStatic(int, out bool, bool)"/> sets it.
        /// </summary>
        private Bitmap ReadStatic(int index, ref bool patched)
        {
            // The file stream is shared; seek and read must not interleave with another thread.
            lock (_readLock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);

                if (!_fileIndex.TryRead(index, out FileIndex.EntryBytes entry))
                {
                    patched = false;
                    return null;
                }

                using (entry)
                {
                    patched = entry.Patched;
                    if (patched)
                    {
                        _patched[index] = true;
                    }

                    return ArtCodec.DecodeStaticBitmap(entry.GetBytes());
                }
            }
        }

        // ReSharper disable once UnusedMember.Global
        public byte[] GetRawStatic(int index)
        {
            index = GetLegalItemId(index);
            index += 0x4000;

            // The file stream is shared; seek and read must not interleave with another thread.
            lock (_readLock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);

                if (!_fileIndex.TryRead(index, out FileIndex.EntryBytes entry))
                {
                    return null;
                }

                using (entry)
                {
                    return entry.GetBytes().ToArray();
                }
            }
        }

        /// <summary>
        /// Decodes a static into a caller-supplied pixel buffer (16bppArgb1555).
        /// Lets the caller reuse one buffer across many decodes instead of
        /// paying the per-call `new Bitmap(...)` + GDI handle + LockBits cost
        /// that `GetStatic` does.
        ///
        /// `destination` must be at least <paramref name="width"/> *
        /// <paramref name="height"/> ushorts. Dimensions are populated in
        /// out parameters even when the buffer is too small, so callers can
        /// resize and retry.
        ///
        /// Cache semantics: does not touch _cache. Every call decodes from
        /// disk. Pair with TryGetStaticDimensions if you need to size the
        /// buffer first.
        /// </summary>
        public unsafe bool TryGetStaticPixels(int index, Span<ushort> destination, out int width, out int height, out bool patched, bool checkMaxId = true)
        {
            width = 0;
            height = 0;
            patched = false;

            index = GetLegalItemId(index, checkMaxId);
            index += 0x4000;

            if (_removed[index])
            {
                return false;
            }

            // The file stream is shared; seek and read must not interleave with another thread.
            lock (_readLock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);

                if (!_fileIndex.TryRead(index, out FileIndex.EntryBytes entry))
                {
                    return false;
                }

                using (entry)
                {
                    patched = entry.Patched;
                    if (patched)
                    {
                        _patched[index] = true;
                    }

                    ReadOnlySpan<byte> data = entry.GetBytes();
                    if (!ArtCodec.TryReadStaticSize(data, out width, out height))
                    {
                        return false;
                    }

                    if (destination.Length < width * height)
                    {
                        return false;
                    }

                    fixed (ushort* destPtr = destination)
                    {
                        return ArtCodec.DecodeStatic(data, destPtr, width, height, width);
                    }
                }
            }
        }

        /// <summary>
        /// Decodes a land tile into a caller-supplied 44x44 ushort buffer
        /// (16bppArgb1555). All land tiles are 44x44 so dimensions are fixed.
        /// `destination` must be at least 44*44 = 1936 ushorts.
        /// </summary>
        public unsafe bool TryGetLandPixels(int index, Span<ushort> destination, out bool patched)
        {
            patched = false;
            index &= 0x3FFF;

            if (_removed[index])
            {
                return false;
            }

            if (destination.Length < 44 * 44)
            {
                return false;
            }

            // The file stream is shared; seek and read must not interleave with another thread.
            lock (_readLock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);

                if (!_fileIndex.TryRead(index, out FileIndex.EntryBytes entry))
                {
                    return false;
                }

                using (entry)
                {
                    patched = entry.Patched;
                    if (entry.Length < ArtCodec.LandTileBytes)
                    {
                        return false;
                    }

                    if (patched)
                    {
                        _patched[index] = true;
                    }

                    ReadOnlySpan<byte> data = entry.GetBytes();

                    destination.Slice(0, 44 * 44).Clear();

                    fixed (byte* binData = data)
                    fixed (ushort* destPtr = destination)
                    {
                        ushort* bdata = (ushort*)binData;
                        int xOffset = 21;
                        int xRun = 2;
                        ushort* line = destPtr;

                        for (int y = 0; y < 22; ++y, --xOffset, xRun += 2, line += 44)
                        {
                            ushort* cur = line + xOffset;
                            ushort* end = cur + xRun;
                            while (cur < end)
                            {
                                *cur++ = (ushort)(*bdata++ | 0x8000);
                            }
                        }

                        xOffset = 0;
                        xRun = 44;
                        for (int y = 0; y < 22; ++y, ++xOffset, xRun -= 2, line += 44)
                        {
                            ushort* cur = line + xOffset;
                            ushort* end = cur + xRun;
                            while (cur < end)
                            {
                                *cur++ = (ushort)(*bdata++ | 0x8000);
                            }
                        }
                    }

                    return true;
                }
            }
        }

        /// <summary>
        /// Returns the dimensions of a static without decoding pixel data.
        /// Land tiles are always 44x44 so no dimension query is needed for them.
        /// </summary>
        public bool TryGetStaticDimensions(int index, out int width, out int height, bool checkMaxId = true)
        {
            width = 0;
            height = 0;
            index = GetLegalItemId(index, checkMaxId);
            index += 0x4000;

            if (_removed[index])
            {
                return false;
            }

            // The file stream is shared; seek and read must not interleave with another thread.
            lock (_readLock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);

                if (!_fileIndex.TryRead(index, out FileIndex.EntryBytes entry))
                {
                    return false;
                }

                using (entry)
                {
                    if (entry.Length < 8)
                    {
                        return false;
                    }

                    // Header layout: 4 unknown ushorts then width, height as ushorts at offset 4 and 6.
                    ReadOnlySpan<byte> header = entry.GetBytes(0, 8);
                    width = header[4] | (header[5] << 8);
                    height = header[6] | (header[7] << 8);
                    return width > 0 && height > 0;
                }
            }
        }

        private static unsafe Bitmap LoadLand(in FileIndex.EntryBytes entry)
        {
            if (entry.Length < ArtCodec.LandTileBytes)
            {
                return null;
            }

            Bitmap bmp = new Bitmap(44, 44, PixelFormat.Format16bppArgb1555);
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, 44, 44), ImageLockMode.WriteOnly, PixelFormat.Format16bppArgb1555);
            try
            {
                fixed (byte* binData = entry.GetBytes())
                {
                    ushort* bdata = (ushort*)binData;
                    int xOffset = 21;
                    int xRun = 2;

                    ushort* line = (ushort*)bd.Scan0;
                    int delta = bd.Stride >> 1;

                    for (int y = 0; y < 22; ++y, --xOffset, xRun += 2, line += delta)
                    {
                        ushort* cur = line + xOffset;
                        ushort* end = cur + xRun;

                        while (cur < end)
                        {
                            *cur++ = (ushort)(*bdata++ | 0x8000);
                        }
                    }

                    xOffset = 0;
                    xRun = 44;

                    for (int y = 0; y < 22; ++y, ++xOffset, xRun -= 2, line += delta)
                    {
                        ushort* cur = line + xOffset;
                        ushort* end = cur + xRun;

                        while (cur < end)
                        {
                            *cur++ = (ushort)(*bdata++ | 0x8000);
                        }
                    }
                }
            }
            finally
            {
                bmp.UnlockBits(bd);
            }

            return bmp;
        }

        /// <summary>
        /// Saves mul
        /// </summary>
        /// <param name="path"></param>
        /// <param name="progress">Told the running count as each entry is written, on the saving thread.</param>
        public unsafe void Save(string path, IProgress<int> progress = null)
        {
            // M3.5: dedup index keyed by xxHash128 of the bitmap pixels. Replaces
            // the previous List<ImageData> + SHA256-bytes-in-each-entry layout,
            // which made CompareSaveImages an O(n²) linear scan.
            Dictionary<UInt128, ImageData> landImageData = new Dictionary<UInt128, ImageData>();
            // Keyed by size as well: the pixel hash alone matches images of different sizes with the same bytes.
            Dictionary<(UInt128 Hash, int Width, int Height), ImageData> staticImageData =
                new Dictionary<(UInt128 Hash, int Width, int Height), ImageData>();

            string idx = Path.Combine(path, "artidx.mul");
            string mul = Path.Combine(path, "art.mul");

            int idxLength = GetIdxLength();
            // Three ints per entry (lookup, length, extra), written in one call at the end.
            int[] idxRecords = new int[idxLength * 3];
            ushort[] entry = ArrayPool<ushort>.Shared.Rent(ArtCodec.LandTileBytes / 2);
            try
            {
                using (FileStream fsidx = new FileStream(idx, FileMode.Create, FileAccess.Write, FileShare.Write))
                using (FileStream fsmul = new FileStream(
                    mul, FileMode.Create, FileAccess.Write, FileShare.Write, SaveBufferSize))
                {
                    // Offset of the next entry in art.mul.
                    int position = 0;

                    for (int index = 0; index < idxLength; index++)
                    {
                        progress?.Report(index + 1);
                        int record = index * 3;

                        // As GetLand / GetStatic (checkMaxId: false): removed, then replaced, then cached. An
                        // entry in neither is decoded for the save only and disposed once written; caching it
                        // would flush the read cache and leave every evicted bitmap undisposed.
                        Bitmap bmp = null;
                        Bitmap decoded = null;
                        if (!_removed[index] && !_replaced.TryGetValue(index, out bmp) && !_cache.TryGet(index, out bmp))
                        {
                            bool patched = false;
                            decoded = index < 0x4000 ? ReadLand(index, ref patched) : ReadStatic(index, ref patched);
                            bmp = decoded;
                        }

                        try
                        {
                            if (bmp == null)
                            {
                                idxRecords[record] = -1;    // lookup
                                idxRecords[record + 1] = 0;  // Length
                                idxRecords[record + 2] = -1; // extra
                                continue;
                            }

                            int width = bmp.Width;
                            int height = bmp.Height;
                            bool tooLarge = false;

                            // Lock once: used for both hashing (dedup) and encoding.
                            BitmapData bd = bmp.LockBits(
                                new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly,
                                PixelFormat.Format16bppArgb1555);
                            try
                            {
                                UInt128 hash = bd.Hash128();
                                ImageData existing;
                                bool duplicate = index < 0x4000
                                    ? landImageData.TryGetValue(hash, out existing)
                                    : staticImageData.TryGetValue((hash, width, height), out existing);
                                if (duplicate)
                                {
                                    idxRecords[record] = existing.Position; // lookup
                                    idxRecords[record + 1] = existing.Length;
                                    idxRecords[record + 2] = 0;
                                    continue;
                                }

                                int words = index < 0x4000
                                    ? EncodeLand(bd, entry)
                                    : EncodeStatic(bd, width, height, ref entry);
                                if (words < 0)
                                {
                                    // More than the 16-bit row offsets can address: written as empty below.
                                    tooLarge = true;
                                }
                                else
                                {
                                    int length = words * 2;
                                    fsmul.Write(MemoryMarshal.AsBytes(entry.AsSpan(0, words)));

                                    idxRecords[record] = position; // lookup
                                    idxRecords[record + 1] = length;
                                    idxRecords[record + 2] = 0;

                                    ImageData data = new ImageData
                                    {
                                        Position = position,
                                        Length = length,
                                    };
                                    if (index < 0x4000)
                                    {
                                        landImageData[hash] = data;
                                    }
                                    else
                                    {
                                        staticImageData[(hash, width, height)] = data;
                                    }

                                    position += length;
                                }
                            }
                            finally
                            {
                                bmp.UnlockBits(bd);
                            }

                            if (tooLarge)
                            {
                                // Skip this image and write empty entry
                                idxRecords[record] = -1;    // lookup
                                idxRecords[record + 1] = 0;  // Length
                                idxRecords[record + 2] = -1; // extra
                                ReportOversizedStatic(bmp, index - 0x4000);
                            }
                        }
                        finally
                        {
                            decoded?.Dispose();
                        }
                    }

                    fsidx.Write(MemoryMarshal.AsBytes(idxRecords.AsSpan()));
                }
            }
            finally
            {
                if (entry != null)
                {
                    ArrayPool<ushort>.Shared.Return(entry);
                }
            }

            _modified.Clear();
        }

        /// <summary>
        /// Buffer size of the file streams <see cref="Save"/> writes through.
        /// </summary>
        private const int SaveBufferSize = 1 << 20;

        /// <summary>
        /// Most data words (runs and row ends, not the header or the row offsets) a static entry may
        /// hold: its row offsets are 16 bits.
        /// </summary>
        private const int MaxStaticDataWords = 65535;

        [System.Diagnostics.Conditional("DEBUG")]
        private static void ReportOversizedStatic(Bitmap bmp, int staticIndex)
        {
            ArtCodec.ValidateStaticSize(bmp, out int estimatedSize);
            System.Diagnostics.Debug.WriteLine(
                $"Warning: Skipping static art at index {staticIndex} - " +
                $"image too large ({bmp.Width}x{bmp.Height}, estimated {estimatedSize} ushorts, max 65535)");
        }

        /// <summary>
        /// Encodes a locked 44x44 land tile into <paramref name="dest"/>: the diamond's 1012 pixels top
        /// to bottom, bit 15 flipped. Returns the word count.
        /// </summary>
        private static unsafe int EncodeLand(BitmapData bd, ushort[] dest)
        {
            ushort* line = (ushort*)bd.Scan0;
            int delta = bd.Stride >> 1;
            int count = 0;

            int x = 22;
            int lineWidth = 2;
            for (int m = 0; m < 22; ++m, line += delta, lineWidth += 2)
            {
                --x;
                ushort* cur = line + x;
                for (int n = 0; n < lineWidth; ++n)
                {
                    dest[count++] = (ushort)(cur[n] ^ 0x8000);
                }
            }

            x = 0;
            lineWidth = 44;
            line = (ushort*)bd.Scan0 + (delta * 22);
            for (int m = 0; m < 22; ++m, line += delta, ++x, lineWidth -= 2)
            {
                ushort* cur = line + x;
                for (int n = 0; n < lineWidth; ++n)
                {
                    dest[count++] = (ushort)(cur[n] ^ 0x8000);
                }
            }

            return count;
        }

        /// <summary>
        /// Encodes a locked static into <paramref name="buffer"/> (grown from the pool as needed): header
        /// 1234, width, height, a row offset table, then per row (skip, run, colors...) runs of opaque
        /// pixels ended by (0, 0), colors with bit 15 flipped. Returns the word count, or -1 when the
        /// runs exceed <see cref="MaxStaticDataWords"/>.
        /// </summary>
        private static unsafe int EncodeStatic(BitmapData bd, int width, int height, ref ushort[] buffer)
        {
            // A row costs at most 2 * width + 3 words: every other pixel opaque, plus the row end.
            long rowBound = (2L * width) + 3;
            long dataBound = Math.Min(height * rowBound, MaxStaticDataWords + rowBound);
            int dataStart = 4 + height;
            long required = dataStart + dataBound;
            if (buffer.Length < required)
            {
                ArrayPool<ushort>.Shared.Return(buffer);
                buffer = null;
                buffer = ArrayPool<ushort>.Shared.Rent((int)required);
            }

            ushort[] dest = buffer;
            dest[0] = 1234; // header //TODO: check what to write to header? Maybe different value will be better?
            dest[1] = 0;
            dest[2] = (ushort)width;
            dest[3] = (ushort)height;

            ushort* line = (ushort*)bd.Scan0;
            int delta = bd.Stride >> 1;
            int count = dataStart;
            for (int y = 0; y < height; ++y, line += delta)
            {
                int dataWords = count - dataStart;
                if (dataWords > MaxStaticDataWords)
                {
                    return -1;
                }

                dest[4 + y] = (ushort)dataWords;

                ushort* cur = line;
                int x = 0;
                while (true)
                {
                    // first pixel set
                    int i = x;
                    while (i < width && (cur[i] & 0x8000) == 0)
                    {
                        ++i;
                    }

                    if (i >= width)
                    {
                        break;
                    }

                    // next non set pixel
                    int j = i + 1;
                    while (j < width && (cur[j] & 0x8000) != 0)
                    {
                        ++j;
                    }

                    dest[count++] = (ushort)(i - x); // xOffset
                    dest[count++] = (ushort)(j - i); // run
                    for (int p = i; p < j; ++p)
                    {
                        dest[count++] = (ushort)(cur[p] ^ 0x8000);
                    }

                    x = j;
                }

                dest[count++] = 0; // xOffset
                dest[count++] = 0; // Run
            }

            if (count - dataStart > MaxStaticDataWords)
            {
                return -1;
            }

            return count;
        }

        /// <summary>
        /// Closes the art file and drops the read cache, disposing its bitmaps. Bitmaps handed to
        /// <see cref="ReplaceLand"/> or <see cref="ReplaceStatic"/> belong to the caller and are kept.
        /// </summary>
        public void Dispose()
        {
            lock (_readLock)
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
}