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
using Ultima.Benchmarks.Harness;
using Ultima.Benchmarks.Workloads;

namespace Ultima.Benchmarks
{
    /// <summary>
    /// Stopwatch benchmarks of the Ultima SDK against a real client install. Not run in CI.
    /// </summary>
    internal static class Program
    {
        private const string _usage =
            "Usage:\n" +
            "  Ultima.Benchmarks list\n" +
            "  Ultima.Benchmarks <workload|all> [clientDir] [--iters N] [--out results.tsv]\n" +
            "  Ultima.Benchmarks cmpuop <a.uop> <b.uop>\n" +
            "clientDir defaults to the UOFIDDLER_CLIENT_DIR environment variable. 'all' runs every workload in\n" +
            "its own process, one after another. --iters counts the first iteration (default 4).";

        private static int Main(string[] args)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

            if (args.Length == 0)
            {
                Console.Error.WriteLine(_usage);
                return 1;
            }

            string command = args[0];
            if (command == "list")
            {
                foreach (Workload workload in Registry.All)
                {
                    Console.WriteLine($"{workload.Name,-26} {workload.Description}");
                }

                return 0;
            }

            if (command == "cmpuop")
            {
                if (args.Length != 3)
                {
                    Console.Error.WriteLine(_usage);
                    return 1;
                }

                return UopCompare.Run(args[1], args[2]);
            }

            if (!TryParseOptions(args, out string clientDirectory, out int iterations, out string output))
            {
                Console.Error.WriteLine(_usage);
                return 1;
            }

            if (string.IsNullOrEmpty(clientDirectory) || !Directory.Exists(clientDirectory))
            {
                Console.Error.WriteLine($"No client folder: '{clientDirectory}'. Pass it or set UOFIDDLER_CLIENT_DIR.");
                return 2;
            }

            ClientFiles files = ClientFiles.FromDirectory(clientDirectory);
            if (files.GetFilePath("art.mul") == null && files.GetFilePath("artLegacyMUL.uop") == null)
            {
                Console.Error.WriteLine($"'{clientDirectory}' has neither art.mul nor artLegacyMUL.uop: not a client folder.");
                return 2;
            }

            if (command == "all")
            {
                return RunAll(clientDirectory, iterations, output);
            }

            Workload selected = Registry.All.FirstOrDefault(w => w.Name == command);
            if (selected == null)
            {
                Console.Error.WriteLine($"Unknown workload '{command}'. Run 'list' for the names.");
                return 1;
            }

            Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.High;

            using (BenchSession session = new BenchSession(clientDirectory))
            {
                WorkloadResult result;
                try
                {
                    result = Runner.Run(selected, session, iterations);
                }
                catch (Exception error)
                {
                    Console.Error.WriteLine(error);
                    result = WorkloadResult.Failed(selected.Name, error);
                }

                ResultWriter.PrintHeader();
                ResultWriter.Print(result);
                if (output != null)
                {
                    ResultWriter.AppendTsv(output, session.ClientName, result);
                }

                return result.Status == "error" ? 4 : 0;
            }
        }

        /// <summary>
        /// Every workload in a fresh process, serially, so one workload's memory and caches never reach
        /// the next.
        /// </summary>
        private static int RunAll(string clientDirectory, int iterations, string output)
        {
            int failures = 0;
            foreach (Workload workload in Registry.All)
            {
                ProcessStartInfo start = new ProcessStartInfo(Environment.ProcessPath)
                {
                    UseShellExecute = false,
                };
                start.ArgumentList.Add(workload.Name);
                start.ArgumentList.Add(clientDirectory);
                start.ArgumentList.Add("--iters");
                start.ArgumentList.Add(iterations.ToString(CultureInfo.InvariantCulture));
                if (output != null)
                {
                    start.ArgumentList.Add("--out");
                    start.ArgumentList.Add(Path.GetFullPath(output));
                }

                using (Process child = Process.Start(start))
                {
                    child.WaitForExit();
                    if (child.ExitCode != 0)
                    {
                        failures++;
                        Console.Error.WriteLine($"{workload.Name} exited with {child.ExitCode}");
                    }
                }
            }

            return failures == 0 ? 0 : 3;
        }

        private static bool TryParseOptions(string[] args, out string clientDirectory, out int iterations, out string output)
        {
            clientDirectory = Environment.GetEnvironmentVariable("UOFIDDLER_CLIENT_DIR");
            iterations = 4;
            output = null;
            List<string> positional = new List<string>();

            for (int i = 1; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--iters":
                        if (i + 1 >= args.Length || !int.TryParse(args[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out iterations) || iterations < 1)
                        {
                            return false;
                        }

                        break;
                    case "--out":
                        if (i + 1 >= args.Length)
                        {
                            return false;
                        }

                        output = args[++i];
                        break;
                    default:
                        positional.Add(args[i]);
                        break;
                }
            }

            if (positional.Count > 1)
            {
                return false;
            }

            if (positional.Count == 1)
            {
                clientDirectory = positional[0];
            }

            return true;
        }
    }
}
