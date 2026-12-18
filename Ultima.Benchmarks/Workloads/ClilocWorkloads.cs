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
using System.IO;
using System.Linq;
using Ultima.Benchmarks.Harness;
using Ultima.IO;
using Ultima.Text;

namespace Ultima.Benchmarks.Workloads
{
    /// <summary>
    /// Cliloc loads through StringList, and the Mythic decompression of Cliloc.enu split into its two stages.
    /// </summary>
    internal static class ClilocWorkloads
    {
        private static readonly string[] _languages = { "enu", "deu", "chs", "cht", "esp", "fra", "jpn", "kor" };

        public static IEnumerable<Workload> All()
        {
            yield return new Workload("cliloc-enu", "new StringList(files, \"enu\", false).", session => Load(session, new[] { "enu" }));
            yield return new Workload("cliloc-all", "new StringList of every Cliloc.* language the client has.", session => Load(session, _languages));
            yield return new Workload("mythic-cliloc", "Cliloc.enu: MoveToFrontCoding.Decode, then MythicDecompress.TryInternalDecompress.", Mythic);
        }

        private static Prepared Load(BenchSession session, string[] languages)
        {
            string[] present = languages.Where(l => session.HasFile("cliloc." + l)).ToArray();
            if (present.Length == 0)
            {
                throw new WorkloadSkippedException("no cliloc files");
            }

            return new Prepared(context =>
            {
                foreach (string language in present)
                {
                    StringList list = new StringList(session.Files, language, false);
                    context.Add(language);
                    context.Add(list.LoadWarning);
                    context.Add(list.Entries.Count);
                    foreach (StringEntry entry in list.Entries)
                    {
                        context.Add((entry.Number * 16L) + (int)entry.Flag);
                        context.Add(entry.Text);
                    }
                }
            });
        }

        private static Prepared Mythic(BenchSession session)
        {
            string path = session.Files.GetFilePath("cliloc.enu");
            if (path == null)
            {
                throw new WorkloadSkippedException("no Cliloc.enu");
            }

            // A plain file's first bytes read as a length of about 2.4 GB; anything decompressible is far smaller.
            byte[] probe = File.ReadAllBytes(path);
            uint length = MythicDecompress.PeekDecompressedLength(probe);
            if (length == 0 || length > 256 << 20 || !MythicDecompress.TryDecompress(probe, new byte[length], out _))
            {
                throw new WorkloadSkippedException("Cliloc.enu is not Mythic compressed");
            }

            return new Prepared(context =>
            {
                byte[] file;
                using (context.Stage("read"))
                {
                    file = File.ReadAllBytes(path);
                }

                ReadOnlySpan<byte> input = file.AsSpan(4);
                byte[] moved = new byte[input.Length];
                using (context.Stage("mtf"))
                {
                    MoveToFrontCoding.Decode(input, moved);
                }

                byte[] output = new byte[length];
                int written;
                using (context.Stage("stage2"))
                {
                    if (!MythicDecompress.TryInternalDecompress(moved, output, out written))
                    {
                        throw new InvalidDataException("Cliloc.enu did not decompress.");
                    }
                }

                context.AddPixels<byte>(output.AsSpan(0, written));
            });
        }
    }
}
