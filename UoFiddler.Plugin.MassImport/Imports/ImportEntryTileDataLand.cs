// /***************************************************************************
//  *
//  * $Author: Turley
//  *
//  * "THE BEER-WARE LICENSE"
//  * As long as you retain this notice you can do whatever you want with
//  * this stuff. If we meet some day, and you think this stuff is worth it,
//  * you can buy me a beer in return.
//  *
//  ***************************************************************************/

using System.Collections.Generic;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Plugin.MassImport.Imports
{
    public class ImportEntryTileDataLand : ImportEntry
    {
        public ImportEntryTileDataLand(Ultima.UltimaClient client, FileChangeTracker changes, AppEvents events)
            : base(client, changes, events)
        {
        }

        private string[] _tiledata;

        public override string Name => "TileDataLand";

        // Minimum column counts: 35 for pre-HSA clients (1 ID + 2 fields + 32 flags),
        // 66 for HSA clients (1 ID + 2 fields + 63 flags).
        private const int _landDataColumnsHsa = 66;

        protected override void TestFile(ref string message)
        {
            if (!File.EndsWith(".csv", System.StringComparison.OrdinalIgnoreCase))
            {
                message += " Invalid file format";
                Valid = false;
            }
            else
            {
                Valid = GetTileDataInfo(File, ref message, ref _tiledata);
                if (Valid && Client.Art.IsUOAHS() && _tiledata.Length < _landDataColumnsHsa)
                {
                    message += " (old-format CSV: missing extended HSA flags will default to 0)";
                }
            }
        }

        public override void Import(bool direct, ref Dictionary<string, bool> changedClasses)
        {
            Client.TileData.LandTable[Index].ReadData(_tiledata, FlagColumns, Client.Art.IsUOAHS());
            // Marked unsaved even with direct save: a refused or failed save must not lose the import.
            Changes.SetChanged(FileChangeTracker.TileData, true);
            if (!direct)
            {
                Events.RaiseTileDataChanged(this, Index);
            }

            changedClasses["TileData"] = true;
        }
    }
}