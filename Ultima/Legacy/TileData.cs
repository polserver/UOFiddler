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

namespace Ultima
{
    /// <summary>
    /// The tile data of <see cref="UltimaClient.Default"/> (see <see cref="TileDataStore"/>), plus the
    /// CSV header helpers, which need no client. Lists <see cref="LandData">land</see> and
    /// <see cref="ItemData">item</see> tile data.
    /// <seealso cref="LandData" />
    /// <seealso cref="ItemData" />
    /// </summary>
    [Obsolete("Use UltimaClient.TileData (ITileDataStore) of the client you work with.")]
    public static class TileData
    {
        /// <summary>
        /// Gets the list of <see cref="LandData">land tile data</see>.
        /// </summary>
        public static LandData[] LandTable => UltimaClient.Default.TileData.LandTable;

        /// <summary>
        /// Gets the list of <see cref="ItemData">item tile data</see>.
        /// </summary>
        public static ItemData[] ItemTable => UltimaClient.Default.TileData.ItemTable;

        public static int[] HeightTable => UltimaClient.Default.TileData.HeightTable;

        /// <summary>
        /// Re-reads tiledata.mul in the layout the art index selects, so reload <see cref="Art"/> first.
        /// </summary>
        public static void Initialize()
        {
            UltimaClient.Default.TileData.Initialize();
        }

        /// <summary>
        /// Saves <see cref="LandData"/> and <see cref="ItemData"/> to tiledata.mul
        /// </summary>
        /// <param name="fileName"></param>
        public static void SaveTileData(string fileName)
        {
            UltimaClient.Default.TileData.SaveTileData(fileName);
        }

        /// <summary>
        /// Exports <see cref="ItemData"/> to csv file
        /// </summary>
        /// <param name="fileName"></param>
        public static void ExportItemDataToCsv(string fileName)
        {
            UltimaClient.Default.TileData.ExportItemDataToCsv(fileName);
        }

        public static StreamReader OpenCsv(string fileName) => TileDataCsv.OpenCsv(fileName);

        public static Dictionary<int, TileFlag> FindFlagColumns(string headerLine) => TileDataCsv.FindFlagColumns(headerLine);

        public const string ItemValueColumnName = TileDataStore.ItemValueColumnName;

        public static int FindItemValueColumn(string headerLine) => TileDataCsv.FindItemValueColumn(headerLine);

        /// <summary>
        /// Exports <see cref="LandData"/> to csv file
        /// </summary>
        /// <param name="fileName"></param>
        public static void ExportLandDataToCsv(string fileName)
        {
            UltimaClient.Default.TileData.ExportLandDataToCsv(fileName);
        }

        public static void ImportItemDataFromCsv(string fileName)
        {
            UltimaClient.Default.TileData.ImportItemDataFromCsv(fileName);
        }

        public static void ImportLandDataFromCsv(string fileName)
        {
            UltimaClient.Default.TileData.ImportLandDataFromCsv(fileName);
        }
    }
}