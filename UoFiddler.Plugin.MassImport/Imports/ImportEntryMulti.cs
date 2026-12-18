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
using System.IO;
using System.Linq;
using Ultima.Multis;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Plugin.MassImport.Imports
{
    internal class ImportEntryMulti : ImportEntry
    {
        public ImportEntryMulti(Ultima.UltimaClient client, FileChangeTracker changes, AppEvents events)
            : base(client, changes, events)
        {
        }

        public override int MaxIndex => MultiStore.MaximumMultiIndex - 1;

        public override string Name => "Multi";

        public override void Import(bool direct, ref Dictionary<string, bool> changedClasses)
        {
            if (!Remove)
            {
                var fileExtension = Path.GetExtension(File);

                MultiImportType importType;

                switch (fileExtension)
                {
                    case ".txt":
                        importType = MultiImportType.TXT;
                        break;
                    case ".wsc":
                        importType = MultiImportType.WSC;
                        break;
                    case ".uoa":
                        importType = MultiImportType.UOA;
                        break;
                    case ".uoab":
                        importType = MultiImportType.UOAB;
                        break;
                    case ".csv":
                        importType = MultiImportType.CSV;
                        break;
                    default:
                        importType = MultiImportType.TXT;
                        break;
                }

                Client.Multis.ImportFromFile(Index, File, importType);
            }
            else
            {
                Client.Multis.Remove(Index);
            }

            // Marked unsaved even with direct save: a refused or failed save must not lose the import.
            Changes.SetChanged(FileChangeTracker.Multis, true);
            if (!direct)
            {
                Events.RaiseMultiChanged(this, Index);
            }

            changedClasses["Multis"] = true;
        }

        protected override void TestFile(ref string message)
        {
            string[] validExtensions = new [] {".txt", ".wsc", ".csv", ".uoa", ".uoab"};

            var fileExtension = Path.GetExtension(File);

            if (!validExtensions.Contains(fileExtension))
            {
                message += $" Invalid multi file format ({File})";

                Valid = false;
            }
            else
            {
                Valid = true;
            }
        }
    }
}