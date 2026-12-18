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
using System.Threading;
using Ultima.Art;
using Ultima.Maps;
using Ultima.TileData;

namespace Ultima.Statics
{
    public sealed class StaticsDefragOptions
    {
        /// <summary>Facet file index, used to resolve staidx{N}.mul / statics{N}.mul.</summary>
        public int FileIndex { get; set; }

        /// <summary>Explicit source override. When null the files are resolved through the client's files (<see cref="ResolveFiles"/>).</summary>
        public string SourceIndexPath { get; set; }

        public string SourceStaticsPath { get; set; }

        /// <summary>
        /// Optional. Supplies frozen/melted in-memory edits and the land tiles the below-terrain
        /// filter needs. Without it those features are unavailable.
        /// </summary>
        public Map Map { get; set; }

        /// <summary>
        /// The client whose files, art and tile data the run uses. When null: the client of
        /// <see cref="Map"/>. One of the two is required.
        /// </summary>
        public UltimaClient Client { get; set; }

        /// <summary>
        /// The client files in force: those of <see cref="Client"/>, else those of <see cref="Map"/>'s store.
        /// </summary>
        /// <exception cref="InvalidOperationException">Neither <see cref="Client"/> nor <see cref="Map"/> is set.</exception>
        public ClientFiles ResolveFiles()
        {
            return Client?.Files ?? Map?.Store.Files ?? throw NoSource();
        }

        /// <summary>
        /// The art in force: that of <see cref="Client"/>, else that of <see cref="Map"/>'s store.
        /// </summary>
        /// <exception cref="InvalidOperationException">Neither <see cref="Client"/> nor <see cref="Map"/> is set.</exception>
        public IArtStore ResolveArt()
        {
            return Client?.Art ?? Map?.Store.Art ?? throw NoSource();
        }

        /// <summary>
        /// The tile data in force: that of <see cref="Client"/>, else that of <see cref="Map"/>'s store.
        /// </summary>
        /// <exception cref="InvalidOperationException">Neither <see cref="Client"/> nor <see cref="Map"/> is set.</exception>
        public ITileDataStore ResolveTileData()
        {
            return Client?.TileData ?? Map?.Store.TileData ?? throw NoSource();
        }

        private static InvalidOperationException NoSource()
        {
            return new InvalidOperationException("The defrag options need a Client or a Map to read the client's files from.");
        }

        public int BlockWidth { get; set; }

        public int BlockHeight { get; set; }

        /// <summary>
        /// Permits writing fewer blocks than the source index holds. Without it a source index
        /// that reaches past the configured map size is refused rather than truncated.
        /// </summary>
        public bool AllowGeometryTruncation { get; set; }

        public bool DropInvalidItemIds { get; set; } = true;

        public ItemIdCeiling ItemIdCeiling { get; set; } = ItemIdCeiling.TileData;

        /// <summary>Overrides <see cref="ItemIdCeiling"/> when greater than zero.</summary>
        public int MaxItemId { get; set; }

        public OutOfBlockAction OutOfBlockTiles { get; set; } = OutOfBlockAction.Drop;

        /// <summary>Drops statics at z == -128, the sentinel the client will not place.</summary>
        public bool DropInvalidZ { get; set; } = true;

        public bool NormalizeNegativeHue { get; set; } = true;

        /// <summary>Drops statics buried under the land tile. Requires <see cref="Map"/>.</summary>
        public bool DropBelowTerrain { get; set; }

        /// <summary>Removes statics sharing id, x, y and z. Hue is not part of the key.</summary>
        public bool RemoveDuplicates { get; set; }

        /// <summary>Adds hue to the duplicate key, which is what the old routine did.</summary>
        public bool DuplicatesCompareHue { get; set; }

        /// <summary>Collapses eligible statics sharing a cell down to one.</summary>
        public bool CollapseStacks { get; set; }

        /// <summary>A static is eligible for stack collapsing when any of these flags is set on its tile data.</summary>
        public TileFlag CollapseFlagMask { get; set; } = TileFlag.Wet;

        /// <summary>A static is also eligible when its id appears here.</summary>
        public HashSet<int> CollapseIds { get; } = new HashSet<int>();

        /// <summary>Groups stack candidates by x/y only, ignoring z.</summary>
        public bool CollapseIgnoreZ { get; set; }

        public EmptyBlockStyle EmptyBlocks { get; set; } = EmptyBlockStyle.NegativeOne;

        /// <summary>Carries the source index extra field through instead of always writing 0.</summary>
        public bool PreserveExtra { get; set; } = true;

        /// <summary>Emits each block's statics in a stable order. Off by default so a no-filter run is a pure compaction.</summary>
        public bool SortTiles { get; set; }

        public string OutputDirectory { get; set; }

        public bool DryRun { get; set; }

        public int RejectSampleLimit { get; set; } = 200;

        public IProgress<StaticsDefragProgress> Progress { get; set; }

        public CancellationToken CancellationToken { get; set; }

        /// <summary>
        /// Resolves the item id ceiling actually in force. Ids above it are considered invalid.
        /// </summary>
        public int ResolveMaxItemId()
        {
            if (MaxItemId > 0)
            {
                return MaxItemId;
            }

            switch (ItemIdCeiling)
            {
                case ItemIdCeiling.Legacy:
                    return 0x3FFF;

                case ItemIdCeiling.Art:
                    return ResolveArt().GetMaxItemId();

                default:
                    int count = ResolveTileData().ItemTable?.Length ?? 0;
                    return count > 0 ? count - 1 : ResolveArt().GetMaxItemId();
            }
        }

        /// <summary>
        /// The settings of the defrag that shipped before the filters existed.
        /// </summary>
        public static StaticsDefragOptions Legacy(string outputDirectory, Map map, bool removeDuplicates)
        {
            return new StaticsDefragOptions
            {
                FileIndex = map.FileIndex,
                Map = map,
                OutputDirectory = outputDirectory,
                RemoveDuplicates = removeDuplicates
            };
        }

        /// <summary>
        /// The settings of the Map tab's Save: the map's pending in-memory changes (frozen statics, melted or
        /// cleared blocks) go in and every static read keeps its id, offset, z, hue and order. Only the layout
        /// changes: blocks are compacted and empty blocks written as -1.
        /// </summary>
        public static StaticsDefragOptions PendingChangesOnly(Map map, UltimaClient client, string outputDirectory)
        {
            ArgumentNullException.ThrowIfNull(map);

            return new StaticsDefragOptions
            {
                FileIndex = map.FileIndex,
                Map = map,
                Client = client,
                BlockWidth = map.Width >> 3,
                BlockHeight = map.Height >> 3,
                OutputDirectory = outputDirectory,
                AllowGeometryTruncation = false,
                DropInvalidItemIds = false,
                OutOfBlockTiles = OutOfBlockAction.Keep,
                DropInvalidZ = false,
                NormalizeNegativeHue = false,
                DropBelowTerrain = false,
                RemoveDuplicates = false,
                CollapseStacks = false,
                SortTiles = false,
                PreserveExtra = true,
                EmptyBlocks = EmptyBlockStyle.NegativeOne
            };
        }
    }
}