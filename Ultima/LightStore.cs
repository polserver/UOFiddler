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
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace Ultima
{
    public sealed class LightStore : ILightStore
    {
        private readonly ClientFiles _files;
        private readonly Func<VerdataPatches> _verdata;
        private readonly ClientOptions _options;
        private FileIndex _fileIndex;
        private bool _disposed;
        private Bitmap[] _cache = new Bitmap[100];
        private bool[] _removed = new bool[100];

        public LightStore(ClientFiles files, Func<VerdataPatches> verdata, ClientOptions options)
        {
            ArgumentNullException.ThrowIfNull(files);
            ArgumentNullException.ThrowIfNull(verdata);
            ArgumentNullException.ThrowIfNull(options);

            _files = files;
            _verdata = verdata;
            _options = options;
            _fileIndex = new FileIndex(_files, _verdata, "lightidx.mul", "light.mul", 100, -1);
        }

        /// <summary>
        /// ReReads light.mul
        /// </summary>
        public void Reload()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            _fileIndex?.Dispose();
            _fileIndex = new FileIndex(_files, _verdata, "lightidx.mul", "light.mul", 100, -1);
            _cache = new Bitmap[100];
            _removed = new bool[100];
        }

        /// <summary>
        /// Gets count of defined lights
        /// </summary>
        /// <returns></returns>
        public int GetCount()
        {
            string idxPath = _files.GetFilePath("lightidx.mul");
            if (idxPath == null)
            {
                return 0;
            }

            using (var index = new FileStream(idxPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                return (int)(index.Length / 12);
            }
        }

        /// <summary>
        /// Tests if given index is valid
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public bool TestLight(int index)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (_removed[index])
            {
                return false;
            }

            if (_cache[index] != null)
            {
                return true;
            }

            if (!_fileIndex.TryRead(index, out FileIndex.EntryBytes entry))
            {
                return false;
            }

            int extra = entry.Entry.Extra;
            entry.Dispose();

            int width = (extra & 0xFFFF);
            int height = ((extra >> 16) & 0xFFFF);

            return (width > 0) && (height > 0);
        }

        /// <summary>
        /// Removes Light <see cref="_removed"/>
        /// </summary>
        /// <param name="index"></param>
        public void Remove(int index)
        {
            _removed[index] = true;
        }

        /// <summary>
        /// Replaces Light
        /// </summary>
        /// <param name="index"></param>
        /// <param name="bmp"></param>
        public void Replace(int index, Bitmap bmp)
        {
            _cache[index] = bmp;
            _removed[index] = false;
        }

        public byte[] GetRawLight(int index, out int width, out int height)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            width = 0;
            height = 0;
            if (_removed[index])
            {
                return null;
            }

            if (!_fileIndex.TryRead(index, out FileIndex.EntryBytes entry))
            {
                return null;
            }

            using (entry)
            {
                int extra = entry.Entry.Extra;
                width = (extra & 0xFFFF);
                height = ((extra >> 16) & 0xFFFF);

                return entry.GetBytes().ToArray();
            }
        }
        /// <summary>
        /// Returns Bitmap of given index
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public Bitmap GetLight(int index)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (_removed[index])
            {
                return null;
            }

            if (_cache[index] != null)
            {
                return _cache[index];
            }

            Bitmap bmp = ReadLight(index);

            if (bmp != null && _options.CacheData)
            {
                _cache[index] = bmp;
            }

            return bmp;
        }

        /// <summary>
        /// Decodes light <paramref name="index"/> from the file, without looking at or filling the cache.
        /// </summary>
        private Bitmap ReadLight(int index)
        {
            if (!_fileIndex.TryRead(index, out FileIndex.EntryBytes entry))
            {
                return null;
            }

            using (entry)
            {
                int extra = entry.Entry.Extra;
                int width = (extra & 0xFFFF);
                int height = ((extra >> 16) & 0xFFFF);

                // Read before the bitmap is made, so a short file throws EndOfStreamException first, as it did.
                ReadOnlySpan<byte> data = entry.GetBytes();
                return DecodeLight(data, width, height);
            }
        }

        /// <summary>
        /// One signed brightness byte per pixel, row by row. An entry shorter than
        /// <paramref name="width"/> x <paramref name="height"/> is decoded from a copy padded with zeros:
        /// the pixels past its end used to come from whatever followed it in a pooled buffer.
        /// </summary>
        private static unsafe Bitmap DecodeLight(ReadOnlySpan<byte> data, int width, int height)
        {
            Bitmap bmp = new Bitmap(width, height, PixelFormat.Format16bppArgb1555);

            byte[] padded = null;
            int pixels = width * height;
            if (data.Length < pixels)
            {
                padded = ArrayPool<byte>.Shared.Rent(pixels);
                data.CopyTo(padded);
                padded.AsSpan(data.Length, pixels - data.Length).Clear();
                data = padded.AsSpan(0, pixels);
            }

            BitmapData bd = bmp.LockBits(
                new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format16bppArgb1555);

            try
            {
                ushort* line = (ushort*)bd.Scan0;
                int delta = bd.Stride >> 1;

                fixed (byte* bytes = data)
                {
                    sbyte* bindat = (sbyte*)bytes;
                    for (int y = 0; y < height; ++y, line += delta)
                    {
                        ushort* cur = line;
                        ushort* end = cur + width;

                        while (cur < end)
                        {
                            sbyte value = *bindat++;
                            *cur++ = (ushort)(((0x1f + value) << 10) + ((0x1F + value) << 5) + (0x1F + value));
                        }
                    }
                }
            }
            finally
            {
                bmp.UnlockBits(bd);

                if (padded != null)
                {
                    ArrayPool<byte>.Shared.Return(padded);
                }
            }

            return bmp;
        }

        public unsafe void Save(string path)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            string idx = Path.Combine(path, "lightidx.mul");
            string mul = Path.Combine(path, "light.mul");

            // Three ints per entry (lookup, length, extra), written in one call at the end.
            int[] idxRecords = new int[_cache.Length * 3];
            byte[] entry = ArrayPool<byte>.Shared.Rent(64 * 64);
            try
            {
                using (FileStream fsidx = new FileStream(idx, FileMode.Create, FileAccess.Write, FileShare.Write))
                using (FileStream fsmul = new FileStream(mul, FileMode.Create, FileAccess.Write, FileShare.Write))
                {
                    // Offset of the next entry in light.mul.
                    int position = 0;

                    for (int index = 0; index < _cache.Length; index++)
                    {
                        // An entry nobody has read or replaced is decoded for the save only: caching it would
                        // leave the whole file decoded in memory after the save.
                        Bitmap bmp = _removed[index] ? null : _cache[index];
                        Bitmap decoded = null;
                        if (bmp == null && !_removed[index])
                        {
                            decoded = ReadLight(index);
                            bmp = decoded;
                        }

                        int record = index * 3;

                        if (bmp == null)
                        {
                            // TODO: check what should be here because ServUO version has the version below
                            /*
                            binidx.Write(-1); // lookup
                            binidx.Write(-1); // length
                            binidx.Write(-1); // extra
                             */
                            idxRecords[record] = -1; // lookup
                            idxRecords[record + 1] = 0; // length
                            idxRecords[record + 2] = 0; // extra
                            continue;
                        }

                        int width = bmp.Width;
                        int height = bmp.Height;
                        int length = width * height;
                        if (entry.Length < length)
                        {
                            ArrayPool<byte>.Shared.Return(entry);
                            entry = null;
                            entry = ArrayPool<byte>.Shared.Rent(length);
                        }

                        BitmapData bd = bmp.LockBits(
                            new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly,
                            PixelFormat.Format16bppArgb1555);
                        try
                        {
                            EncodeLight(bd, width, height, entry);
                        }
                        finally
                        {
                            bmp.UnlockBits(bd);
                            decoded?.Dispose();
                        }

                        fsmul.Write(entry, 0, length);

                        idxRecords[record] = position; //lookup
                        idxRecords[record + 1] = length;
                        idxRecords[record + 2] = (height << 16) + width; // TODO: first should be bmp.Width?
                        position += length;
                    }

                    fsidx.Write(MemoryMarshal.AsBytes(idxRecords.AsSpan()));
                }
            }
            finally
            {
                if (entry != null)
                {
                    ArrayPool<byte>.Shared.Return(entry);
                }
            }
        }

        /// <summary>
        /// One signed brightness byte per pixel of a locked light, row by row.
        /// </summary>
        private static unsafe void EncodeLight(BitmapData bd, int width, int height, byte[] dest)
        {
            ushort* line = (ushort*)bd.Scan0;
            int delta = bd.Stride >> 1;
            int count = 0;

            for (int y = 0; y < height; ++y, line += delta)
            {
                ushort* cur = line;
                ushort* end = cur + width;
                while (cur < end)
                {
                    // TODO: maybe this below will be better replacement? Needs checking. It comes from ServUO Ultima.dll version
                    /*
                    var value = (sbyte)(((*cur++ >> 10) & 0xffff) - 0x1f);
                    if (value > 0) // wtf? but it works...
                    {
                        --value;
                    }

                    binmul.Write(value);
                    */

                    ushort ccur = *cur++;
                    sbyte value = 0;

                    if (ccur > 0) // Zero should stay zero cause it means transparence
                    {
                        value = (sbyte)(((ccur >> 10) & 0xffff) - 0x1f);
                    }

                    if (value > 0) // wtf? but it works...
                    {
                        --value;
                    }

                    dest[count++] = (byte)value;
                }
            }
        }

        public void Dispose()
        {
            _disposed = true;
            _fileIndex?.Dispose();
        }
    }
}
