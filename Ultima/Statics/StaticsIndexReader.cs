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
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using Ultima.IO;
using Ultima.Maps;

namespace Ultima.Statics
{
    /// <summary>
    /// Reads a staidx/statics pair block by block, with the bounds and length checks the format
    /// needs. Shared by the defrag, the region copy and the diff apply so those checks exist once.
    /// </summary>
    /// <remarks>
    /// The index is a flat array of 12-byte {lookup, length, extra} records addressed as
    /// blockX * blockHeight + blockY, and lookup == -1 means the block has no statics.
    /// </remarks>
    public sealed class StaticsIndexReader : IDisposable
    {
        internal const int IndexRecordSize = 12;
        internal const int TileRecordSize = 7;

        private readonly Stream _statics;
        private readonly bool _leaveOpen;
        private readonly Stream _index;

        private byte[] _buffer = Array.Empty<byte>();

        public StaticsIndexReader(Stream index, Stream statics, int blockWidth, int blockHeight,
            IList<string> warnings = null, bool leaveOpen = false, string label = null)
        {
            _index = index ?? throw new ArgumentNullException(nameof(index));
            _statics = statics ?? throw new ArgumentNullException(nameof(statics));
            _leaveOpen = leaveOpen;

            BlockWidth = blockWidth;
            BlockHeight = blockHeight;
            Label = label ?? "staidx";

            int blockCount = blockWidth * blockHeight;

            EntriesInFile = (int)Math.Min(index.Length / IndexRecordSize, int.MaxValue / IndexRecordSize);
            Entries = new Entry3D[Math.Max(EntriesInFile, blockCount)];

            index.Seek(0, SeekOrigin.Begin);
            index.ReadExactly(MemoryMarshal.AsBytes(Entries.AsSpan(0, EntriesInFile)));

            // A short index is not an error - the tail is simply empty, which is how TileMatrix
            // treats it too.
            for (int i = EntriesInFile; i < Entries.Length; ++i)
            {
                Entries[i].Lookup = -1;
                Entries[i].Length = -1;
                Entries[i].Extra = -1;
            }

            if (EntriesInFile < blockCount)
            {
                warnings?.Add(string.Format(CultureInfo.InvariantCulture,
                    "{0} only covers {1:N0} of the {2:N0} blocks the configured map size needs. The remaining blocks are empty.",
                    Label, EntriesInFile, blockCount));
            }
        }

        public static StaticsIndexReader Open(string indexPath, string staticsPath, int blockWidth, int blockHeight,
            IList<string> warnings = null)
        {
            FileStream index = null;
            FileStream statics = null;

            try
            {
                index = new FileStream(indexPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan);
                statics = new FileStream(staticsPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);

                return new StaticsIndexReader(index, statics, blockWidth, blockHeight, warnings, false,
                    Path.GetFileName(indexPath));
            }
            catch
            {
                index?.Dispose();
                statics?.Dispose();

                throw;
            }
        }

        public int BlockWidth { get; }

        public int BlockHeight { get; }

        /// <summary>How many 12-byte records the index file actually holds.</summary>
        public int EntriesInFile { get; }

        /// <summary>One entry per block of the configured grid, padded with the empty sentinel.</summary>
        public Entry3D[] Entries { get; }

        public string Label { get; }

        public long StaticsLength => _statics.Length;

        /// <summary>Whether a block coordinate is inside the configured grid.</summary>
        public bool Contains(int blockX, int blockY)
        {
            return blockX >= 0 && blockY >= 0 && blockX < BlockWidth && blockY < BlockHeight;
        }

        public Entry3D GetEntry(int blockX, int blockY)
        {
            if (!Contains(blockX, blockY))
            {
                return new Entry3D { Lookup = -1, Length = -1, Extra = -1 };
            }

            return Entries[(blockX * BlockHeight) + blockY];
        }

        /// <summary>
        /// Appends a block's statics to <paramref name="into"/>, which is not cleared. A block that
        /// is empty, out of range or damaged adds nothing and is reported rather than thrown.
        /// </summary>
        /// <returns>How many statics were appended.</returns>
        public int ReadBlock(int blockX, int blockY, List<StaticTile> into, IList<string> warnings = null,
            StaticsBlockProblems problems = null)
        {
            if (!Contains(blockX, blockY))
            {
                warnings?.Add(string.Format(CultureInfo.InvariantCulture,
                    "Block {0},{1} is outside the {2} x {3} block grid of {4} and was read as empty.",
                    blockX, blockY, BlockWidth, BlockHeight, Label));

                problems?.CountOutOfRange();

                return 0;
            }

            Entry3D entry = Entries[(blockX * BlockHeight) + blockY];

            if (entry.Lookup < 0 || entry.Length <= 0)
            {
                return 0;
            }

            int length = entry.Length;

            if (entry.Lookup >= _statics.Length)
            {
                warnings?.Add(string.Format(CultureInfo.InvariantCulture,
                    "Block {0},{1} points at offset {2:N0}, past the end of the statics file. It was treated as empty.",
                    blockX, blockY, entry.Lookup));

                problems?.CountBadLookup();

                return 0;
            }

            long available = _statics.Length - entry.Lookup;

            if (length > available)
            {
                warnings?.Add(string.Format(CultureInfo.InvariantCulture,
                    "Block {0},{1} claims {2:N0} bytes but only {3:N0} remain in the statics file. It was clamped.",
                    blockX, blockY, length, available));

                problems?.CountBadLookup();

                length = (int)(available - (available % TileRecordSize));
            }

            if (length % TileRecordSize != 0)
            {
                warnings?.Add(string.Format(CultureInfo.InvariantCulture,
                    "Block {0},{1} has a length of {2} bytes, which is not a whole number of {3}-byte statics. The trailing {4} bytes were dropped.",
                    blockX, blockY, length, TileRecordSize, length % TileRecordSize));

                problems?.CountBadLength();

                length -= length % TileRecordSize;
            }

            if (length <= 0)
            {
                return 0;
            }

            if (_buffer.Length < length)
            {
                _buffer = new byte[Math.Max(length, 4096)];
            }

            _statics.Seek(entry.Lookup, SeekOrigin.Begin);
            _statics.ReadExactly(_buffer, 0, length);

            ReadOnlySpan<StaticTile> source = MemoryMarshal.Cast<byte, StaticTile>(_buffer.AsSpan(0, length));

            for (int i = 0; i < source.Length; ++i)
            {
                into.Add(source[i]);
            }

            return source.Length;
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
    }
}