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
using Ultima.Helpers;

namespace Ultima
{
    public sealed class TextureStore : ITextureStore
    {
        private readonly ClientFiles _files;
        private readonly Func<VerdataPatches> _verdata;
        private readonly ClientOptions _options;
        private FileIndex _fileIndex;
        private bool _disposed;
        private Bitmap[] _cache = new Bitmap[0x4000];
        private bool[] _removed = new bool[0x4000];
        private readonly Dictionary<int, bool> _patched = new Dictionary<int, bool>();
        // Indexes edited since load or since the last save. Replace() writes straight into _cache,
        // which is also the read cache, so there is no other way to tell an edit from a disk load.
        private readonly ModifiedIndexTracker _modified = new ModifiedIndexTracker();

        public TextureStore(ClientFiles files, Func<VerdataPatches> verdata, ClientOptions options)
        {
            ArgumentNullException.ThrowIfNull(files);
            ArgumentNullException.ThrowIfNull(verdata);
            ArgumentNullException.ThrowIfNull(options);

            _files = files;
            _verdata = verdata;
            _options = options;
            _fileIndex = new FileIndex(_files, _verdata, "Texidx.mul", "Texmaps.mul", 0x4000, 10);
        }

        private struct Checksums
        {
            public int Position;
            public int Length;
            public int Extra;
        }

        /// <summary>
        /// ReReads texmaps
        /// </summary>
        public void Reload()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            _fileIndex?.Dispose();
            _fileIndex = new FileIndex(_files, _verdata, "Texidx.mul", "Texmaps.mul", 0x4000, 10);
            _cache = new Bitmap[0x4000];
            _removed = new bool[0x4000];
            _patched.Clear();
            _modified.Clear();
        }

        public int GetIdxLength()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            return (int)(_fileIndex.IdxLength / 12);
        }

        /// <summary>
        /// Removes Texture <see cref="_removed"/>
        /// </summary>
        /// <param name="index"></param>
        public void Remove(int index)
        {
            _removed[index] = true;
            _modified.Mark(index & 0x3FFF);
        }

        /// <summary>
        /// Replaces Texture
        /// </summary>
        /// <param name="index"></param>
        /// <param name="bmp"></param>
        /// <exception cref="ArgumentException">Thrown when the bitmap is not 64x64 or 128x128</exception>
        public void Replace(int index, Bitmap bmp)
        {
            // Save writes the raw pixels and flags the size as 64 or 128; other sizes would be misread.
            if (bmp != null && !((bmp.Width == 64 && bmp.Height == 64) || (bmp.Width == 128 && bmp.Height == 128)))
            {
                throw new ArgumentException($"Textures must be 64x64 or 128x128 pixels, got {bmp.Width}x{bmp.Height}.", nameof(bmp));
            }

            _cache[index] = bmp;
            _removed[index] = false;
            _patched.Remove(index);
            _modified.Mark(index & 0x3FFF);
        }

        /// <summary>
        /// Tests if the Texture at <paramref name="index"/> was replaced or removed since the textures
        /// were loaded or last saved.
        /// </summary>
        public bool IsModified(int index)
        {
            return _modified.IsMarked(index & 0x3FFF);
        }

        /// <summary>
        /// Number of Textures edited since the textures were loaded or last saved.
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
        /// Tests if index is valid Texture
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public bool TestTexture(int index)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            index &= 0x3FFF;

            if (_removed[index])
            {
                return false;
            }

            if (_cache[index] != null)
            {
                return true;
            }

            bool valid = _fileIndex.Valid(index, out int length, out int _, out bool _);

            return valid && (length != 0);
        }

        /// <summary>
        /// Returns Bitmap of Texture
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public Bitmap GetTexture(int index)
        {
            return GetTexture(index, out bool _);
        }

        /// <summary>
        /// Returns Bitmap of Texture with verdata bool
        /// </summary>
        /// <param name="index"></param>
        /// <param name="patched"></param>
        /// <returns></returns>
        public Bitmap GetTexture(int index, out bool patched)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            patched = _patched.ContainsKey(index) && _patched[index];

            if (_removed[index])
            {
                return null;
            }

            if (_cache[index] != null)
            {
                return _cache[index];
            }

            Bitmap bmp = ReadTexture(index, out patched);

            if (bmp != null && _options.CacheData)
            {
                _cache[index] = bmp;
            }

            return bmp;
        }

        /// <summary>
        /// Decodes texture <paramref name="index"/> from the file, without looking at or filling the cache.
        /// </summary>
        private Bitmap ReadTexture(int index, out bool patched)
        {
            patched = _patched.ContainsKey(index) && _patched[index];

            if (!_fileIndex.TryRead(index, out FileIndex.EntryBytes entry))
            {
                patched = false;
                return null;
            }

            using (entry)
            {
                int length = entry.Length;
                int extra = entry.Entry.Extra;
                patched = entry.Patched;

                if (length == 0)
                {
                    return null;
                }

                if (patched)
                {
                    _patched[index] = true;
                }

                int max = GetEntryByteCount(extra);

                // An entry that claims fewer bytes than the size flag implies is truncated - reading
                // the full tile off it would run past the end of the stream, and this is called from a
                // paint handler, where an exception takes the whole window down.
                if (length < max)
                {
                    return null;
                }

                return DecodeEntry(entry.GetBytes(0, max), extra);
            }
        }

        /// <summary>
        /// Bytes of a texmaps.mul entry whose index extra is <paramref name="extra"/>: 64x64 pixels when it
        /// is 0, else 128x128.
        /// </summary>
        private static int GetEntryByteCount(int extra)
        {
            int size = extra == 0 ? 64 : 128;
            return size * size * 2;
        }

        /// <summary>
        /// Decodes a texmaps.mul entry, or a verdata texture patch, whose index extra is
        /// <paramref name="extra"/> (0 for 64x64, else 128x128) into a new bitmap. Returns null when
        /// <paramref name="data"/> is shorter than that size needs.
        /// </summary>
        public static Bitmap DecodeEntry(ReadOnlySpan<byte> data, int extra)
        {
            int max = GetEntryByteCount(extra);
            if (data.Length < max)
            {
                return null;
            }

            return DecodeTexture(data.Slice(0, max), extra == 0 ? 64 : 128);
        }

        /// <summary>
        /// <paramref name="size"/> x <paramref name="size"/> 16-bit pixels, with the alpha bit flipped.
        /// </summary>
        private static unsafe Bitmap DecodeTexture(ReadOnlySpan<byte> data, int size)
        {
            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format16bppArgb1555);
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, size, size), ImageLockMode.WriteOnly, PixelFormat.Format16bppArgb1555);

            try
            {
                ushort* line = (ushort*)bd.Scan0;
                int delta = bd.Stride >> 1;

                fixed (byte* bytes = data)
                {
                    ushort* binData = (ushort*)bytes;
                    for (int y = 0; y < size; ++y, line += delta)
                    {
                        ushort* cur = line;
                        ushort* end = cur + size;

                        while (cur < end)
                        {
                            *cur++ = (ushort)(*binData++ ^ 0x8000);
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

        public unsafe void Save(string path)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            string idx = Path.Combine(path, "texidx.mul");
            string mul = Path.Combine(path, "texmaps.mul");

            // M3.5: xxHash128-keyed dedup index, replacing the old
            // List<Checksums>+SHA256-bytes layout and its O(n^2) linear scan.
            Dictionary<UInt128, Checksums> checksums = new Dictionary<UInt128, Checksums>();

            int idxLength = GetIdxLength();
            // Three ints per entry (lookup, length, extra).
            int[] idxRecords = new int[idxLength * 3];
            // The files are only created once every entry is encoded, so a failed save leaves them alone.
            // Sized like the file being replaced: entries are deduplicated, so the new one is rarely larger.
            MemoryStream memMul = new MemoryStream(GetLoadedMulLength());
            ushort[] entry = ArrayPool<ushort>.Shared.Rent(128 * 128);
            try
            {
                // Offset of the next entry in texmaps.mul.
                int position = 0;

                for (int index = 0; index < idxLength; ++index)
                {
                    if (_removed[index])
                    {
                        // lookup, length and extra stay 0
                        continue;
                    }

                    // An entry nobody has read or replaced is decoded for the save only: caching it would
                    // leave the whole file decoded in memory after the save.
                    Bitmap bmp = _cache[index];
                    Bitmap decoded = null;
                    if (bmp == null)
                    {
                        decoded = ReadTexture(index, out bool _);
                        bmp = decoded;
                    }

                    if (bmp == null)
                    {
                        continue;
                    }

                    int record = index * 3;
                    int width = bmp.Width;
                    int height = bmp.Height;
                    BitmapData bd = bmp.LockBits(
                        new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly,
                        PixelFormat.Format16bppArgb1555);
                    try
                    {
                        UInt128 hash = bd.Hash128();
                        if (checksums.TryGetValue(hash, out Checksums existing))
                        {
                            idxRecords[record] = existing.Position; // lookup
                            idxRecords[record + 1] = existing.Length; // length
                            idxRecords[record + 2] = existing.Extra; // extra
                            continue;
                        }

                        int words = width * height;
                        if (entry.Length < words)
                        {
                            ArrayPool<ushort>.Shared.Return(entry);
                            entry = null;
                            entry = ArrayPool<ushort>.Shared.Rent(words);
                        }

                        ushort* line = (ushort*)bd.Scan0;
                        int delta = bd.Stride >> 1;
                        int count = 0;
                        for (int y = 0; y < height; ++y, line += delta)
                        {
                            ushort* cur = line;
                            for (int x = 0; x < width; ++x)
                            {
                                entry[count++] = (ushort)(cur[x] ^ 0x8000);
                            }
                        }

                        int length = words * 2;
                        memMul.Write(MemoryMarshal.AsBytes(entry.AsSpan(0, words)));
                        int extra = GetExtraFlag(length);

                        idxRecords[record] = position; // lookup
                        idxRecords[record + 1] = length;
                        idxRecords[record + 2] = extra;

                        checksums[hash] = new Checksums
                        {
                            Position = position,
                            Length = length,
                            Extra = extra
                        };
                        position += length;
                    }
                    finally
                    {
                        bmp.UnlockBits(bd);
                        decoded?.Dispose();
                    }
                }

                using (FileStream fileIdx = new FileStream(idx, FileMode.Create, FileAccess.Write, FileShare.Write))
                using (FileStream fileMul = new FileStream(mul, FileMode.Create, FileAccess.Write, FileShare.Write))
                {
                    fileIdx.Write(MemoryMarshal.AsBytes(idxRecords.AsSpan()));
                    memMul.WriteTo(fileMul);
                }
            }
            finally
            {
                if (entry != null)
                {
                    ArrayPool<ushort>.Shared.Return(entry);
                }

                memMul.Dispose();
            }

            _modified.Clear();
        }

        /// <summary>
        /// Length of the texmaps.mul this store reads, or 0 when there is none or it cannot be asked.
        /// </summary>
        private int GetLoadedMulLength()
        {
            try
            {
                string mulPath = _fileIndex.MulPath;
                if (string.IsNullOrEmpty(mulPath))
                {
                    return 0;
                }

                FileInfo info = new FileInfo(mulPath);
                return info.Exists ? (int)Math.Min(info.Length, Array.MaxLength) : 0;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        private static int GetExtraFlag(int length)
        {
            // length of 0x8000 == width 128x128 else 64x64
            return length == 0x8000 ? 1 : 0;
        }

        public void Dispose()
        {
            _disposed = true;
            _fileIndex?.Dispose();
        }
    }
}
