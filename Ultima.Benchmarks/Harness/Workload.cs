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

namespace Ultima.Benchmarks.Harness
{
    /// <summary>
    /// One named measurement. <see cref="Prepare"/> runs once, untimed, and returns the body that is
    /// timed per iteration.
    /// </summary>
    internal sealed class Workload
    {
        public Workload(string name, string description, Func<BenchSession, Prepared> prepare)
        {
            Name = name;
            Description = description;
            Prepare = prepare;
        }

        public string Name { get; }

        public string Description { get; }

        public Func<BenchSession, Prepared> Prepare { get; }
    }

    /// <summary>
    /// The timed body of a workload and what to release after the last iteration.
    /// </summary>
    internal sealed class Prepared
    {
        public Prepared(Action<IterationContext> body, Action cleanup = null)
        {
            Body = body;
            Cleanup = cleanup;
        }

        public Action<IterationContext> Body { get; }

        public Action Cleanup { get; }
    }

    /// <summary>
    /// Thrown from a prepare step or the first iteration when the workload does not apply to the client
    /// (a UOP workload on a MUL install, a missing file). Reported as a "skipped" row.
    /// </summary>
    internal sealed class WorkloadSkippedException : Exception
    {
        public WorkloadSkippedException()
        {
        }

        public WorkloadSkippedException(string message) : base(message)
        {
        }

        public WorkloadSkippedException(string message, Exception innerException) : base(message, innerException)
        {
        }
    }
}
