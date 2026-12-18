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

using System.Linq;
using Ultima.Benchmarks.Harness;
using Ultima.IO;

namespace Ultima.Benchmarks.Workloads
{
    internal static class Helpers
    {
        /// <summary>
        /// Skips the workload unless the client has at least one of <paramref name="names"/>.
        /// </summary>
        public static void RequireAny(BenchSession session, params string[] names)
        {
            if (!names.Any(session.HasFile))
            {
                throw new WorkloadSkippedException($"no {string.Join(" or ", names)}");
            }
        }

        /// <summary>
        /// Hashes every row of an index, untimed.
        /// </summary>
        public static void HashIndex(IterationContext context, FileIndex index)
        {
            using (context.Untimed())
            {
                context.Add(index.IndexLength);
                for (int i = 0; i < index.IndexLength; i++)
                {
                    IEntry entry = index[i];
                    if (entry == null)
                    {
                        context.Add(-1);
                        continue;
                    }

                    context.Add(entry.Lookup);
                    context.Add(entry.Length);
                    context.Add(entry.Extra);
                    context.Add(entry.DecompressedLength);
                    context.Add((int)entry.Flag);
                }
            }
        }
    }
}
