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
using Microsoft.Win32.SafeHandles;
using UoFiddler.Controls.Forms;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// The file work of <see cref="MapReplaceTilesForm"/>: writes a copy of a facet's map or statics with
    /// the tiles of the replacement areas swapped. Sources are read in blocks into a buffer and parsed
    /// from spans.
    /// </summary>
    internal static class MapTileReplacer
    {
        // A map block on disk: a 4-byte header and 64 three-byte tiles.
        private const int _mapBlockSize = 196;

        // A staidx record: lookup, length, extra.
        private const int _indexRecordSize = 12;

        // A static on disk: id, x, y, z and hue.
        private const int _staticSize = 7;

        private const int _staticsPerRead = 4096;

        /// <summary>
        /// Writes map{<paramref name="map"/>}.mul into <paramref name="outputDirectory"/>: every block of the
        /// <paramref name="width"/> x <paramref name="height"/> facet from <paramref name="mapPath"/>, land
        /// ids of 0x4000 and up set to 0 and the others replaced as <paramref name="toReplace"/> says.
        /// From the first block the source does not hold in full, every block is written as zeroes.
        /// </summary>
        internal static void ReplaceMap(string mapPath, string outputDirectory, int map, int width, int height,
            List<ModArea> toReplace)
        {
            using FileStream source = new FileStream(mapPath, FileMode.Open, FileAccess.Read, FileShare.Read);

            int blockX = width >> 3;
            int blockY = height >> 3;

            string mul = Path.Combine(outputDirectory, $"map{map}.mul");
            using FileStream output = new FileStream(mul, FileMode.Create, FileAccess.Write, FileShare.Write);

            // Blocks are stored column after column, so a column is one sequential read and one write.
            byte[] column = new byte[Math.Max(blockY, 0) * _mapBlockSize];
            bool filling = false;

            for (int x = 0; x < blockX; ++x)
            {
                int read = filling ? 0 : source.ReadAtLeast(column, column.Length, throwOnEndOfStream: false);
                int complete = read / _mapBlockSize;

                for (int y = 0; y < blockY; ++y)
                {
                    Span<byte> block = column.AsSpan(y * _mapBlockSize, _mapBlockSize);

                    if (y >= complete)
                    {
                        filling = true;
                        block.Clear();
                        continue;
                    }

                    for (int i = 0; i < 64; ++i)
                    {
                        Span<byte> tile = block.Slice(4 + (i * 3), 2);
                        ushort tileId = BinaryPrimitives.ReadUInt16LittleEndian(tile);
                        int temp = ModArea.IsLandReplace(toReplace, tileId, x, y, i);

                        if (tileId >= 0x4000)
                        {
                            tileId = 0;
                        }
                        else if (temp != -1)
                        {
                            tileId = (ushort)temp;
                        }

                        BinaryPrimitives.WriteUInt16LittleEndian(tile, tileId);
                    }
                }

                output.Write(column);
            }
        }

        /// <summary>
        /// Writes staidx{<paramref name="map"/>}.mul and statics{<paramref name="map"/>}.mul into
        /// <paramref name="outputDirectory"/>: the statics of every block, ids above
        /// <paramref name="maxItemId"/> dropped, negative hues set to 0 and ids replaced as
        /// <paramref name="toReplace"/> says. Does nothing when <paramref name="staticsPath"/> is null.
        /// </summary>
        /// <remarks>
        /// From the first block the index does not hold in full, or whose statics the data file cuts short,
        /// every block is written as empty. The statics of a cut block read before the cut stay in the data
        /// file, unreferenced.
        /// </remarks>
        internal static void ReplaceStatic(string indexPath, string staticsPath, string outputDirectory, int map,
            int width, int height, List<ModArea> toReplace, int maxItemId)
        {
            using FileStream index = new FileStream(indexPath, FileMode.Open, FileAccess.Read, FileShare.Read);

            if (staticsPath == null)
            {
                return;
            }

            using FileStream statics = new FileStream(staticsPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            SafeFileHandle staticsHandle = statics.SafeFileHandle;

            int blockX = width >> 3;
            int blockY = height >> 3;

            string idx = Path.Combine(outputDirectory, $"staidx{map}.mul");
            string mul = Path.Combine(outputDirectory, $"statics{map}.mul");
            using FileStream indexOutput = new FileStream(idx, FileMode.Create, FileAccess.Write, FileShare.Write);
            using FileStream mulOutput = new FileStream(mul, FileMode.Create, FileAccess.Write, FileShare.Write);

            byte[] indexColumn = new byte[Math.Max(blockY, 0) * _indexRecordSize];
            byte[] input = new byte[_staticsPerRead * _staticSize];
            byte[] output = new byte[_staticsPerRead * _staticSize];
            long mulPosition = 0;
            bool failed = false;

            for (int x = 0; x < blockX; ++x)
            {
                int read = failed ? 0 : index.ReadAtLeast(indexColumn, indexColumn.Length, throwOnEndOfStream: false);
                int complete = read / _indexRecordSize;

                for (int y = 0; y < blockY; ++y)
                {
                    Span<byte> record = indexColumn.AsSpan(y * _indexRecordSize, _indexRecordSize);

                    if (failed || y >= complete)
                    {
                        failed = true;
                        WriteEmpty(record);
                        continue;
                    }

                    int lookup = BinaryPrimitives.ReadInt32LittleEndian(record);
                    int length = BinaryPrimitives.ReadInt32LittleEndian(record[4..]);
                    int extra = BinaryPrimitives.ReadInt32LittleEndian(record[8..]);

                    if (lookup < 0 || length <= 0)
                    {
                        WriteEmpty(record);
                        continue;
                    }

                    long blockStart = mulPosition;
                    int count = length / _staticSize;
                    int item = 0;

                    while (item < count)
                    {
                        int wanted = Math.Min(count - item, _staticsPerRead);
                        int got = ReadAt(staticsHandle, input.AsSpan(0, wanted * _staticSize), lookup + ((long)item * _staticSize));
                        int whole = got / _staticSize;
                        int written = 0;

                        for (int j = 0; j < whole; ++j, ++item)
                        {
                            ReadOnlySpan<byte> source = input.AsSpan(j * _staticSize, _staticSize);
                            ushort graphic = BinaryPrimitives.ReadUInt16LittleEndian(source);
                            short sHue = BinaryPrimitives.ReadInt16LittleEndian(source[5..]);
                            int temp = ModArea.IsStaticReplace(toReplace, graphic, x, y, item);

                            if (graphic > maxItemId)
                            {
                                continue;
                            }

                            if (sHue < 0)
                            {
                                sHue = 0;
                            }

                            if (temp != -1)
                            {
                                graphic = (ushort)temp;
                            }

                            Span<byte> target = output.AsSpan(written, _staticSize);
                            BinaryPrimitives.WriteUInt16LittleEndian(target, graphic);
                            target[2] = source[2]; // x
                            target[3] = source[3]; // y
                            target[4] = source[4]; // z
                            BinaryPrimitives.WriteInt16LittleEndian(target[5..], sHue);
                            written += _staticSize;
                        }

                        mulOutput.Write(output, 0, written);
                        mulPosition += written;

                        if (whole < wanted)
                        {
                            break;
                        }
                    }

                    if (item < count)
                    {
                        // The data file ends inside this block.
                        failed = true;
                        WriteEmpty(record);
                        continue;
                    }

                    int blockLength = (int)mulPosition - (int)blockStart;
                    if (blockLength > 0)
                    {
                        BinaryPrimitives.WriteInt32LittleEndian(record, (int)blockStart);
                        BinaryPrimitives.WriteInt32LittleEndian(record[4..], blockLength);
                        BinaryPrimitives.WriteInt32LittleEndian(record[8..], extra == -1 ? 0 : extra);
                    }
                    else
                    {
                        WriteEmpty(record);
                    }
                }

                indexOutput.Write(indexColumn);
            }
        }

        private static void WriteEmpty(Span<byte> record)
        {
            record.Fill(0xFF); // lookup, length and extra all -1
        }

        /// <summary>
        /// Fills <paramref name="destination"/> from <paramref name="offset"/> as far as the file goes.
        /// </summary>
        private static int ReadAt(SafeFileHandle handle, Span<byte> destination, long offset)
        {
            int total = 0;
            while (total < destination.Length)
            {
                int read = RandomAccess.Read(handle, destination[total..], offset + total);
                if (read <= 0)
                {
                    break;
                }

                total += read;
            }

            return total;
        }
    }
}
