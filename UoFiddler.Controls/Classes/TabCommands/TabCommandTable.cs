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

namespace UoFiddler.Controls.Classes.TabCommands
{
    /// <summary>
    /// A tab's commands: their keys, key text on the designer-made items, and routing of key presses.
    /// Handles no Click events; the designer's handlers stay.
    /// </summary>
    public sealed class TabCommandTable
    {
        private readonly Func<bool> _entryListFocused;
        private readonly List<TabCommand> _commands = new List<TabCommand>();
        private readonly Dictionary<Keys, TabCommand> _byKey = new Dictionary<Keys, TabCommand>();

        public TabCommandTable(Func<bool> entryListFocused)
        {
            _entryListFocused = entryListFocused ?? throw new ArgumentNullException(nameof(entryListFocused));
        }

        public IReadOnlyList<TabCommand> Commands => _commands;

        /// <summary>Adds a standard command: key, scope and text come from <see cref="StandardCommands"/>.</summary>
        public TabCommand Add(string standardId, Action execute, Func<bool> canExecute = null, params ToolStripItem[] items)
        {
            return Register(new TabCommand(
                standardId,
                StandardCommands.TextOf(standardId),
                StandardCommands.KeyOf(standardId),
                StandardCommands.ScopeOf(standardId),
                execute,
                canExecute,
                items ?? Array.Empty<ToolStripItem>(),
                true));
        }

        /// <summary>Adds a tab-specific command.</summary>
        public TabCommand AddCustom(string id, string text, Keys key, TabCommandScope scope, Action execute, Func<bool> canExecute = null, params ToolStripItem[] items)
        {
            return Register(new TabCommand(id, text, key, scope, execute, canExecute, items ?? Array.Empty<ToolStripItem>(), false));
        }

        /// <summary>Runs the command bound to the key; false when there is none, it is out of scope or disabled, so the key falls through.</summary>
        public bool TryRun(Keys keyData)
        {
            if (!_byKey.TryGetValue(keyData, out TabCommand command))
            {
                return false;
            }

            if (command.Scope == TabCommandScope.EntryList && !_entryListFocused())
            {
                return false;
            }

            if (command.CanExecute != null && !command.CanExecute())
            {
                return false;
            }

            command.Execute();
            return true;
        }

        private TabCommand Register(TabCommand command)
        {
            if (command.Key != Keys.None && _byKey.TryGetValue(command.Key, out TabCommand taken))
            {
                throw new InvalidOperationException($"Key {StandardCommands.KeyText(command.Key)} is already used by '{taken.Id}'.");
            }

            string keyText = StandardCommands.KeyText(command.Key);
            if (keyText.Length > 0)
            {
                foreach (ToolStripItem item in command.Items)
                {
                    if (item is ToolStripMenuItem menuItem)
                    {
                        menuItem.ShortcutKeyDisplayString = keyText;
                    }
                    else
                    {
                        item.ToolTipText = string.IsNullOrEmpty(item.ToolTipText) ? keyText : $"{item.ToolTipText} ({keyText})";
                    }
                }
            }

            _commands.Add(command);
            if (command.Key != Keys.None)
            {
                _byKey[command.Key] = command;
            }

            return command;
        }
    }
}
