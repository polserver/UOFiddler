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
using System.Text.RegularExpressions;
using Ultima;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// The equipment conversions of one client's equipconv.def, per body.
    /// </summary>
    public sealed class EquipTable
    {
        private EquipTable()
        {
        }

        public Dictionary<int, EquipTableEntry> HumanMale { get; } = new Dictionary<int, EquipTableEntry>();
        public Dictionary<int, EquipTableEntry> HumanFemale { get; } = new Dictionary<int, EquipTableEntry>();
        public Dictionary<int, EquipTableEntry> ElvenMale { get; } = new Dictionary<int, EquipTableEntry>();
        public Dictionary<int, EquipTableEntry> ElvenFemale { get; } = new Dictionary<int, EquipTableEntry>();
        public Dictionary<int, EquipTableEntry> GargoyleMale { get; } = new Dictionary<int, EquipTableEntry>();
        public Dictionary<int, EquipTableEntry> GargoyleFemale { get; } = new Dictionary<int, EquipTableEntry>();
        public Dictionary<int, Dictionary<int, EquipTableEntry>> Misc { get; } = new Dictionary<int, Dictionary<int, EquipTableEntry>>();

        /// <summary>
        /// Reads equipconv.def of <paramref name="client"/>; empty when the client has none.
        /// </summary>
        public static EquipTable Load(UltimaClient client)
        {
            ArgumentNullException.ThrowIfNull(client);

            return Load(client.Files.GetFilePath("equipconv.def"));
        }

        /// <summary>
        /// Reads the equipconv.def at <paramref name="path"/>; empty when <paramref name="path"/> is null.
        /// </summary>
        public static EquipTable Load(string path)
        {
            EquipTable table = new EquipTable();
            if (path == null)
            {
                return table;
            }

            using (StreamReader ip = new StreamReader(path))
            {
                string line;
                while ((line = ip.ReadLine()) != null)
                {
                    if ((line = line.Trim()).Length == 0
                            || line.StartsWith("#")
                            || line.StartsWith("\""))
                    {
                        continue;
                    }
                    //#bodyType	#equipmentID	#convertToID	#GumpIDToUse	#hue
                    //GumpID (0 = equipmentID + 50000, -1 = convertToID + 50000, other numbers are the actual gumpID )

                    try
                    {
                        string[] split = Regex.Split(line, @"\s+");

                        int bodyType = Convert.ToInt32(split[0]);
                        int animId = Convert.ToInt32(split[1]);
                        int convertId = Convert.ToInt32(split[2]);
                        int gumpId = Convert.ToInt32(split[3]);
                        int hue = Convert.ToInt32(split[4]);

                        if (gumpId == 0)
                        {
                            gumpId = animId + 50000;
                        }
                        else if (gumpId == -1)
                        {
                            gumpId = convertId + 50000;
                        }

                        EquipTableEntry entry = new EquipTableEntry(gumpId, hue, convertId);
                        table.Add(bodyType, animId, entry);
                    }
                    catch
                    {
                        // ignored
                    }
                }
            }

            return table;
        }

        private void Add(int bodyType, int animId, EquipTableEntry entry)
        {
            switch (bodyType)
            {
                case 400:
                    HumanMale[animId] = entry;
                    break;
                case 401:
                    HumanFemale[animId] = entry;
                    break;
                case 605:
                    ElvenMale[animId] = entry;
                    break;
                case 606:
                    ElvenFemale[animId] = entry;
                    break;
                case 666:
                    GargoyleMale[animId] = entry;
                    break;
                case 667:
                    GargoyleFemale[animId] = entry;
                    break;
                default:
                    if (!Misc.ContainsKey(animId))
                    {
                        Misc[animId] = new Dictionary<int, EquipTableEntry>();
                    }

                    Misc[animId][bodyType] = entry;
                    break;
            }
        }
    }
}
