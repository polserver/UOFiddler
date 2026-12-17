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
using System.Text;
using System.Windows.Forms;

namespace UoFiddler.Controls.Classes.TabCommands
{
    /// <summary>Fixed ids, keys, scopes and key text of the commands every tab shares.</summary>
    public static class StandardCommands
    {
        public const string Save = "Save";
        public const string FindName = "FindName";
        public const string GoToIndex = "GoToIndex";
        public const string FindNext = "FindNext";
        public const string FindPrevious = "FindPrevious";
        public const string Export = "Export";
        public const string Remove = "Remove";
        public const string Rename = "Rename";
        public const string Copy = "Copy";
        public const string Paste = "Paste";
        public const string PrimaryAction = "PrimaryAction";

        private static readonly (string Id, Keys Key, TabCommandScope Scope, string Text)[] _definitions =
        {
            (Save, Keys.Control | Keys.S, TabCommandScope.Tab, "Save"),
            (FindName, Keys.Control | Keys.F, TabCommandScope.Tab, "Find by name"),
            (GoToIndex, Keys.Control | Keys.G, TabCommandScope.Tab, "Go to index"),
            (FindNext, Keys.F3, TabCommandScope.Tab, "Find next"),
            (FindPrevious, Keys.Shift | Keys.F3, TabCommandScope.Tab, "Find previous"),
            (Export, Keys.Control | Keys.E, TabCommandScope.Tab, "Export selected"),
            (Remove, Keys.Delete, TabCommandScope.EntryList, "Remove"),
            (Rename, Keys.F2, TabCommandScope.EntryList, "Rename"),
            (Copy, Keys.Control | Keys.C, TabCommandScope.EntryList, "Copy"),
            (Paste, Keys.Control | Keys.V, TabCommandScope.EntryList, "Paste"),
            (PrimaryAction, Keys.Enter, TabCommandScope.EntryList, "Open / play selected")
        };

        private static readonly IReadOnlyList<string> _all = Array.ConvertAll(_definitions, definition => definition.Id);

        public static IReadOnlyList<string> All => _all;

        public static Keys KeyOf(string id) => Find(id).Key;

        public static TabCommandScope ScopeOf(string id) => Find(id).Scope;

        public static string TextOf(string id) => Find(id).Text;

        /// <summary>"Ctrl+S", "Shift+F3", "Del", "Enter", "Esc"; empty for <see cref="Keys.None"/>.</summary>
        public static string KeyText(Keys key)
        {
            if (key == Keys.None)
            {
                return string.Empty;
            }

            // The plain "+" key of a keyboard layout is Shift with the OEM plus key.
            if (key == (Keys.Shift | Keys.Oemplus))
            {
                return "+";
            }

            StringBuilder text = new StringBuilder();
            if ((key & Keys.Control) != 0)
            {
                text.Append("Ctrl+");
            }

            if ((key & Keys.Shift) != 0)
            {
                text.Append("Shift+");
            }

            if ((key & Keys.Alt) != 0)
            {
                text.Append("Alt+");
            }

            Keys code = key & Keys.KeyCode;
            if (code >= Keys.D0 && code <= Keys.D9)
            {
                text.Append((char)('0' + (code - Keys.D0)));
            }
            else if (code >= Keys.NumPad0 && code <= Keys.NumPad9)
            {
                text.Append("Num ").Append((char)('0' + (code - Keys.NumPad0)));
            }
            else
            {
                text.Append(code switch
                {
                    Keys.Delete => "Del",
                    Keys.Escape => "Esc",
                    Keys.Enter => "Enter",
                    Keys.Oemplus => "+",
                    Keys.OemMinus => "-",
                    Keys.Add => "Num +",
                    Keys.Subtract => "Num -",
                    _ => code.ToString()
                });
            }

            return text.ToString();
        }

        private static (string Id, Keys Key, TabCommandScope Scope, string Text) Find(string id)
        {
            foreach ((string Id, Keys Key, TabCommandScope Scope, string Text) definition in _definitions)
            {
                if (definition.Id == id)
                {
                    return definition;
                }
            }

            throw new ArgumentException($"Unknown standard command '{id}'.", nameof(id));
        }
    }
}
