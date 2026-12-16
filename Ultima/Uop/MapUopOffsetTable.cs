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

namespace Ultima.Uop
{
    /// <summary>
    /// Maps an offset in the virtual map mul onto the map UOP that holds it: the chunks laid end to end
    /// in chunk order, each found by a binary search over where it ends.
    /// </summary>
    /// <remarks>
    /// An absent chunk still covers its blocks: it gets the size of the largest chunk so the blocks
    /// after it keep their place, and an offset inside it resolves past the end of the file.
    /// </remarks>
    internal sealed class MapUopOffsetTable
    {
        private readonly MapUopEntry[] _entries;
        private readonly long[] _ends;

        public MapUopOffsetTable(MapUopEntry[] entries)
        {
            _entries = entries;

            long fullChunk = 0;
            foreach (MapUopEntry entry in entries)
            {
                fullChunk = Math.Max(fullChunk, entry.Length);
            }

            // Every size is at least zero, so the ends never decrease and can be searched.
            _ends = new long[entries.Length];
            long position = 0;
            for (int i = 0; i < entries.Length; i++)
            {
                position += entries[i].IsPresent ? entries[i].Length : fullChunk;
                _ends[i] = position;
            }
        }

        /// <summary>
        /// The file offset of <paramref name="offset"/>, or <paramref name="fileLength"/> when it lies in an
        /// absent chunk or past the last one.
        /// </summary>
        public long Resolve(long offset, long fileLength)
        {
            // The first chunk that ends after the offset.
            int low = 0;
            int high = _ends.Length;
            while (low < high)
            {
                int middle = low + ((high - low) >> 1);
                if (_ends[middle] > offset)
                {
                    high = middle;
                }
                else
                {
                    low = middle + 1;
                }
            }

            if (low == _ends.Length || !_entries[low].IsPresent)
            {
                return fileLength;
            }

            long start = low == 0 ? 0 : _ends[low - 1];
            return _entries[low].Offset + (offset - start);
        }
    }
}
