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
    /// One legacy-MUL UOP file (artLegacyMUL.uop, gumpartLegacyMUL.uop, soundLegacyMUL.uop, ...) read
    /// without a client: the bytes of each entry id, decompressed. Holds the file open until disposed;
    /// safe to read from several threads.
    /// </summary>
    /// <remarks>
    /// Entries are found by the names the client hashes: <c>build/&lt;file name, lower case, no
    /// extension&gt;/&lt;id:D8&gt;&lt;extension&gt;</c>. Entries come back as new arrays the caller owns,
    /// so they stay valid after the next read and after <see cref="Dispose"/>. A gump entry keeps its
    /// leading width and height (two int32s); see <see cref="GumpDecoder.Decode"/>.
    /// </remarks>
    public sealed class UopContainer : IDisposable
    {
        private readonly FileIndex _index;
        private bool _disposed;

        private UopContainer(FileIndex index)
        {
            _index = index;
        }

        /// <summary>
        /// Opens <paramref name="uopPath"/> and maps the entries for ids 0 to
        /// <paramref name="entryCount"/> - 1, named with <paramref name="entryExtension"/> (".tga" for art,
        /// ".dat" for gumps and sounds).
        /// </summary>
        /// <exception cref="System.IO.FileNotFoundException">The file does not exist.</exception>
        /// <exception cref="ArgumentException">The file is not a UOP container.</exception>
        public static UopContainer Open(string uopPath, int entryCount, string entryExtension = ".dat")
        {
            ArgumentException.ThrowIfNullOrEmpty(uopPath);
            ArgumentOutOfRangeException.ThrowIfNegative(entryCount);
            ArgumentNullException.ThrowIfNull(entryExtension);

            UopFileAccessor accessor = new UopFileAccessor(uopPath, entryExtension, entryCount, 0, false);
            return new UopContainer(new FileIndex(accessor, uopPath));
        }

        /// <summary>
        /// Number of ids the container was opened for: valid ids are 0 to Count - 1.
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
        /// The decompressed bytes of entry <paramref name="id"/>; null when the id is outside the container,
        /// has no entry, is empty, does not decompress, or the file ends before it does.
        /// </summary>
        /// <exception cref="NotSupportedException">The entry uses a compression the SDK does not know.</exception>
        public byte[] Read(int id)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return ContainerReader.Read(_index, id, out _);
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
