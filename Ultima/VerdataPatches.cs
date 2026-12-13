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
using System.Buffers.Binary;
using System.IO;
using System.Threading;
using Ultima.Helpers;

/*
    FileIDs
    --------------
     0 - map0.mul
     1 - staidx0.mul
     2 - statics0.mul
     3 - artidx.mul
     4 - art.mul
     5 - anim.idx
     6 - anim.mul
     7 - soundidx.mul
     8 - sound.mul
     9 - texidx.mul
    10 - texmaps.mul
    11 - gumpidx.mul
    12 - gumpart.mul
    13 - multi.idx
    14 - multi.mul
    15 - skills.idx
    16 - skills.mul
    30 - tiledata.mul
    31 - animdata.mul
*/

namespace Ultima
{
    /// <summary>
    /// The patches in one client's verdata.mul. File ids are listed at the top of this file.
    /// </summary>
    public sealed class VerdataPatches : IDisposable
    {
        private readonly ClientFiles _files;
        private readonly Lock _readLock = new();
        private string _path;
        private bool _disposed;

        /// <summary>
        /// Reads the patch headers of the verdata.mul in <paramref name="files"/>.
        /// </summary>
        public VerdataPatches(ClientFiles files)
        {
            ArgumentNullException.ThrowIfNull(files);

            _files = files;
            Reload();
        }

        /// <summary>
        /// The verdata stream. Closed after a (re)load until <see cref="Seek"/> opens it again;
        /// <see cref="Stream.Null"/> when there is no verdata.mul.
        /// </summary>
        public Stream Stream { get; private set; }

        public Entry5D[] Patches { get; private set; }

        /// <summary>
        /// Re-reads the patch headers from the file the client's paths name now, closing the stream
        /// opened for the previous file.
        /// </summary>
        public void Reload()
        {
            lock (_readLock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);

                Stream?.Dispose();

                _path = _files.GetFilePath("verdata.mul");
                if (_path == null)
                {
                    Patches = Array.Empty<Entry5D>();
                    Stream = Stream.Null;
                    return;
                }

                using (Stream = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    Span<byte> countBytes = stackalloc byte[sizeof(int)];
                    Stream.ReadExactly(countBytes);
                    Patches = new Entry5D[BinaryPrimitives.ReadInt32LittleEndian(countBytes)];

                    // The table in one read. A file cut short fails on the first field it lacks, as the
                    // field-by-field read did, with the entries before it filled in.
                    const int entrySize = 5 * sizeof(int);
                    long tableLength = Math.Min((long)Patches.Length * entrySize, Stream.Length - Stream.Position);
                    byte[] table = new byte[Math.Max(tableLength, 0)];
                    Stream.ReadExactly(table);

                    SpanReader reader = new SpanReader(table);
                    for (int i = 0; i < Patches.Length; ++i)
                    {
                        Patches[i].File = reader.ReadInt32();
                        Patches[i].Index = reader.ReadInt32();
                        Patches[i].Lookup = reader.ReadInt32();
                        Patches[i].Length = reader.ReadInt32();
                        Patches[i].Extra = reader.ReadInt32();
                    }
                }
            }
        }

        /// <summary>
        /// Reads a patch into a stream of its own. Every client file shares the one verdata stream,
        /// so seek and read are done under a lock and callers never touch the shared position.
        /// </summary>
        /// <remarks>
        /// A short or missing verdata.mul gives a shorter stream; the caller's read then fails the
        /// same way it did when reading the shared stream directly.
        /// </remarks>
        public Stream ReadPatch(int lookup, int length)
        {
            byte[] buffer = ReadPatchBytes(lookup, length, out int read);
            return new MemoryStream(buffer, 0, read, false);
        }

        /// <summary>
        /// The bytes <see cref="ReadPatch"/> returns: the first <paramref name="read"/> bytes of the
        /// result, fewer than <paramref name="length"/> when verdata.mul ends first.
        /// </summary>
        internal byte[] ReadPatchBytes(int lookup, int length, out int read)
        {
            if (length <= 0)
            {
                read = 0;
                return Array.Empty<byte>();
            }

            byte[] buffer = new byte[length];
            lock (_readLock)
            {
                Seek(lookup);
                read = Stream.ReadAtLeast(buffer, length, throwOnEndOfStream: false);
            }

            return buffer;
        }

        /// <summary>
        /// Moves the shared stream to <paramref name="lookup"/>, opening the file first if the stream
        /// is closed.
        /// </summary>
        public void Seek(int lookup)
        {
            if ((Stream?.CanRead != true || !Stream.CanSeek) && _path != null)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);

                Stream = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read);
            }

            _ = Stream.Seek(lookup, SeekOrigin.Begin);
        }

        /// <summary>
        /// Closes the verdata stream. <see cref="Patches"/> stays readable.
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
                Stream?.Dispose();
            }
        }
    }
}
