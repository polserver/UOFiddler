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
using System.Linq;
using Ultima.Benchmarks.Harness;

namespace Ultima.Benchmarks.Workloads
{
    /// <summary>
    /// Every workload, in the order 'list' and 'all' use.
    /// </summary>
    internal static class Registry
    {
        public static IReadOnlyList<Workload> All { get; } = ArtWorkloads.All()
            .Concat(GumpWorkloads.All())
            .Concat(MapWorkloads.All())
            .Concat(AnimationWorkloads.All())
            .Concat(DataWorkloads.All())
            .Concat(ClilocWorkloads.All())
            .Concat(UopWorkloads.All())
            .Concat(SaveWorkloads.All())
            .Concat(RawCopyWorkloads.All())
            .Concat(GumpUopRoundTripWorkloads.All())
            .ToList();
    }
}
