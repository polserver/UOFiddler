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

using System.Globalization;
using Ultima.Maps;

namespace Ultima.Statics
{
    public readonly struct RejectedStaticTile
    {
        public RejectedStaticTile(int blockX, int blockY, StaticTile tile, RejectReason reason)
        {
            BlockX = blockX;
            BlockY = blockY;
            Tile = tile;
            Reason = reason;
        }

        public int BlockX { get; }

        public int BlockY { get; }

        public StaticTile Tile { get; }

        public RejectReason Reason { get; }

        public int WorldX => (BlockX << 3) + (Tile.X & 0x7);

        public int WorldY => (BlockY << 3) + (Tile.Y & 0x7);

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture,
                "block {0},{1} tile 0x{2:X4} at {3} {4} {5} hue {6} - {7}",
                BlockX, BlockY, Tile.Id, WorldX, WorldY, Tile.Z, Tile.Hue, Reason);
        }
    }
}