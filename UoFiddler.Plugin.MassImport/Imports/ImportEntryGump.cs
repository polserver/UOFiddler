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
using System.Drawing;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Plugin.MassImport.Imports
{
    public class ImportEntryGump : ImportEntry
    {
        public ImportEntryGump(Ultima.UltimaClient client, FileChangeTracker changes, AppEvents events)
            : base(client, changes, events)
        {
        }

        public override int MaxIndex => 0xFFFF;

        public override string Name => "Gump";

        public override void Import(bool direct, ref Dictionary<string, bool> changedClasses)
        {
            if (!Remove)
            {
                using (var bmpTemp = new Bitmap(File))
                {
                    Bitmap bitmap = new Bitmap(bmpTemp);

                    if (File.EndsWith(".bmp", System.StringComparison.OrdinalIgnoreCase))
                    {
                        bitmap = Utils.ConvertBmpAndDispose(bitmap);
                    }

                    Client.Gumps.ReplaceGump(Index, bitmap);
                }
            }
            else
            {
                Client.Gumps.RemoveGump(Index);
            }

            // Marked unsaved even with direct save: a refused or failed save must not lose the import.
            Changes.SetChanged(FileChangeTracker.Gumps, true);
            if (!direct)
            {
                Events.RaiseGumpChanged(this, Index);
            }

            changedClasses["Gumps"] = true;
        }
    }
}