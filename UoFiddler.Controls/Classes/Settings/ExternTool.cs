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

using System.Collections.Generic;

namespace UoFiddler.Controls.Classes.Settings
{
    /// <summary>
    /// An external program in the Extern Tools menu, with named argument sets to start it with.
    /// </summary>
    public sealed class ExternTool
    {
        public string Name { get; set; }
        public string FileName { get; set; }
        public List<string> Args { get; }
        public List<string> ArgsName { get; }

        public ExternTool(string name, string filename)
        {
            Name = name;
            FileName = filename;
            Args = new List<string>();
            ArgsName = new List<string>();
        }

        public string FormatName()
        {
            return $"{Name}: {FileName}";
        }

        public string FormatArg(int i)
        {
            return $"{ArgsName[i]}: {Args[i]}";
        }
    }
}
