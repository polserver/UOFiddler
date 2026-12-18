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
using System.IO;
using System.Text;

namespace Ultima.TileData
{
    /// <summary>
    /// The header and flag columns of the tile data CSV files, which need no client.
    /// </summary>
    public static class TileDataCsv
    {
        /// <summary>
        /// Opens a tiledata CSV in the encoding the exports write (Windows-1252), unless the file starts
        /// with a byte order mark, as one saved from a spreadsheet as UTF-8 does.
        /// </summary>
        public static StreamReader OpenCsv(string fileName)
        {
            return new StreamReader(fileName, Encoding.GetEncoding(1252), detectEncodingFromByteOrderMarks: true);
        }

        /// <summary>
        /// Flag columns of a CSV header row, matched by flag name: column index to flag. Null when the
        /// header names no flag, so the caller falls back to reading flags by position.
        /// </summary>
        public static Dictionary<int, TileFlag> FindFlagColumns(string headerLine)
        {
            string[] flagNames = Enum.GetNames<TileFlag>();
            TileFlag[] flagValues = Enum.GetValues<TileFlag>();
            var byName = new Dictionary<string, TileFlag>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < flagNames.Length; ++i)
            {
                if (flagValues[i] != TileFlag.None)
                {
                    byName[flagNames[i]] = flagValues[i];
                }
            }

            var columns = new Dictionary<int, TileFlag>();
            string[] names = headerLine.Split(';');
            for (int i = 1; i < names.Length; ++i)
            {
                if (byName.TryGetValue(names[i].Trim(), out TileFlag flag))
                {
                    columns[i] = flag;
                }
            }

            return columns.Count > 0 ? columns : null;
        }

        /// <summary>
        /// Flags of a CSV row read by header. A flag without a column, as in a CSV from before it was
        /// named, keeps its value from <paramref name="current"/>.
        /// </summary>
        internal static TileFlag ReadFlagColumns(string[] split, IReadOnlyDictionary<int, TileFlag> columns, TileFlag current)
        {
            TileFlag covered = TileFlag.None;
            TileFlag set = TileFlag.None;
            foreach (KeyValuePair<int, TileFlag> column in columns)
            {
                if (column.Key >= split.Length)
                {
                    continue;
                }

                covered |= column.Value;
                if (Convert.ToByte(split[column.Key]) != 0)
                {
                    set |= column.Value;
                }
            }

            return (current & ~covered) | set;
        }

        /// <summary>
        /// Column of <see cref="ItemValueColumnName"/> in an item CSV header row, or -1 when it has none.
        /// </summary>
        public static int FindItemValueColumn(string headerLine)
        {
            string[] names = headerLine.Split(';');
            for (int i = 1; i < names.Length; ++i)
            {
                if (string.Equals(names[i].Trim(), TileDataStore.ItemValueColumnName, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
