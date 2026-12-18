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

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// One row of the Map tab's Save dialog: a map with unsaved statics and what to write for it.
    /// </summary>
    public sealed class MapSaveRow
    {
        private bool _map;

        /// <param name="mapId">The tab's map number.</param>
        /// <param name="fileIndex">The facet file the map reads.</param>
        /// <param name="name">The map's name from the profile.</param>
        /// <param name="canWriteMap">False when the client has no map file (mul or uop) for Map to copy.</param>
        public MapSaveRow(int mapId, int fileIndex, string name, bool canWriteMap = true)
        {
            MapId = mapId;
            FileIndex = fileIndex;
            Name = name ?? string.Empty;
            CanWriteMap = canWriteMap;
        }

        /// <summary>The tab's map number; Rewrite Map File names its file after it.</summary>
        public int MapId { get; }

        /// <summary>The facet file the map reads; the statics files are named after it.</summary>
        public int FileIndex { get; }

        public string Name { get; }

        /// <summary>Writes the statics with the pending changes.</summary>
        public bool Statics { get; set; }

        /// <summary>Writes the cleaned copy of the map file that Rewrite Map File writes; stays false without the file.</summary>
        public bool Map
        {
            get => _map;
            set => _map = value && CanWriteMap;
        }

        /// <summary>Whether the client has the map file Map copies (<c>map{MapId}.mul</c> or <c>map{MapId}LegacyMUL.uop</c>).</summary>
        public bool CanWriteMap { get; }

        /// <summary>Map writes <c>map{MapId}LegacyMUL.uop</c> instead of <c>map{MapId}.mul</c>, after the Save format option.</summary>
        public bool MapUop { get; set; }

        /// <summary>The client has an override pair (<c>staidx{FileIndex}x.mul</c>) it reads instead of the saved one.</summary>
        public bool HasOverride { get; init; }

        /// <summary>Use Map Diff is on and the facet has statics patches, which the tab draws but Save does not write.</summary>
        public bool HasDiffPatches { get; init; }

        /// <summary>
        /// The names of the other maps that read the same statics files (Felucca and Trammel of a client without
        /// map1), listed or not.
        /// </summary>
        public IReadOnlyList<string> SharesFileWith { get; init; } = Array.Empty<string>();
    }
}
