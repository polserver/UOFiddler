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
using System.IO;
using Ultima.Helpers;

namespace Ultima.Uop
{
    /// <summary>
    /// One record of a UOP entry table.
    /// </summary>
    internal readonly struct UopTableEntry
    {
        public UopTableEntry(long offset, int headerLength, int compressedLength, int decompressedLength, ulong hash, uint dataHash, short flag)
        {
            Offset = offset;
            HeaderLength = headerLength;
            CompressedLength = compressedLength;
            DecompressedLength = decompressedLength;
            Hash = hash;
            DataHash = dataHash;
            Flag = flag;
        }

        public long Offset { get; }
        public int HeaderLength { get; }
        public int CompressedLength { get; }
        public int DecompressedLength { get; }
        public ulong Hash { get; }
        public uint DataHash { get; }
        public short Flag { get; }
    }

    /// <summary>
    /// Walks the entry table of a UOP container block by block, reading each block's entries in a few
    /// bounded reads rather than field by field: from a stream, or from the whole file in memory.
    /// </summary>
    /// <remarks>
    /// Behaves as the field-by-field BinaryReader walk it replaces: the first block is read at the
    /// header's offset whatever it is, later blocks until one links to 0. A table cut short hands out
    /// every complete entry before the cut, then throws <see cref="EndOfStreamException"/>; a negative
    /// block offset throws <see cref="IOException"/> on the seek to it. On a stream the walk ends with
    /// the stream at 0, where the old <c>Seek(nextBlock) != 0</c> loop left it. In memory, a block offset past
    /// <see cref="int.MaxValue"/> throws <see cref="ArgumentOutOfRangeException"/> where a stream would find
    /// the end of the file.
    /// </remarks>
    internal ref struct UopTableReader
    {
        public const uint Magic = 0x50594D;

        // File header: magic, version, signature, first table block, block capacity, file count.
        private const int _headerSize = 28;

        // Table block header: file count, next block.
        private const int _blockHeaderSize = 12;

        // Table entry: offset, header length, compressed length, decompressed length, name hash, data hash, flag.
        private const int _entrySize = 34;

        private const int _entriesPerRead = 1024;

        private readonly Stream _stream;
        private SpanReader _file;
        private byte[] _buffer;

        // Entries read but not yet handed out.
        private ReadOnlySpan<byte> _pending;

        // Entries of the current block not yet read.
        private int _unread;
        private long _nextBlock;
        private bool _started;
        private bool _cut;
        private bool _done;

        /// <summary>
        /// Walks the table of <paramref name="stream"/>, from its start. Dispose the reader when done.
        /// </summary>
        public UopTableReader(Stream stream)
        {
            ArgumentNullException.ThrowIfNull(stream);

            _stream = stream;
            _file = default;
            _buffer = null;
            _pending = default;
            _unread = 0;
            _nextBlock = 0;
            _started = false;
            _cut = false;
            _done = false;
            FileCount = 0;
        }

        /// <summary>
        /// Walks the table of a whole container held in <paramref name="file"/>.
        /// </summary>
        public UopTableReader(ReadOnlySpan<byte> file)
        {
            _stream = null;
            _file = new SpanReader(file);
            _buffer = null;
            _pending = default;
            _unread = 0;
            _nextBlock = 0;
            _started = false;
            _cut = false;
            _done = false;
            FileCount = 0;
        }

        /// <summary>
        /// The file count the header declares.
        /// </summary>
        public int FileCount { get; private set; }

        /// <summary>
        /// Reads the file header. False when the first four bytes are not the UOP magic; a header cut
        /// short throws <see cref="EndOfStreamException"/>.
        /// </summary>
        public bool ReadHeader()
        {
            Span<byte> header = stackalloc byte[_headerSize];

            Seek(0);
            Read(header[..4]);

            if (BinaryPrimitives.ReadUInt32LittleEndian(header) != Magic)
            {
                return false;
            }

            // version, signature, first table block, block capacity, file count
            Read(header[4..]);
            _nextBlock = BinaryPrimitives.ReadInt64LittleEndian(header[12..]);
            FileCount = BinaryPrimitives.ReadInt32LittleEndian(header[24..]);

            return true;
        }

        /// <summary>
        /// The next table entry, empty ones (offset 0) included. False after the last block.
        /// </summary>
        public bool MoveNext(out UopTableEntry entry)
        {
            while (_pending.IsEmpty)
            {
                if (_cut)
                {
                    throw new EndOfStreamException("Unable to read beyond the end of the stream.");
                }

                if (_unread > 0)
                {
                    ReadEntries();
                    continue;
                }

                if (_done || !NextBlock())
                {
                    entry = default;
                    return false;
                }
            }

            ReadOnlySpan<byte> record = _pending[.._entrySize];
            _pending = _pending[_entrySize..];

            entry = new UopTableEntry(
                BinaryPrimitives.ReadInt64LittleEndian(record),
                BinaryPrimitives.ReadInt32LittleEndian(record[8..]),
                BinaryPrimitives.ReadInt32LittleEndian(record[12..]),
                BinaryPrimitives.ReadInt32LittleEndian(record[16..]),
                BinaryPrimitives.ReadUInt64LittleEndian(record[20..]),
                BinaryPrimitives.ReadUInt32LittleEndian(record[28..]),
                BinaryPrimitives.ReadInt16LittleEndian(record[32..]));

            return true;
        }

        private bool NextBlock()
        {
            if (_started && _nextBlock == 0)
            {
                _done = true;

                // Where the old loop left the stream: its last Seek(nextBlock) went to 0.
                Seek(0);
                return false;
            }

            _started = true;

            Span<byte> blockHeader = stackalloc byte[_blockHeaderSize];
            Seek(_nextBlock);
            Read(blockHeader);

            _unread = BinaryPrimitives.ReadInt32LittleEndian(blockHeader);
            _nextBlock = BinaryPrimitives.ReadInt64LittleEndian(blockHeader[4..]);

            return true;
        }

        /// <summary>
        /// Reads the next entries of the block in one bounded read, so a corrupt count runs into the end of
        /// the file rather than into a huge buffer. Entries before a cut are kept and handed out first.
        /// </summary>
        private void ReadEntries()
        {
            int wanted = Math.Min(_unread, _entriesPerRead);
            int wantedBytes = wanted * _entrySize;
            ReadOnlySpan<byte> read;

            if (_stream != null)
            {
                _buffer ??= ArrayPool<byte>.Shared.Rent(_entriesPerRead * _entrySize);
                int count = _stream.ReadAtLeast(_buffer.AsSpan(0, wantedBytes), wantedBytes, throwOnEndOfStream: false);
                read = _buffer.AsSpan(0, count);
            }
            else
            {
                read = _file.ReadBytesUpTo(wantedBytes);
            }

            int complete = read.Length / _entrySize;
            _pending = read[..(complete * _entrySize)];

            if (complete < wanted)
            {
                _cut = true;
                _unread = 0;
            }
            else
            {
                _unread -= wanted;
            }
        }

        private void Seek(long position)
        {
            if (_stream != null)
            {
                _stream.Seek(position, SeekOrigin.Begin);
            }
            else
            {
                _file.Seek(position);
            }
        }

        private void Read(scoped Span<byte> destination)
        {
            if (_stream != null)
            {
                _stream.ReadExactly(destination);
            }
            else
            {
                _file.ReadBytes(destination.Length).CopyTo(destination);
            }
        }

        public void Dispose()
        {
            if (_buffer != null)
            {
                ArrayPool<byte>.Shared.Return(_buffer);
                _buffer = null;
            }

            _pending = default;
        }
    }
}
