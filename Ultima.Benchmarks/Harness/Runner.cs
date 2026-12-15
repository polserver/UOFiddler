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
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Ultima.Benchmarks.Harness
{
    /// <summary>
    /// Runs a workload: the first iteration, then the steady ones, each after a full GC.
    /// </summary>
    internal static class Runner
    {
        public static WorkloadResult Run(Workload workload, BenchSession session, int iterations)
        {
            Prepared prepared;
            try
            {
                prepared = workload.Prepare(session);
            }
            catch (WorkloadSkippedException skipped)
            {
                return WorkloadResult.Skipped(workload.Name, skipped.Message);
            }

            List<double> times = new List<double>();
            List<long> allocations = new List<long>();
            List<ulong> hashes = new List<ulong>();
            List<Dictionary<string, double>> stages = new List<Dictionary<string, double>>();
            List<string> stageOrder = new List<string>();

            try
            {
                for (int i = 0; i < iterations; i++)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();

                    IterationContext context = new IterationContext(session, i);
                    long allocatedBefore = GC.GetTotalAllocatedBytes(true);
                    long start = Stopwatch.GetTimestamp();
                    try
                    {
                        prepared.Body(context);
                    }
                    catch (WorkloadSkippedException skipped) when (i == 0)
                    {
                        return WorkloadResult.Skipped(workload.Name, skipped.Message);
                    }

                    long ticks = Stopwatch.GetTimestamp() - start - context.ExcludedTicks;
                    long allocated = GC.GetTotalAllocatedBytes(true) - allocatedBefore;

                    times.Add(ToMs(ticks));
                    allocations.Add(allocated);
                    hashes.Add(context.HashValue);

                    Dictionary<string, double> stageMs = new Dictionary<string, double>(StringComparer.Ordinal);
                    foreach (string name in context.StageNames)
                    {
                        stageMs[name] = ToMs(context.GetStageTicks(name));
                        if (!stageOrder.Contains(name))
                        {
                            stageOrder.Add(name);
                        }
                    }

                    stages.Add(stageMs);
                    Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture,
                        $"  {workload.Name} iteration {i}: {times[i]:F1} ms, {allocated / 1048576.0:F1} MB allocated, hash {hashes[i]:X16}"));
                }
            }
            finally
            {
                prepared.Cleanup?.Invoke();
            }

            return WorkloadResult.Measured(workload.Name, times, allocations, hashes, stages, stageOrder);
        }

        private static double ToMs(long ticks)
        {
            return ticks * 1000.0 / Stopwatch.Frequency;
        }
    }

    internal sealed class WorkloadResult
    {
        private WorkloadResult(string name)
        {
            Name = name;
        }

        public string Name { get; }

        public string SkipReason { get; private set; }

        public bool IsSkipped => SkipReason != null;

        /// <summary>
        /// "skipped" or "error" for a row without measurements.
        /// </summary>
        public string Status { get; private set; }

        public double FirstMs { get; private set; }

        public double SteadyMs { get; private set; }

        public long SteadyAllocated { get; private set; }

        public ulong Hash { get; private set; }

        /// <summary>
        /// False when the iterations did not all produce the same output.
        /// </summary>
        public bool HashStable { get; private set; }

        public int Iterations { get; private set; }

        public List<(string Name, double SteadyMs)> Stages { get; } = new List<(string Name, double SteadyMs)>();

        public long PeakWorkingSet { get; private set; }

        public static WorkloadResult Skipped(string name, string reason)
        {
            return new WorkloadResult(name) { SkipReason = string.IsNullOrEmpty(reason) ? "skipped" : reason, Status = "skipped" };
        }

        public static WorkloadResult Failed(string name, Exception error)
        {
            return new WorkloadResult(name) { SkipReason = $"{error.GetType().Name}: {error.Message}", Status = "error" };
        }

        public static WorkloadResult Measured(string name, List<double> times, List<long> allocations, List<ulong> hashes,
            List<Dictionary<string, double>> stages, List<string> stageOrder)
        {
            // The steady figures are medians of every iteration after the first; with one iteration, the first.
            int skip = times.Count > 1 ? 1 : 0;
            WorkloadResult result = new WorkloadResult(name)
            {
                FirstMs = times[0],
                SteadyMs = Median(times.Skip(skip)),
                SteadyAllocated = (long)Median(allocations.Skip(skip).Select(a => (double)a)),
                Hash = hashes[0],
                HashStable = hashes.All(h => h == hashes[0]),
                Iterations = times.Count,
                PeakWorkingSet = Process.GetCurrentProcess().PeakWorkingSet64,
            };

            foreach (string stage in stageOrder)
            {
                result.Stages.Add((stage, Median(stages.Skip(skip).Select(s => s.TryGetValue(stage, out double ms) ? ms : 0))));
            }

            return result;
        }

        private static double Median(IEnumerable<double> values)
        {
            double[] sorted = values.OrderBy(v => v).ToArray();
            if (sorted.Length == 0)
            {
                return 0;
            }

            return sorted.Length % 2 == 1
                ? sorted[sorted.Length / 2]
                : (sorted[(sorted.Length / 2) - 1] + sorted[sorted.Length / 2]) / 2;
        }
    }

    /// <summary>
    /// The console table and the TSV rows.
    /// </summary>
    internal static class ResultWriter
    {
        public static void PrintHeader()
        {
            Console.WriteLine($"{"workload",-26} {"first ms",10} {"steady ms",10} {"alloc MB",10} {"hash",-17} {"peak MB",8}  stages (steady ms)");
        }

        public static void Print(WorkloadResult result)
        {
            if (result.IsSkipped)
            {
                Console.WriteLine($"{result.Name,-26} {"-",10} {"-",10} {"-",10} {result.Status,-17} {"-",8}  {result.SkipReason}");
                return;
            }

            string hash = result.Hash.ToString("X16", CultureInfo.InvariantCulture) + (result.HashStable ? " " : "!");
            string stages = string.Join("  ", result.Stages.Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.Name}={s.SteadyMs:F1}")));
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{result.Name,-26} {result.FirstMs,10:F1} {result.SteadyMs,10:F1} {result.SteadyAllocated / 1048576.0,10:F1} {hash,-17} {result.PeakWorkingSet / 1048576,8}  {stages}"));
            if (!result.HashStable)
            {
                Console.WriteLine("  ! the iterations produced different hashes");
            }
        }

        /// <summary>
        /// Appends one row: client, workload, first ms, steady ms, steady alloc bytes, hash, then one
        /// "stage=ms" column per stage. A skipped or failed row has "-" for the numbers and "skipped: reason" or
        /// "error: message" as hash.
        /// </summary>
        public static void AppendTsv(string path, string client, WorkloadResult result)
        {
            bool exists = File.Exists(path);
            StringBuilder line = new StringBuilder();
            if (!exists)
            {
                line.Append("client\tworkload\tfirst_ms\tsteady_ms\talloc_bytes\thash\tstages...").Append(Environment.NewLine);
            }

            line.Append(client).Append('\t').Append(result.Name).Append('\t');
            if (result.IsSkipped)
            {
                line.Append("-\t-\t-\t").Append(result.Status).Append(": ").Append(result.SkipReason.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' '));
            }
            else
            {
                line.Append(result.FirstMs.ToString("F1", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(result.SteadyMs.ToString("F1", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(result.SteadyAllocated.ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(result.Hash.ToString("X16", CultureInfo.InvariantCulture)).Append(result.HashStable ? string.Empty : "!");
                foreach ((string name, double ms) in result.Stages)
                {
                    line.Append('\t').Append(name).Append('=').Append(ms.ToString("F1", CultureInfo.InvariantCulture));
                }
            }

            line.Append(Environment.NewLine);
            File.AppendAllText(path, line.ToString());
        }
    }
}
