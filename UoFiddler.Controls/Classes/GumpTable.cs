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
using Ultima;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// The gump replacements of one client's gump.def. Seems only used if the gump is invalid.
    /// </summary>
    public sealed class GumpTable
    {
        private GumpTable()
        {
        }

        public Dictionary<int, GumpTableEntry> Entries { get; } = new Dictionary<int, GumpTableEntry>();

        /// <summary>
        /// Reads gump.def of <paramref name="client"/>; empty when the client has none.
        /// </summary>
        public static GumpTable Load(UltimaClient client)
        {
            ArgumentNullException.ThrowIfNull(client);

            return Load(client.Files.GetFilePath("gump.def"));
        }

        /// <summary>
        /// Reads the gump.def at <paramref name="path"/>; empty when <paramref name="path"/> is null.
        /// </summary>
        public static GumpTable Load(string path)
        {
            GumpTable table = new GumpTable();
            if (path == null)
            {
                return table;
            }

            using (StreamReader ip = new StreamReader(path))
            {
                string line;
                while ((line = ip.ReadLine()) != null)
                {
                    if ((line = line.Trim()).Length == 0 || line.StartsWith("#"))
                    {
                        continue;
                    }

                    try
                    {
                        // <ORIG BODY> {<NEW BODY>} <NEW HUE>
                        int index1 = line.IndexOf("{", StringComparison.Ordinal);
                        int index2 = line.IndexOf("}", StringComparison.Ordinal);

                        string param1 = line.Substring(0, index1);
                        string param2 = line.Substring(index1 + 1, index2 - index1 - 1);
                        string param3 = line.Substring(index2 + 1);

                        int iParam1 = Convert.ToInt32(param1.Trim());
                        int iParam2 = Convert.ToInt32(param2.Trim());
                        int iParam3 = Convert.ToInt32(param3.Trim());

                        table.Entries[iParam1] = new GumpTableEntry(iParam1, iParam2, iParam3);
                    }
                    catch
                    {
                        // ignored
                    }
                }
            }

            return table;
        }
    }
}
