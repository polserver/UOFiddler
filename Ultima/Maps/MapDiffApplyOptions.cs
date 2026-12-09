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
    public sealed class MapDiffApplyOptions
    {
        /// <summary>The loaded map whose diff files are being folded in.</summary>
        public Map Map { get; set; }

        /// <summary>Region to apply, in tile coordinates, inclusive. Reversed values are normalised.</summary>
        public int X1 { get; set; }

        public int Y1 { get; set; }

        public int X2 { get; set; }

        public int Y2 { get; set; }

        public bool ApplyLand { get; set; } = true;

        public bool ApplyStatics { get; set; } = true;

        public MapOutputFormat MapFormat { get; set; } = MapOutputFormat.Mul;

        public StaticsTileFilter StaticsFilter { get; set; }

        public string OutputDirectory { get; set; }

        public IProgress<MapCopyProgress> Progress { get; set; }

        public CancellationToken CancellationToken { get; set; }
    }
}