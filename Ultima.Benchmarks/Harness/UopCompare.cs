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

namespace Ultima.Benchmarks.Harness
{
    /// <summary>
    /// cmpuop: compares two packed UOPs byte for byte, ignoring the entry-header timestamps (and the table
    /// Adler32 of those headers) that differ between two packs of the same data.
    /// </summary>
    internal static class UopCompare
    {
        private const int _chunkSize = 1 << 20;

        public static int Run(string pathA, string pathB)
        {
            long lengthA = new FileInfo(pathA).Length;
            long lengthB = new FileInfo(pathB).Length;
            if (lengthA != lengthB)
            {
                Console.WriteLine($"cmpuop: LENGTH differs {lengthA} vs {lengthB}");
                return 2;
            }

            List<(long Start, int Length)> mask = Hashing.ReadUopMask(pathA);
            byte[] a = new byte[_chunkSize];
            byte[] b = new byte[_chunkSize];
            long differing = 0;
            long first = -1;

            using (FileStream streamA = new FileStream(pathA, FileMode.Open, FileAccess.Read, FileShare.Read, 1))
            using (FileStream streamB = new FileStream(pathB, FileMode.Open, FileAccess.Read, FileShare.Read, 1))
            {
                long position = 0;
                int maskA = 0;
                int maskB = 0;
                while (position < lengthA)
                {
                    int count = (int)Math.Min(_chunkSize, lengthA - position);
                    streamA.ReadExactly(a, 0, count);
                    streamB.ReadExactly(b, 0, count);
                    maskA = Hashing.ApplyMask(mask, maskA, position, a.AsSpan(0, count));
                    maskB = Hashing.ApplyMask(mask, maskB, position, b.AsSpan(0, count));
                    for (int i = 0; i < count; i++)
                    {
                        if (a[i] != b[i])
                        {
                            differing++;
                            if (first < 0)
                            {
                                first = position + i;
                            }
                        }
                    }

                    position += count;
                }
            }

            Console.WriteLine($"cmpuop {Path.GetFileName(pathA)}: {lengthA} bytes, {mask.Count / 2} timestamped entry headers masked: "
                + (differing == 0 ? "IDENTICAL" : $"{differing} bytes DIFFER, first at {first}"));
            return differing == 0 ? 0 : 2;
        }
    }
}
