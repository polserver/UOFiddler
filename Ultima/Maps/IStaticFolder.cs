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

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Ultima.Maps
{
    /// <summary>
    /// Receives the statics of one 8x8 block from <see cref="TileMatrix.FoldStatics{TFolder}"/>, one call per
    /// static. The statics of a cell arrive in the order of that cell's array in
    /// <see cref="TileMatrix.GetStaticBlock(int, int, bool)"/>; calls for different cells may interleave.
    /// </summary>
    internal interface IStaticFolder
    {
        /// <param name="cellX">Cell x within the block, 0 to 7.</param>
        /// <param name="cellY">Cell y within the block, 0 to 7.</param>
        /// <param name="id">The static's item id, made legal as the block reads do.</param>
        /// <param name="hue">The static's hue.</param>
        /// <param name="z">The static's altitude.</param>
        void Add(int cellX, int cellY, ushort id, int hue, sbyte z);
    }

    /// <summary>
    /// The highest static of each cell of one block: a static replaces the current one when its top
    /// (z plus item height) is higher, or as high with a higher z. Lives on the stack.
    /// </summary>
    internal struct TopStaticFolder : IStaticFolder
    {
        /// <summary>Top and z of a cell without statics; any land tile is higher.</summary>
        private const int NoTop = -255;

        private readonly int[] _heights;
        private Cells _cells;

        /// <param name="heights">Item heights (<see cref="Ultima.TileData.ITileDataStore.HeightTable"/>).</param>
        public TopStaticFolder(int[] heights)
        {
            _heights = heights;
            _cells = default;

            for (int i = 0; i < 64; ++i)
            {
                _cells[i] = new Cell { Top = NoTop, Z = NoTop };
            }
        }

        public void Add(int cellX, int cellY, ushort id, int hue, sbyte z)
        {
            ref Cell cell = ref _cells[(cellY << 3) + cellX];

            // Unchecked like the pointer read it replaces: an id past the table is not range-checked.
            int top = z + Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(_heights), id);

            if (top > cell.Top || (z > cell.Z && top >= cell.Top))
            {
                cell.Top = top;
                cell.Z = z;
                cell.Id = id;
                cell.Hue = hue;
            }
        }

        /// <summary>
        /// Folds the pending statics of the block in after the ones already added. A pending static's
        /// X and Y are its cell; one outside 0 to 7 belongs to no cell and is skipped.
        /// </summary>
        public void AddPending(StaticTile[] pending)
        {
            if (pending == null)
            {
                return;
            }

            foreach (StaticTile tile in pending)
            {
                if (tile.X < 8 && tile.Y < 8)
                {
                    Add(tile.X, tile.Y, tile.Id, tile.Hue, tile.Z);
                }
            }
        }

        /// <summary>
        /// What is on top of cell <paramref name="index"/> (y * 8 + x): the land tile when it is higher
        /// than the highest static, that static otherwise.
        /// </summary>
        /// <returns>True when a static is on top.</returns>
        public readonly bool GetTop(int index, Tile land, out int id, out int hue, out int z)
        {
            Cell cell = _cells[index];

            if (land.Z > cell.Top)
            {
                id = land.Id;
                hue = 0;
                z = land.Z;
                return false;
            }

            id = cell.Id;
            hue = cell.Hue;
            z = cell.Z;
            return true;
        }

        private struct Cell
        {
            public int Top;
            public int Z;
            public int Id;
            public int Hue;
        }

        [InlineArray(64)]
        private struct Cells
        {
            private Cell _element0;
        }
    }
}
