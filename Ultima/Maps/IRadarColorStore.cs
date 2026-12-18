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

namespace Ultima.Maps
{
    /// <summary>
    /// The radar colors of one client (radarcol.mul): 0x4000 land colors, then one per item id.
    /// </summary>
    public interface IRadarColorStore
    {
        /// <summary>
        /// The whole table, land colors first.
        /// </summary>
        ushort[] Colors { get; }

        /// <summary>
        /// The color of item <paramref name="index"/>, or 0 past the end of the table.
        /// </summary>
        ushort GetItemColor(int index);

        /// <summary>
        /// The color of land tile <paramref name="index"/>, or 0 past the end of the table.
        /// </summary>
        ushort GetLandColor(int index);

        void SetItemColor(int index, ushort value);

        void SetLandColor(int index, ushort value);

        /// <summary>
        /// Re-reads radarcol.mul.
        /// </summary>
        void Initialize();

        /// <summary>
        /// Writes the table to <paramref name="fileName"/>.
        /// </summary>
        void Save(string fileName);

        void ExportToCSV(string fileName);

        /// <summary>
        /// Updates the table from a CSV; ids past its end grow it.
        /// </summary>
        void ImportFromCSV(string fileName);
    }
}
