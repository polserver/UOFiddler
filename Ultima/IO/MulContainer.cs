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

namespace Ultima.IO
{
    /// <summary>
    /// One idx/mul pair read without a client: the raw bytes of each entry, for the decoders in this
    /// namespace (<see cref="ArtDecoder"/>, <see cref="GumpDecoder"/>, <see cref="TextureDecoder"/>).
    /// Verdata is not applied. Holds the files open until disposed; safe to read from several threads.
    /// </summary>
    /// <remarks>
    /// Entries come back as new arrays the caller owns, so they stay valid after the next read and after
    /// <see cref="Dispose"/>.
    /// </remarks>
    public sealed class MulContainer : IDisposable
    {
        private readonly FileIndex _index;
        private bool _disposed;

        private MulContainer(FileIndex index)
        {
            _index = index;
        }

        /// <summary>
        /// Opens <paramref name="idxPath"/> (12-byte records: offset, length, extra) and the
        /// <paramref name="mulPath"/> it points into.
        /// </summary>
        /// <exception cref="System.IO.FileNotFoundException">Either file does not exist.</exception>
        public static MulContainer Open(string idxPath, string mulPath)
        {
            ArgumentException.ThrowIfNullOrEmpty(idxPath);
            ArgumentException.ThrowIfNullOrEmpty(mulPath);

            return new MulContainer(new FileIndex(new MulFileAccessor(idxPath, mulPath), mulPath));
        }

        /// <summary>
        /// Number of index records: valid ids are 0 to Count - 1.
        /// </summary>
        public int Count
        {
            get
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                return _index.FileAccessor.IndexLength;
            }
        }

        /// <summary>
        /// The bytes of entry <paramref name="id"/>; null when the id is outside the index, has no entry, is
        /// empty, or the data file ends before it does.
        /// </summary>
        public byte[] Read(int id) => Read(id, out _);

        /// <summary>
        /// <see cref="Read(int)"/>, also giving the index record's extra field (the gump size, the texture
        /// size flag); 0 when there is no entry.
        /// </summary>
        public byte[] Read(int id, out int extra)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return ContainerReader.Read(_index, id, out extra);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _index.Dispose();
        }
    }
}
