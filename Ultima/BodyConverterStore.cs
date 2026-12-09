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

namespace Ultima
{
    /// <summary>
    /// The bodyconv.def translation tables of one <see cref="UltimaClient"/>, read when the store is created.
    /// </summary>
    public sealed class BodyConverterStore : IBodyConverterStore
    {
        private readonly UltimaClient _client;

        // Reverse maps: in-file body id → server body id (first match wins,
        // matching the historical linear-scan behavior of GetTrueBody).
        private Dictionary<int, int> _reverse1;
        private Dictionary<int, int> _reverse2;
        private Dictionary<int, int> _reverse3;
        private Dictionary<int, int> _reverse4;
        private Dictionary<int, int> _reverse5;

        public BodyConverterStore(UltimaClient client)
        {
            ArgumentNullException.ThrowIfNull(client);

            _client = client;
            Initialize();
        }

        public int[] Table1 { get; private set; }
        public int[] Table2 { get; private set; }
        public int[] Table3 { get; private set; }
        public int[] Table4 { get; private set; }
        public int[] Table5 { get; private set; }

        /// <summary>
        /// Fills bodyconv.def Tables
        /// </summary>
        public void Initialize()
        {
            string path = _client.Files.GetFilePath("bodyconv.def");
            if (path == null)
            {
                // No conversions in this client: drop the previous client's tables.
                Table1 = Table2 = Table3 = Table4 = Table5 = null;
                _reverse1 = _reverse2 = _reverse3 = _reverse4 = _reverse5 = null;
                return;
            }

            List<int> list1 = new List<int>();
            List<int> list2 = new List<int>();
            List<int> list3 = new List<int>();
            List<int> list4 = new List<int>();
            List<int> list5 = new List<int>();

            int max1 = 0;
            int max2 = 0;
            int max3 = 0;
            int max4 = 0;
            int max5 = 0;

            using (var ip = new StreamReader(path))
            {
                while (ip.ReadLine() is { } line)
                {
                    line = line.Trim();

                    if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("\""))
                    {
                        continue;
                    }

                    try
                    {
                        string[] split = line.Split(new [] {'\t', ' '}, StringSplitOptions.RemoveEmptyEntries);

                        bool hasOriginalBodyId = int.TryParse(split[0], out int original);
                        if (!hasOriginalBodyId)
                        {
                            // First item in array is not an int which means
                            // it's probably wrong line to parse. So we skip it.
                            continue;
                        }

                        if (!int.TryParse(split[1], out int anim2))
                        {
                            anim2 = -1;
                        }

                        if (!int.TryParse(split[2], out int anim3))
                        {
                            anim3 = -1;
                        }

                        if (!int.TryParse(split[3], out int anim4))
                        {
                            anim4 = -1;
                        }

                        if (!int.TryParse(split[4], out int anim5))
                        {
                            anim5 = -1;
                        }

                        int anim6 = -1;
                        if (split.Length > 5 && !int.TryParse(split[5], out anim6))
                        {
                            anim6 = -1;
                        }

                        if (anim2 != -1)
                        {
                            if (anim2 == 68)
                            {
                                anim2 = 122;
                            }

                            if (original > max1)
                            {
                                max1 = original;
                            }

                            list1.Add(original);
                            list1.Add(anim2);
                        }

                        if (anim3 != -1)
                        {
                            if (original > max2)
                            {
                                max2 = original;
                            }

                            list2.Add(original);
                            list2.Add(anim3);
                        }

                        if (anim4 != -1)
                        {
                            if (original > max3)
                            {
                                max3 = original;
                            }

                            list3.Add(original);
                            list3.Add(anim4);
                        }

                        if (anim5 != -1)
                        {
                            if (original > max4)
                            {
                                max4 = original;
                            }

                            list4.Add(original);
                            list4.Add(anim5);
                        }

                        if (anim6 != -1)
                        {
                            if (original > max5)
                            {
                                max5 = original;
                            }

                            list5.Add(original);
                            list5.Add(anim6);
                        }
                    }
                    catch
                    {
                        // TODO: ignored?
                    }
                }
            }

            Table1 = BuildTable(max1, list1);
            Table2 = BuildTable(max2, list2);
            Table3 = BuildTable(max3, list3);
            Table4 = BuildTable(max4, list4);
            Table5 = BuildTable(max5, list5);

            _reverse1 = BuildReverse(list1);
            _reverse2 = BuildReverse(list2);
            _reverse3 = BuildReverse(list3);
            _reverse4 = BuildReverse(list4);
            _reverse5 = BuildReverse(list5);
        }

        private static int[] BuildTable(int max, List<int> pairs)
        {
            int[] table = new int[max + 1];

            for (int i = 0; i < table.Length; ++i)
            {
                table[i] = -1;
            }

            for (int i = 0; i < pairs.Count; i += 2)
            {
                table[pairs[i]] = pairs[i + 1];
            }

            return table;
        }

        private static Dictionary<int, int> BuildReverse(List<int> pairs)
        {
            // pairs is [server0, inFile0, server1, inFile1, ...] from the
            // forward-table population pass. Insert in order so first server
            // body to claim an in-file id wins — matches the historical
            // linear-scan-from-zero behavior of GetTrueBody.
            var map = new Dictionary<int, int>(pairs.Count / 2);
            for (int i = 0; i < pairs.Count; i += 2)
            {
                int serverBody = pairs[i];
                int inFile = pairs[i + 1];
                if (!map.ContainsKey(inFile))
                {
                    map[inFile] = serverBody;
                }
            }
            return map;
        }

        /// <summary>
        /// Checks to see if <paramref name="body" /> is contained within the mapping table.
        /// </summary>
        /// <returns>True if it is, false if not.</returns>
        public bool Contains(int body)
        {
            if (Table1 != null && body >= 0 && body < Table1.Length && Table1[body] != -1)
            {
                return true;
            }

            if (Table2 != null && body >= 0 && body < Table2.Length && Table2[body] != -1)
            {
                return true;
            }

            if (Table3 != null && body >= 0 && body < Table3.Length && Table3[body] != -1)
            {
                return true;
            }

            if (Table4 != null && body >= 0 && body < Table4.Length && Table4[body] != -1)
            {
                return true;
            }

            if (Table5 != null && body >= 0 && body < Table5.Length && Table5[body] != -1)
            {
                return true;
            }

            return false;
        }

        /// <inheritdoc cref="IBodyConverterStore.Convert"/>
        public int Convert(ref int body)
        {
            if (Table1 != null && body >= 0 && body < Table1.Length)
            {
                int val = Table1[body];

                if (val != -1)
                {
                    body = val;
                    return 2;
                }
            }

            if (Table2 != null && body >= 0 && body < Table2.Length)
            {
                int val = Table2[body];

                if (val != -1)
                {
                    body = val;
                    return 3;
                }
            }

            if (Table3 != null && body >= 0 && body < Table3.Length)
            {
                int val = Table3[body];

                if (val != -1)
                {
                    body = val;
                    return 4;
                }
            }

            if (Table4 != null && body >= 0 && body < Table4.Length)
            {
                int val = Table4[body];

                if (val != -1)
                {
                    body = val;
                    return 5;
                }
            }

            if (Table5 != null && body >= 0 && body < Table5.Length)
            {
                int val = Table5[body];
                if (val == -1)
                {
                    return 1;
                }

                body = val;
                return 6;
            }

            return 1;
        }

        /// <summary>
        /// Converts backward
        /// </summary>
        /// <param name="fileType"></param>
        /// <param name="index"></param>
        /// <returns></returns>
        public int GetTrueBody(int fileType, int index)
        {
            if (index < 0)
            {
                return -1;
            }

            Dictionary<int, int> map = fileType switch
            {
                1 => null,           // anim.mul: server id == in-file id
                2 => _reverse1,
                3 => _reverse2,
                4 => _reverse3,
                5 => _reverse4,
                6 => _reverse5,
                _ => null
            };

            if (fileType == 1)
            {
                return index;
            }

            return map != null && map.TryGetValue(index, out int serverBody) ? serverBody : -1;
        }
    }
}
