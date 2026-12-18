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

using System.Collections.Generic;
using Ultima.Maps;

namespace Ultima.Statics
{
    /// <summary>
    /// The per-static decisions every statics rewrite has to make: is the item id one the client
    /// knows, is the offset inside its block, is the z legal, is the hue sane, and is this static a
    /// copy of one already in the block.
    /// </summary>
    public sealed class StaticsTileFilter
    {
        private readonly Dictionary<ulong, int> _duplicateIndex = new Dictionary<ulong, int>();

        /// <summary>Drops statics whose id is above <see cref="MaxItemId"/>.</summary>
        public bool DropInvalidItemIds { get; set; }

        public int MaxItemId { get; set; } = 0xFFFF;

        /// <summary>
        /// What to do with an offset outside 0..7. The client masks those with &amp; 7 when reading,
        /// so a static with one draws in the wrong cell.
        /// </summary>
        public OutOfBlockAction OutOfBlockTiles { get; set; } = OutOfBlockAction.Keep;

        /// <summary>Drops statics at z == -128.</summary>
        public bool DropInvalidZ { get; set; }

        public bool NormalizeNegativeHue { get; set; }

        /// <summary>Removes statics sharing id, x, y and z.</summary>
        public bool RemoveDuplicates { get; set; }

        /// <summary>Adds hue to the duplicate key. Two water tiles in a cell differing only in hue then both survive.</summary>
        public bool DuplicatesCompareHue { get; set; }

        /// <summary>The highest item id any static passed through this filter carried.</summary>
        public int HighestItemIdSeen { get; private set; }

        /// <summary>
        /// Decides on one static, adjusting it in place where the filter normalises rather than drops.
        /// </summary>
        public bool Accept(ref StaticTile tile, int blockX, int blockY, IStaticsFilterStats stats)
        {
            if (tile.Id > HighestItemIdSeen)
            {
                HighestItemIdSeen = tile.Id;
            }

            if (DropInvalidItemIds && tile.Id > MaxItemId)
            {
                stats?.TileRejected(blockX, blockY, tile, RejectReason.InvalidItemId);

                return false;
            }

            if (tile.X > 7 || tile.Y > 7)
            {
                switch (OutOfBlockTiles)
                {
                    case OutOfBlockAction.Drop:
                        stats?.TileRejected(blockX, blockY, tile, RejectReason.OutOfBlockOffset);

                        return false;

                    case OutOfBlockAction.Mask:
                        tile.X &= 0x7;
                        tile.Y &= 0x7;
                        stats?.OutOfBlockMasked();

                        break;
                }
            }

            if (DropInvalidZ && tile.Z == sbyte.MinValue)
            {
                stats?.TileRejected(blockX, blockY, tile, RejectReason.InvalidZ);

                return false;
            }

            if (NormalizeNegativeHue && tile.Hue < 0)
            {
                tile.Hue = 0;
                stats?.HueNormalized();
            }

            return true;
        }

        /// <summary>
        /// Runs <see cref="Accept"/> over a block's statics in place, then removes duplicates when
        /// asked. The survivor of a duplicate keeps the position of the first occurrence and the
        /// payload of the last.
        /// </summary>
        public void Apply(List<StaticTile> tiles, int blockX, int blockY, IStaticsFilterStats stats)
        {
            if (tiles == null || tiles.Count == 0)
            {
                return;
            }

            int write = 0;

            for (int i = 0; i < tiles.Count; ++i)
            {
                StaticTile tile = tiles[i];

                if (Accept(ref tile, blockX, blockY, stats))
                {
                    tiles[write++] = tile;
                }
            }

            tiles.RemoveRange(write, tiles.Count - write);

            if (!RemoveDuplicates || tiles.Count < 2)
            {
                return;
            }

            _duplicateIndex.Clear();
            write = 0;

            for (int i = 0; i < tiles.Count; ++i)
            {
                StaticTile tile = tiles[i];
                ulong key = DuplicateKey(tile);

                if (_duplicateIndex.TryGetValue(key, out int existing))
                {
                    tiles[existing] = tile;
                    stats?.TileRejected(blockX, blockY, tile, RejectReason.Duplicate);

                    continue;
                }

                _duplicateIndex[key] = write;
                tiles[write++] = tile;
            }

            tiles.RemoveRange(write, tiles.Count - write);
        }

        private ulong DuplicateKey(StaticTile tile)
        {
            ulong key = ((ulong)tile.Id << 14) |
                        ((ulong)(byte)tile.Z << 6) |
                        ((ulong)(uint)(tile.X & 0x7) << 3) |
                        (uint)(tile.Y & 0x7);

            if (DuplicatesCompareHue)
            {
                key |= (ulong)(ushort)tile.Hue << 30;
            }

            return key;
        }
    }
}