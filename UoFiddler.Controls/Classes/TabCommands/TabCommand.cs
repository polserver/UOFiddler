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
    /// <summary>One command registered in a <see cref="TabCommandTable"/>.</summary>
    public sealed class TabCommand
    {
        public string Id { get; }

        /// <summary>As shown in the shortcuts window.</summary>
        public string Text { get; }

        /// <summary><see cref="Keys.None"/> when the command has no key.</summary>
        public Keys Key { get; }

        public TabCommandScope Scope { get; }

        public Action Execute { get; }

        /// <summary>Null means always enabled.</summary>
        public Func<bool> CanExecute { get; }

        public IReadOnlyList<ToolStripItem> Items { get; }

        public bool IsStandard { get; }

        internal TabCommand(string id, string text, Keys key, TabCommandScope scope, Action execute, Func<bool> canExecute, IReadOnlyList<ToolStripItem> items, bool isStandard)
        {
            Id = id;
            Text = text;
            Key = key;
            Scope = scope;
            Execute = execute;
            CanExecute = canExecute;
            Items = items;
            IsStandard = isStandard;
        }
    }
}
