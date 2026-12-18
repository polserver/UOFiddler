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

namespace Ultima
{
    /// <summary>
    /// Settings of one <see cref="UltimaClient"/> that are not file paths.
    /// </summary>
    public sealed class ClientOptions
    {
        /// <summary>
        /// Should loaded Data be cached
        /// </summary>
        public bool CacheData { get; set; } = true;

        /// <summary>
        /// Initial LRU capacity for the Art read cache (statics + land
        /// tiles share the same cache). Default 4096 — bounds the worst-case
        /// working set to a few hundred MB of bitmaps even after a full
        /// 0x14000-id scan, while keeping recent thumbnails warm. Reading
        /// happens at static-ctor time so set this before first use, or call
        /// <see cref="Ultima.Art.ArtStore.SetCacheCapacity"/> at runtime.
        /// </summary>
        public int CacheCapacityArt { get; set; } = 4096;

        /// <summary>
        /// Initial LRU capacity for the Gumps read cache. Default 2048 —
        /// gumps are larger on average than statics, so the cap is lower
        /// to keep total memory comparable. Adjust via
        /// <see cref="Ultima.Gumps.GumpStore.SetCacheCapacity"/> at runtime.
        /// </summary>
        public int CacheCapacityGumps { get; set; } = 2048;

        /// <summary>
        /// Initial LRU capacity for the Animations frame cache (the only major
        /// file format previously without a decode cache). Counts whole
        /// AnimationFrame[] entries — thumbnails are 1 frame, player directions
        /// a handful. Default 1024 keeps the visible grid + scroll working set
        /// warm. Adjust via <see cref="Ultima.Animations.AnimationStore.SetCacheCapacity"/> at
        /// runtime.
        /// </summary>
        public int CacheCapacityAnimations { get; set; } = 1024;

        /// <summary>
        /// How many decoded land blocks, and separately how many decoded static blocks, each facet's
        /// <see cref="Ultima.Maps.TileMatrix"/> keeps once read. Default 4096 of each; when more are read, the
        /// oldest is dropped (first in, first out) and decoded again on its next read. Edited land
        /// blocks (<see cref="Ultima.Maps.TileMatrix.SetLandBlock"/>) and removed static blocks are always kept and
        /// do not count. 0 keeps no decoded block. Read when the map store is created.
        /// </summary>
        public int CacheCapacityMapBlocks { get; set; } = 4096;

        /// <summary>
        /// Item ids a WSC multi import marks as dynamic (flags 0). Null marks none.
        /// </summary>
        public HashSet<ushort> DynamicMultiItemIds { get; set; }
    }
}
