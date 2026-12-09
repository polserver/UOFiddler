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

using System.Globalization;

namespace Ultima.Maps
{
    /// <summary>
    /// A rectangle of blocks, and the tile rectangle it covers.
    /// </summary>
    public readonly struct BlockRectangle
    {
        public BlockRectangle(int blockX1, int blockY1, int blockX2, int blockY2)
        {
            BlockX1 = blockX1;
            BlockY1 = blockY1;
            BlockX2 = blockX2;
            BlockY2 = blockY2;
        }

        public int BlockX1 { get; }

        public int BlockY1 { get; }

        public int BlockX2 { get; }

        public int BlockY2 { get; }

        public int BlockWidth => BlockX2 - BlockX1 + 1;

        public int BlockHeight => BlockY2 - BlockY1 + 1;

        public int TileX1 => BlockX1 << 3;

        public int TileY1 => BlockY1 << 3;

        public int TileX2 => (BlockX2 << 3) + 7;

        public int TileY2 => (BlockY2 << 3) + 7;

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture,
                "{0},{1} - {2},{3}  (blocks {4},{5} - {6},{7}, {8} x {9})",
                TileX1, TileY1, TileX2, TileY2, BlockX1, BlockY1, BlockX2, BlockY2, BlockWidth, BlockHeight);
        }
    }
}