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
using System.Linq;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// The decisions of the Map tab's Save: default ticks, the confirm button, the files a choice writes and the notes
    /// shown beside it.
    /// </summary>
    public static class MapSavePlan
    {
        public static string MapFileName(MapSaveRow row) => row.MapUop ? $"map{row.MapId}LegacyMUL.uop" : $"map{row.MapId}.mul";

        public static string[] StaticsFileNames(MapSaveRow row) =>
            new[] { $"staidx{row.FileIndex}.mul", $"statics{row.FileIndex}.mul" };

        /// <summary>
        /// Statics ticked on the first map of each statics file, Map unticked. Maps that share a statics file (Felucca and
        /// Trammel of a client without map1) cannot be saved together, each holds its own changes.
        /// </summary>
        public static void TickDefaults(IEnumerable<MapSaveRow> rows)
        {
            ArgumentNullException.ThrowIfNull(rows);

            HashSet<int> files = new HashSet<int>();
            foreach (MapSaveRow row in rows)
            {
                row.Statics = files.Add(row.FileIndex);
                row.Map = false;
            }
        }

        /// <summary>"Save Statics", "Save Map" or "Save Map + Statics" after what is ticked on any row; "Save" when nothing is.</summary>
        public static string ConfirmText(IEnumerable<MapSaveRow> rows)
        {
            ArgumentNullException.ThrowIfNull(rows);

            bool statics = false;
            bool map = false;
            foreach (MapSaveRow row in rows)
            {
                statics |= row.Statics;
                map |= row.Map;
            }

            if (statics && map)
            {
                return "Save Map + Statics";
            }

            if (statics)
            {
                return "Save Statics";
            }

            return map ? "Save Map" : "Save";
        }

        /// <summary>True when anything is ticked and no two ticked maps share a statics file.</summary>
        public static bool CanConfirm(IReadOnlyCollection<MapSaveRow> rows)
        {
            ArgumentNullException.ThrowIfNull(rows);

            return rows.Any(row => row.Statics || row.Map) && SharedFileConflicts(rows).Count == 0;
        }

        /// <summary>One line per statics file that more than one map has Statics ticked for.</summary>
        public static IReadOnlyList<string> SharedFileConflicts(IEnumerable<MapSaveRow> rows)
        {
            ArgumentNullException.ThrowIfNull(rows);

            List<string> lines = new List<string>();
            foreach (IGrouping<int, MapSaveRow> group in rows.Where(row => row.Statics).GroupBy(row => row.FileIndex))
            {
                List<MapSaveRow> sharing = group.ToList();
                if (sharing.Count > 1)
                {
                    lines.Add($"{Names(sharing)} share {Pair(sharing[0])}: tick Statics on one of them.");
                }
            }

            return lines;
        }

        /// <summary>The files the choice writes, in writing order (per row the statics pair, then the map file), each once.</summary>
        public static IReadOnlyList<string> FileNames(IEnumerable<MapSaveRow> rows)
        {
            ArgumentNullException.ThrowIfNull(rows);

            List<string> files = new List<string>();
            foreach (MapSaveRow row in rows)
            {
                if (row.Statics)
                {
                    files.AddRange(StaticsFileNames(row));
                }

                if (row.Map)
                {
                    files.Add(MapFileName(row));
                }
            }

            return files.Distinct(StringComparer.Ordinal).ToList();
        }

        /// <summary>
        /// What the user should know before writing, per row in order: an override pair the client reads instead, diff
        /// patches that are drawn but not written, a statics file shared with another map (listed or not), a missing
        /// map file.
        /// </summary>
        public static IReadOnlyList<string> Notes(IReadOnlyList<MapSaveRow> rows)
        {
            ArgumentNullException.ThrowIfNull(rows);

            List<string> notes = new List<string>();
            HashSet<int> sharedNoted = new HashSet<int>();
            foreach (MapSaveRow row in rows)
            {
                if (row.Statics && row.HasOverride)
                {
                    notes.Add($"{row.Name}: staidx{row.FileIndex}x.mul is present; the client reads that pair instead, so the saved statics may not show in game.");
                }

                if (row.Statics && row.HasDiffPatches)
                {
                    notes.Add($"{row.Name}: Use Map Diff patches are drawn but not saved; Write Files > Diff to Map Copy... writes the same files, without these changes.");
                }

                // The output is built from the client's files, never from an earlier save of the other map.
                if (row.Statics && row.SharesFileWith.Count > 0)
                {
                    string others = Names(row.SharesFileWith);
                    notes.Add($"{row.Name} reads {Pair(row)} with {others}: this writes them from the client's files plus {row.Name}'s changes only, replacing any earlier save of {others} in the output folder.");
                }

                List<MapSaveRow> sharing = rows.Where(other => other.FileIndex == row.FileIndex).ToList();
                if (sharing.Count > 1 && sharing.Count(other => other.Statics) <= 1 && sharedNoted.Add(row.FileIndex))
                {
                    notes.Add($"{Names(sharing)} share {Pair(row)}: the one not saved stays unsaved, and saving it later overwrites the other's file.");
                }

                if (!row.CanWriteMap)
                {
                    notes.Add($"{row.Name}: no map{row.MapId}.mul or map{row.MapId}LegacyMUL.uop in this client, so Map cannot be written.");
                }
            }

            return notes;
        }

        /// <summary>The status line after a save: "Saved staidx1.mul, statics1.mul to {folder}".</summary>
        public static string SavedMessage(IEnumerable<string> fileNames, string folder)
        {
            ArgumentNullException.ThrowIfNull(fileNames);

            return $"Saved {string.Join(", ", fileNames)} to {folder}";
        }

        private static string Pair(MapSaveRow row)
        {
            string[] files = StaticsFileNames(row);
            return $"{files[0]} and {files[1]}";
        }

        private static string Names(IReadOnlyList<MapSaveRow> rows) => Names(rows.Select(row => row.Name).ToList());

        private static string Names(IReadOnlyList<string> names)
        {
            if (names.Count == 1)
            {
                return names[0];
            }

            if (names.Count == 2)
            {
                return $"{names[0]} and {names[1]}";
            }

            return string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];
        }
    }
}
