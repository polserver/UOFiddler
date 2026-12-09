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
using System.Globalization;

namespace Ultima.Maps
{
    /// <summary>
    /// A tally of the z values in a region, one bucket per value the format can hold. Small enough
    /// to keep around, which means any question about shifting the region is answered without
    /// reading the files again.
    /// </summary>
    /// <remarks>
    /// Both a land tile's z and a static's z are a signed byte, so -128 to 127 is the whole of what
    /// either file can carry.
    /// </remarks>
    public sealed class ZHistogram
    {
        /// <summary>Lowest z either file format can hold.</summary>
        public const int MinZ = sbyte.MinValue;

        /// <summary>Highest z either file format can hold.</summary>
        public const int MaxZ = sbyte.MaxValue;

        private readonly long[] _counts = new long[256];

        public long Total { get; private set; }

        public bool HasTiles => Total > 0;

        public int Min { get; private set; } = MaxZ;

        public int Max { get; private set; } = MinZ;

        public void Add(int z)
        {
            ++_counts[z - MinZ];
            ++Total;

            if (z < Min)
            {
                Min = z;
            }

            if (z > Max)
            {
                Max = z;
            }
        }

        /// <summary>How many tiles a shift of <paramref name="adjust"/> would push past a limit.</summary>
        public long OutOfRangeAfter(int adjust)
        {
            if (!HasTiles || adjust == 0)
            {
                return 0;
            }

            long count = 0;

            for (int z = Min; z <= Max; ++z)
            {
                int shifted = z + adjust;

                if (shifted < MinZ || shifted > MaxZ)
                {
                    count += _counts[z - MinZ];
                }
            }

            return count;
        }

        /// <summary>The largest shift up that keeps every tile inside the format, or 0 when none is needed.</summary>
        public int HeadroomUp => HasTiles ? MaxZ - Max : 0;

        /// <summary>The largest shift down that keeps every tile inside the format.</summary>
        public int HeadroomDown => HasTiles ? Min - MinZ : 0;

        public override string ToString()
        {
            return HasTiles
                ? string.Format(CultureInfo.InvariantCulture, "{0} to {1}", Min, Max)
                : "none";
        }

        /// <summary>The range this becomes when shifted, clamped to what the format holds.</summary>
        public string Describe(int adjust)
        {
            if (!HasTiles)
            {
                return "none";
            }

            return string.Format(CultureInfo.InvariantCulture, "{0} to {1}",
                Math.Clamp(Min + adjust, MinZ, MaxZ), Math.Clamp(Max + adjust, MinZ, MaxZ));
        }
    }
}