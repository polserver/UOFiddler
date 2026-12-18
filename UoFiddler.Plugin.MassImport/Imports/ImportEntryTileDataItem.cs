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
    public class ImportEntryTileDataItem : ImportEntry
    {
        public ImportEntryTileDataItem(Ultima.UltimaClient client, FileChangeTracker changes, AppEvents events)
            : base(client, changes, events)
        {
        }

        private string[] _tiledata;

        public override int MaxIndex => Client.Art.GetMaxItemId();

        public override string Name => "TileDataItem";

        // Minimum column counts: 44 for pre-HSA clients (1 ID + 11 fields + 32 flags),
        // 75 for HSA clients (1 ID + 11 fields + 63 flags).
        private const int _itemDataColumnsHsa = 75;

        protected override void TestFile(ref string message)
        {
            if (!File.EndsWith(".csv", System.StringComparison.OrdinalIgnoreCase))
            {
                message += " Invalid File format";
                Valid = false;
            }
            else
            {
                Valid = GetTileDataInfo(File, ref message, ref _tiledata);
                if (Valid && Client.Art.IsUOAHS() && _tiledata.Length < _itemDataColumnsHsa)
                {
                    message += " (old-format CSV: missing extended HSA flags will default to 0)";
                }
            }
        }

        public override void Import(bool direct, ref Dictionary<string, bool> changedClasses)
        {
            Client.TileData.ItemTable[Index].ReadData(_tiledata, ItemValueColumn, FlagColumns, Client.Art.IsUOAHS());
            // Marked unsaved even with direct save: a refused or failed save must not lose the import.
            Changes.SetChanged(FileChangeTracker.TileData, true);
            if (!direct)
            {
                Events.RaiseTileDataChanged(this, Index + 0x4000);
            }

            changedClasses["TileData"] = true;
        }
    }
}