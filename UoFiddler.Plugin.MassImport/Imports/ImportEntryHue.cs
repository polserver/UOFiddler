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
    public class ImportEntryHue : ImportEntry
    {
        public ImportEntryHue(Ultima.UltimaClient client, FileChangeTracker changes, AppEvents events)
            : base(client, changes, events)
        {
        }

        public override int MaxIndex => Client.Hues.List.Length - 1;

        public override string Name => "Hue";

        protected override void TestFile(ref string message)
        {
            if (!File.EndsWith(".txt", System.StringComparison.OrdinalIgnoreCase))
            {
                message += " Invalid file format";
                Valid = false;
            }
            else
            {
                Valid = true;
            }
        }

        public override void Import(bool direct, ref Dictionary<string, bool> changedClasses)
        {
            if (!Remove)
            {
                Client.Hues.List[Index].Import(File);
            }
            else
            {
                Client.Hues.List[Index].Name = "";

                for (int i = 0; i < Client.Hues.List[Index].Colors.Length; ++i)
                {
                    Client.Hues.List[Index].Colors[i] = 0;
                }

                Client.Hues.List[Index].TableStart = 0;
                Client.Hues.List[Index].TableEnd = 0;
            }

            // Marked unsaved even with direct save: a refused or failed save must not lose the import.
            Changes.SetChanged(FileChangeTracker.Hues, true);
            if (!direct)
            {
                Events.RaiseHueChanged();
            }

            changedClasses["Hues"] = true;
        }
    }
}