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
using System.Threading;
using Ultima.Statics;

namespace Ultima.Maps
{
    public sealed class MapRegionCopyOptions
    {
        /// <summary>Folder holding the client files to copy from.</summary>
        public string SourceDirectory { get; set; }

        public int SourceFileIndex { get; set; }

        /// <summary>Block grid of the source facet. Detect it rather than assume it.</summary>
        public MapSize SourceSize { get; set; }

        /// <summary>The loaded map being copied into. Its files supply everything outside the region.</summary>
        public Map Destination { get; set; }

        /// <summary>Region to take, in source tile coordinates, inclusive. Reversed values are normalised.</summary>
        public int SourceX1 { get; set; }

        public int SourceY1 { get; set; }

        public int SourceX2 { get; set; }

        public int SourceY2 { get; set; }

        /// <summary>Where the region lands, in destination tile coordinates.</summary>
        public int DestinationX { get; set; }

        public int DestinationY { get; set; }

        public bool CopyLand { get; set; } = true;

        public bool CopyStatics { get; set; } = true;

        public MapOutputFormat MapFormat { get; set; } = MapOutputFormat.Mul;

        /// <summary>
        /// Applied to the statics of every block written. Leave null to copy them through untouched.
        /// </summary>
        public StaticsTileFilter StaticsFilter { get; set; }

        /// <summary>Replaces land ids of 0x4000 and up with 0. Land art only reaches 0x3FFF.</summary>
        public bool SanitizeLandIds { get; set; }

        /// <summary>
        /// Added to the z of every land tile and static in the copied region. Land and statics move
        /// together, so a building keeps its footing on the terrain it was copied with.
        /// </summary>
        public int ZAdjust { get; set; }

        /// <summary>
        /// What to do with a tile the adjustment would push outside the -128..127 the files hold.
        /// Refusing is the default: a shift that does not fit is almost always the wrong shift.
        /// </summary>
        public ZOverflowAction ZOverflow { get; set; } = ZOverflowAction.Refuse;

        public string OutputDirectory { get; set; }

        public IProgress<MapCopyProgress> Progress { get; set; }

        public CancellationToken CancellationToken { get; set; }
    }
}