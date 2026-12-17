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
using System.Windows.Forms;
using UoFiddler.Controls.Classes.TabCommands;

namespace UoFiddler.Forms
{
    /// <summary>One line of the Keyboard Shortcuts window.</summary>
    public sealed record ShortcutRow(string Group, string Keys, string Action);

    /// <summary>Builds the rows of the Keyboard Shortcuts window from the tabs' own command tables.</summary>
    public static class KeyboardShortcutRows
    {
        public const string GeneralGroup = "General";
        public const string AllTabsGroup = "All tabs";

        /// <summary>
        /// "General" rows first, then "All tabs" (each standard command once, in <see cref="StandardCommands.All"/>
        /// order), then one group per tab that has custom commands, named by the tab title.
        /// </summary>
        public static IReadOnlyList<ShortcutRow> Build(IEnumerable<(string Title, ITabCommands Tab)> tabs)
        {
            ArgumentNullException.ThrowIfNull(tabs);

            List<ShortcutRow> rows = new List<ShortcutRow>
            {
                new ShortcutRow(GeneralGroup, "Ctrl+1..9", "Switch to tab 1-9 (not while a plugin tab has the focus)"),
                new ShortcutRow(GeneralGroup, "F1", "Help")
            };

            foreach (string id in StandardCommands.All)
            {
                rows.Add(new ShortcutRow(AllTabsGroup, StandardCommands.KeyText(StandardCommands.KeyOf(id)), StandardCommands.TextOf(id)));
            }

            foreach ((string title, ITabCommands tab) in tabs)
            {
                foreach (TabCommand command in tab.Commands.Commands)
                {
                    if (command.IsStandard || command.Key == Keys.None)
                    {
                        continue;
                    }

                    rows.Add(new ShortcutRow(title, StandardCommands.KeyText(command.Key), command.Text));
                }
            }

            return rows;
        }

        /// <summary>A tab page title without the "* " that marks unsaved changes.</summary>
        public static string StripUnsavedMarker(string title)
        {
            ArgumentNullException.ThrowIfNull(title);

            return title.StartsWith("* ", StringComparison.Ordinal) ? title.Substring(2) : title;
        }
    }
}
