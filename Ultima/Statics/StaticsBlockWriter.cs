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
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Ultima.Maps;

namespace Ultima.Statics
{
    /// <summary>
    /// Writes a compacted staidx/statics pair: blocks laid down back to back with no gaps, one
    /// 12-byte index record per block of the grid.
    /// </summary>
    public sealed class StaticsBlockWriter : IDisposable
    {
        private readonly Stream _index;
        private readonly Stream _statics;
        private readonly bool _leaveOpen;
        private readonly EmptyBlockStyle _emptyStyle;
        private readonly byte[] _indexBytes;

        private long _staticsPosition;
        private bool _completed;

        public StaticsBlockWriter(Stream index, Stream statics, int blockWidth, int blockHeight,
            EmptyBlockStyle emptyStyle = EmptyBlockStyle.NegativeOne, bool leaveOpen = false)
        {
            _index = index ?? throw new ArgumentNullException(nameof(index));
            _statics = statics ?? throw new ArgumentNullException(nameof(statics));
            _leaveOpen = leaveOpen;
            _emptyStyle = emptyStyle;

            BlockWidth = blockWidth;
            BlockHeight = blockHeight;

            long bytes = (long)blockWidth * blockHeight * StaticsIndexReader.IndexRecordSize;

            if (bytes > int.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(blockWidth),
                    "The configured map size needs a statics index larger than 2 GB.");
            }

            _indexBytes = new byte[bytes];

            // Blocks that are never written stay empty rather than zero.
            for (int i = 0; i < blockWidth * blockHeight; ++i)
            {
                WriteEmptyEntry(_indexBytes.AsSpan(i * StaticsIndexReader.IndexRecordSize, StaticsIndexReader.IndexRecordSize));
            }
        }

        public int BlockWidth { get; }

        public int BlockHeight { get; }

        /// <summary>Bytes written to the statics file so far.</summary>
        public long StaticsLength => _staticsPosition;

        public int BlocksWithStatics { get; private set; }

        public long TilesWritten { get; private set; }

        public void WriteBlock(int blockX, int blockY, IReadOnlyList<StaticTile> tiles, int extra)
        {
            if (_completed)
            {
                throw new InvalidOperationException("The statics pair has already been completed.");
            }

            if (blockX < 0 || blockY < 0 || blockX >= BlockWidth || blockY >= BlockHeight)
            {
                throw new ArgumentOutOfRangeException(nameof(blockX),
                    $"Block {blockX},{blockY} is outside the {BlockWidth} x {BlockHeight} block grid.");
            }

            int blockId = (blockX * BlockHeight) + blockY;
            Span<byte> record = _indexBytes.AsSpan(blockId * StaticsIndexReader.IndexRecordSize, StaticsIndexReader.IndexRecordSize);

            if (tiles == null || tiles.Count == 0)
            {
                WriteEmptyEntry(record);

                return;
            }

            int length = tiles.Count * StaticsIndexReader.TileRecordSize;

            if (_staticsPosition + length > int.MaxValue)
            {
                throw new InvalidOperationException(
                    "The output statics file would pass 2 GB, which the 32-bit index lookup cannot address.");
            }

            if (extra == -1)
            {
                extra = 0;
            }

            BinaryPrimitives.WriteInt32LittleEndian(record, (int)_staticsPosition);
            BinaryPrimitives.WriteInt32LittleEndian(record.Slice(4), length);
            BinaryPrimitives.WriteInt32LittleEndian(record.Slice(8), extra);

            if (tiles is List<StaticTile> list)
            {
                _statics.Write(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(list)));
            }
            else
            {
                var copy = new StaticTile[tiles.Count];

                for (int i = 0; i < tiles.Count; ++i)
                {
                    copy[i] = tiles[i];
                }

                _statics.Write(MemoryMarshal.AsBytes(copy.AsSpan()));
            }

            _staticsPosition += length;
            TilesWritten += tiles.Count;
            ++BlocksWithStatics;
        }

        public void Complete()
        {
            if (_completed)
            {
                return;
            }

            _index.Write(_indexBytes, 0, _indexBytes.Length);
            _index.Flush();
            _statics.Flush();

            _completed = true;
        }

        public void Dispose()
        {
            if (_leaveOpen)
            {
                return;
            }

            _index.Dispose();
            _statics.Dispose();
        }

        private void WriteEmptyEntry(Span<byte> record)
        {
            int empty = _emptyStyle == EmptyBlockStyle.Zero ? 0 : -1;

            BinaryPrimitives.WriteInt32LittleEndian(record, -1);
            BinaryPrimitives.WriteInt32LittleEndian(record.Slice(4), empty);
            BinaryPrimitives.WriteInt32LittleEndian(record.Slice(8), empty);
        }
    }
}