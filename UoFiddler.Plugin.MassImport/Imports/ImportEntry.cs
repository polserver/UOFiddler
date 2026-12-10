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
using UoFiddler.Controls.Classes;

namespace UoFiddler.Plugin.MassImport.Imports
{
    public abstract class ImportEntry
    {
        /// <param name="client">The client the entry imports into.</param>
        /// <param name="changes">The profile session's unsaved-changes flags, which an import sets.</param>
        /// <param name="events">The profile session's change notifications, which an import raises.</param>
        protected ImportEntry(Ultima.UltimaClient client, FileChangeTracker changes, AppEvents events)
        {
            Client = client ?? throw new System.ArgumentNullException(nameof(client));
            Changes = changes ?? throw new System.ArgumentNullException(nameof(changes));
            Events = events ?? throw new System.ArgumentNullException(nameof(events));
        }

        /// <summary>
        /// The client the entry imports into.
        /// </summary>
        public Ultima.UltimaClient Client { get; }

        /// <summary>
        /// The profile session's unsaved-changes flags.
        /// </summary>
        protected FileChangeTracker Changes { get; }

        /// <summary>
        /// The profile session's change notifications.
        /// </summary>
        protected AppEvents Events { get; }

        public virtual int MaxIndex => 0x3FFF;

        public abstract void Import(bool direct, ref Dictionary<string, bool> changedClasses);

        public abstract string Name { get; }

        public string File { get; set; }

        public int Index { get; set; }

        public bool Remove { get; set; }

        public bool Valid { get; set; }

        protected virtual void TestFile(ref string message)
        {
            if (File.EndsWith(".bmp", System.StringComparison.OrdinalIgnoreCase) || File.EndsWith(".tiff", System.StringComparison.OrdinalIgnoreCase) || File.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase) || File.EndsWith(".jpg", System.StringComparison.OrdinalIgnoreCase) || File.EndsWith(".jpeg", System.StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            message += " Invalid image format";
            Valid = false;
        }

        public string Test()
        {
            string message = $"{Name}: ({Index})";
            Valid = true;

            if (Index < 0)
            {
                message += " Invalid Index ";
                Valid = false;
            }

            if (Index > MaxIndex)
            {
                message += " Invalid Index ";
                Valid = false;
            }

            if (!Remove)
            {
                if (!System.IO.File.Exists(File))
                {
                    message += $" File not found ({File}) ";
                    Valid = false;
                }
                else
                {
                    TestFile(ref message);
                }
            }

            if (!Valid)
            {
                return message;
            }

            message += !Remove ? $" Add/Replace ({File})" : " Remove";

            return message;
        }

        /// <summary>
        /// Column of the item Value field in the CSV last read by <see cref="GetTileDataInfo"/>, or -1
        /// when its header has none.
        /// </summary>
        protected int ItemValueColumn { get; private set; } = -1;

        /// <summary>
        /// Flag columns named in the header of the CSV last read by <see cref="GetTileDataInfo"/>, or
        /// null when it has no header, so flags are read by position.
        /// </summary>
        protected Dictionary<int, Ultima.TileFlag> FlagColumns { get; private set; }

        protected bool GetTileDataInfo(string fileName, ref string message, ref string[] tiledata)
        {
            ItemValueColumn = -1;
            FlagColumns = null;
            try
            {
                using (StreamReader sr = Ultima.TileDataCsv.OpenCsv(fileName))
                {
                    while (sr.ReadLine() is { } line)
                    {
                        line = line.Trim();

                        if (line.Length == 0 || line.StartsWith('#'))
                        {
                            continue;
                        }

                        if (line.StartsWith("ID;"))
                        {
                            ItemValueColumn = Ultima.TileDataCsv.FindItemValueColumn(line);
                            FlagColumns = Ultima.TileDataCsv.FindFlagColumns(line);
                            continue;
                        }

                        string[] split = line.Split(';');

                        if (split.Length < 35)
                        {
                            continue;
                        }

                        if (!Utils.ConvertStringToInt(split[0], out int id))
                        {
                            continue;
                        }

                        if (Index != id)
                        {
                            continue;
                        }

                        tiledata = split;

                        return true;
                    }
                }
            }
            catch
            {
                // ignored
            }

            message += " No Tiledata information found";

            return false;
        }
    }
}