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
    public class ImportEntryTexture : ImportEntry
    {
        public ImportEntryTexture(Ultima.UltimaClient client, FileChangeTracker changes, AppEvents events)
            : base(client, changes, events)
        {
        }

        public override int MaxIndex => Client.Textures.GetIdxLength() - 1;

        public override string Name => "Texture";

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

                    Client.Textures.Replace(Index, bitmap);
                }
            }
            else
            {
                Client.Textures.Remove(Index);
            }

            // Marked unsaved even with direct save: a refused or failed save must not lose the import.
            Changes.SetChanged(FileChangeTracker.Texture, true);
            if (!direct)
            {
                Events.RaiseTextureChanged(this, Index);
            }

            changedClasses["Texture"] = true;
        }
    }
}