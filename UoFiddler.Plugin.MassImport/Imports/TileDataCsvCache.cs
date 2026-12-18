// /***************************************************************************
//  *
//  * $Author: Turley
//  *
//  * "THE BEER-WARE LICENSE"
//  * As long as you retain this notice you can do whatever you want with
//  * this stuff. If we meet some day, and you think this stuff is worth it,
//  * you can buy me a beer in return.
//  *
//  ***************************************************************************/

using System;
using System.Collections.Generic;
using System.IO;
using Ultima.TileData;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Plugin.MassImport.Imports
{
    /// <summary>
    /// One tiledata CSV row: its fields, and the Value and flag columns of the header above it.
    /// </summary>
    public sealed class TileDataCsvRow
    {
        public TileDataCsvRow(string[] fields, int itemValueColumn, Dictionary<int, TileFlag> flagColumns)
        {
            Fields = fields;
            ItemValueColumn = itemValueColumn;
            FlagColumns = flagColumns;
        }

        public string[] Fields { get; }

        /// <summary>
        /// Column of the item Value field, or -1 when the header has none.
        /// </summary>
        public int ItemValueColumn { get; }

        /// <summary>
        /// Flag columns named in the header, or null when there is no header.
        /// </summary>
        public Dictionary<int, TileFlag> FlagColumns { get; }
    }

    /// <summary>
    /// The tiledata CSVs of one pass over a mass import's list (its check on load, or the import itself),
    /// each read once: the first row of each id, keyed by file name.
    /// </summary>
    public sealed class TileDataCsvCache
    {
        private readonly Dictionary<string, Dictionary<int, TileDataCsvRow>> _files =
            new Dictionary<string, Dictionary<int, TileDataCsvRow>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The first row of <paramref name="fileName"/> with id <paramref name="id"/>; false when there is
        /// none or the file cannot be read.
        /// </summary>
        public bool TryGetRow(string fileName, int id, out TileDataCsvRow row)
        {
            if (!_files.TryGetValue(fileName, out Dictionary<int, TileDataCsvRow> rows))
            {
                rows = Read(fileName);
                _files[fileName] = rows;
            }

            return rows.TryGetValue(id, out row);
        }

        /// <summary>
        /// The first row of each id in <paramref name="fileName"/>. Lines of fewer than 35 fields, or whose
        /// first field is not a number, are skipped; a header line ("ID;...") sets the columns of the rows
        /// below it. A read that fails keeps the rows read before it.
        /// </summary>
        public static Dictionary<int, TileDataCsvRow> Read(string fileName)
        {
            Dictionary<int, TileDataCsvRow> rows = new Dictionary<int, TileDataCsvRow>();
            int itemValueColumn = -1;
            Dictionary<int, TileFlag> flagColumns = null;

            try
            {
                using (StreamReader sr = TileDataCsv.OpenCsv(fileName))
                {
                    while (sr.ReadLine() is { } line)
                    {
                        line = line.Trim();

                        if (line.Length == 0 || line.StartsWith('#'))
                        {
                            continue;
                        }

                        if (line.StartsWith("ID;"))
                        {
                            itemValueColumn = TileDataCsv.FindItemValueColumn(line);
                            flagColumns = TileDataCsv.FindFlagColumns(line);
                            continue;
                        }

                        string[] split = line.Split(';');

                        if (split.Length < 35)
                        {
                            continue;
                        }

                        if (!Utils.ConvertStringToInt(split[0], out int id))
                        {
                            continue;
                        }

                        rows.TryAdd(id, new TileDataCsvRow(split, itemValueColumn, flagColumns));
                    }
                }
            }
            catch
            {
                // ignored
            }

            return rows;
        }
    }
}
