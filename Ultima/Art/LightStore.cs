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
using System.IO;
using System.Runtime.InteropServices;
using Ultima.Imaging;
using Ultima.IO;

namespace Ultima.Art
{
    public sealed class LightStore : ILightStore
    {
        private readonly ClientFiles _files;
        private readonly Func<VerdataPatches> _verdata;
        private readonly ClientOptions _options;
        private FileIndex _fileIndex;
        private bool _disposed;
        private UoImage[] _cache = new UoImage[100];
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
            _cache = new UoImage[100];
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
        /// <param name="image">Frozen by this call</param>
        /// <exception cref="ArgumentException">Thrown when the image is not Argb1555</exception>
        public void Replace(int index, UoImage image)
        {
            if (image != null && image.Format != UoPixelFormat.Argb1555)
            {
                throw new ArgumentException($"Light images must be {UoPixelFormat.Argb1555}, got {image.Format}.", nameof(image));
            }

            _cache[index] = image?.Freeze();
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
        /// Returns the frozen image of given index
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public UoImage GetLight(int index)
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

            UoImage image = ReadLight(index);

            if (image != null && _options.CacheData)
            {
                _cache[index] = image;
            }

            return image;
        }

        /// <summary>
        /// Decodes light <paramref name="index"/> from the file, without looking at or filling the cache.
        /// </summary>
        private UoImage ReadLight(int index)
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

                // Read before the image is made, so a short file throws EndOfStreamException first, as it did.
                ReadOnlySpan<byte> data = entry.GetBytes();
                return DecodeLight(data, width, height);
            }
        }

        /// <summary>
        /// One signed brightness byte per pixel, row by row. An entry shorter than
        /// <paramref name="width"/> x <paramref name="height"/> is decoded from a copy padded with zeros:
        /// the pixels past its end used to come from whatever followed it in a pooled buffer.
        /// </summary>
        private static UoImage DecodeLight(ReadOnlySpan<byte> data, int width, int height)
        {
            UoImage image = new UoImage(width, height, UoPixelFormat.Argb1555);

            byte[] padded = null;
            int pixels = width * height;
            if (data.Length < pixels)
            {
                padded = ArrayPool<byte>.Shared.Rent(pixels);
                data.CopyTo(padded);
                padded.AsSpan(data.Length, pixels - data.Length).Clear();
                data = padded.AsSpan(0, pixels);
            }

            Span<ushort> dest = image.GetWritablePixels16();
            ReadOnlySpan<sbyte> source = MemoryMarshal.Cast<byte, sbyte>(data.Slice(0, pixels));
            for (int i = 0; i < dest.Length; ++i)
            {
                int value = source[i];
                dest[i] = (ushort)(((0x1f + value) << 10) + ((0x1F + value) << 5) + (0x1F + value));
            }

            if (padded != null)
            {
                ArrayPool<byte>.Shared.Return(padded);
            }

            return image.Freeze();
        }

        public void Save(string path)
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
                        UoImage image = _removed[index] ? null : _cache[index] ?? ReadLight(index);

                        int record = index * 3;

                        if (image == null)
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

                        int width = image.Width;
                        int height = image.Height;
                        int length = width * height;
                        if (entry.Length < length)
                        {
                            ArrayPool<byte>.Shared.Return(entry);
                            entry = null;
                            entry = ArrayPool<byte>.Shared.Rent(length);
                        }

                        EncodeLight(image.Pixels16, entry);

                        fsmul.Write(entry, 0, length);

                        idxRecords[record] = position; //lookup
                        idxRecords[record + 1] = length;
                        idxRecords[record + 2] = (height << 16) + width; // TODO: first should be image.Width?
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
        /// One signed brightness byte per pixel of a light, row by row.
        /// </summary>
        private static void EncodeLight(ReadOnlySpan<ushort> pixels, byte[] dest)
        {
            for (int i = 0; i < pixels.Length; ++i)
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

                ushort ccur = pixels[i];
                sbyte value = 0;

                if (ccur > 0) // Zero should stay zero cause it means transparence
                {
                    value = (sbyte)(((ccur >> 10) & 0xffff) - 0x1f);
                }

                if (value > 0) // wtf? but it works...
                {
                    --value;
                }

                dest[i] = (byte)value;
            }
        }

        public void Dispose()
        {
            _disposed = true;
            _fileIndex?.Dispose();
        }
    }
}
