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

namespace Ultima.TileData
{
    /// <summary>
    /// The land and item tile data of one client (tiledata.mul). The tables are arrays of structs, so
    /// <c>ItemTable[i].Name = ...</c> edits the loaded data in place.
    /// </summary>
    public interface ITileDataStore
    {
        LandData[] LandTable { get; }

        ItemData[] ItemTable { get; }

        /// <summary>
        /// Item heights as loaded; edits to <see cref="ItemTable"/> do not update it.
        /// </summary>
        int[] HeightTable { get; }

        /// <summary>
        /// Re-reads tiledata.mul in the layout the client's art index selects now.
        /// </summary>
        void Initialize();

        void SaveTileData(string fileName);

        void ExportItemDataToCsv(string fileName);

        void ExportLandDataToCsv(string fileName);

        void ImportItemDataFromCsv(string fileName);

        void ImportLandDataFromCsv(string fileName);
    }
}
