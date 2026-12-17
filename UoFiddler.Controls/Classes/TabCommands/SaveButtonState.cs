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
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace UoFiddler.Controls.Classes.TabCommands
{
    /// <summary>
    /// Binds a designer-made Save item to the unsaved-changes flags of a <see cref="FileChangeTracker"/>.
    /// </summary>
    public static class SaveButtonState
    {
        /// <summary>
        /// Keeps <paramref name="saveItem"/> reading "Save" or "Save *", bold while any of <paramref name="keys"/>
        /// is changed. Disposing the result unsubscribes and restores the item.
        /// </summary>
        public static IDisposable Bind(ToolStripItem saveItem, FileChangeTracker changes, params string[] keys)
        {
            ArgumentNullException.ThrowIfNull(saveItem);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(keys);

            return new Binding(saveItem, changes, keys);
        }

        private sealed class Binding : IDisposable
        {
            private readonly ToolStripItem _item;
            private readonly FileChangeTracker _changes;
            private readonly string[] _keys;
            private readonly Font _normalFont;
            private readonly Font _boldFont;
            private bool _disposed;

            public Binding(ToolStripItem item, FileChangeTracker changes, string[] keys)
            {
                _item = item;
                _changes = changes;
                _keys = keys;
                _normalFont = item.Font;
                _boldFont = new Font(_normalFont, FontStyle.Bold);

                _changes.Changed += OnChanged;
                Refresh();
            }

            public void Dispose()
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                _changes.Changed -= OnChanged;
                _item.Text = "Save";
                _item.Font = _normalFont;
                _boldFont.Dispose();
            }

            private void OnChanged(object sender, FileChangedEventArgs e)
            {
                if (_keys.Contains(e.Key))
                {
                    Refresh();
                }
            }

            private void Refresh()
            {
                bool changed = _keys.Any(_changes.IsChanged);
                _item.Text = changed ? "Save *" : "Save";
                _item.Font = changed ? _boldFont : _normalFont;
            }
        }
    }
}
