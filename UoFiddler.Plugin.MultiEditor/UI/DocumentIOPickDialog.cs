/***************************************************************************
 *
 * "THE BEER-WARE LICENSE"
 * As long as you retain this notice you can do whatever you want with
 * this stuff. If we meet some day, and you think this stuff is worth it,
 * you can buy me a beer in return.
 *
 ***************************************************************************/

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Ultima;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Plugin.MultiEditor.UI
{
    /// <summary>
    /// One row of the pick list: a client multi (with id) or one multi inside a container file. The components
    /// can be read on first use, so that listing a client's multis does not parse every one of them.
    /// </summary>
    internal sealed class MultiPickEntry
    {
        private Func<MultiComponentList> _load;
        private MultiComponentList _components;
        private readonly bool _readOnDemand;

        public MultiPickEntry(int? id, string name, string source, MultiComponentList components)
        {
            Id = id;
            Name = name;
            Source = source;
            _components = components ?? MultiComponentList.Empty;
        }

        /// <param name="load">Reads the components when they are first asked for; on the UI thread.</param>
        public MultiPickEntry(int? id, string name, string source, Func<MultiComponentList> load)
        {
            ArgumentNullException.ThrowIfNull(load);

            Id = id;
            Name = name;
            Source = source;
            _load = load;
            _readOnDemand = true;
        }

        public int? Id { get; }

        public string Name { get; }

        public string Source { get; }

        /// <summary>The multi's components; <see cref="MultiComponentList.Empty"/> when it could not be read.</summary>
        public MultiComponentList Components
        {
            get
            {
                if (_components == null)
                {
                    _components = _load() ?? MultiComponentList.Empty;
                    _load = null;
                }

                return _components;
            }
        }

        /// <summary>
        /// False for a multi read on demand whose components could not be read; reads them when not read yet.
        /// Rows given their components up front are always readable.
        /// </summary>
        public bool IsReadable => !_readOnDemand || Components != MultiComponentList.Empty;
    }

    /// <summary>
    /// Lists multis with a filter box and a preview of the highlighted one.
    /// Double-click or Enter accepts.
    /// </summary>
    internal sealed partial class DocumentIOPickDialog : Form
    {
        private readonly List<MultiPickEntry> _entries;
        private readonly List<RadioButton> _sourceButtons = new List<RadioButton>();
        private readonly Func<IWin32Window, List<MultiPickEntry>, string> _saveBlueprintsAction;
        private string _sourceFilter;

        // The list is rebuilt once typing pauses, not on every keystroke.
        private readonly InputDebouncer _filterDebouncer;

        /// <param name="showSource">Shows the File column: which file each multi comes from.</param>
        /// <param name="clientSources">Adds the All / multi.mul / UOP buttons, for the client's multis.</param>
        /// <param name="saveBlueprints">
        /// Adds a "Save as blueprints" button that hands it the selected rows; it returns the text
        /// to show afterwards, or null when nothing was saved. The dialog stays open.
        /// </param>
        public DocumentIOPickDialog(string title, List<MultiPickEntry> entries, bool showSource, bool clientSources,
            Func<IWin32Window, List<MultiPickEntry>, string> saveBlueprints = null)
        {
            _entries = entries;
            _saveBlueprintsAction = saveBlueprints;

            InitializeComponent();
            _filterDebouncer = new InputDebouncer(this, Populate);
            Text = title;
            _saveBlueprints.Visible = saveBlueprints != null;

            // Which file the multis come from, as push buttons: all, multi.mul or the UOP collection.
            // A client without MultiCollection.uop (or without multi.mul) has that button greyed out.
            if (clientSources)
            {
                sourceMul.Enabled = entries.Exists(e => e.Source == "multi.mul");
                sourceUop.Enabled = entries.Exists(e => e.Source == "UOP");
                _sourceButtons.Add(sourceAll);
                _sourceButtons.Add(sourceMul);
                _sourceButtons.Add(sourceUop);
            }
            else
            {
                Controls.Remove(sourceAll);
                Controls.Remove(sourceMul);
                Controls.Remove(sourceUop);
                sourceAll.Dispose();
                sourceMul.Dispose();
                sourceUop.Dispose();
            }

            if (!showSource)
            {
                _list.Columns.Remove(columnHeaderFile);
                columnHeaderName.Width = 260;
            }
            else if (!clientSources)
            {
                // File names are longer than "multi.mul" or "UOP".
                columnHeaderFile.Width = 140;
                columnHeaderName.Width = 210;
                columnHeaderId.Width = 0;
            }

            Populate();
        }

        /// <summary>The accepted rows, in list order; empty when cancelled.</summary>
        public List<MultiPickEntry> SelectedEntries { get; } = new List<MultiPickEntry>();

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _filter.Focus();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _preview.Image?.Dispose();
            _preview.Image = null;
            base.OnFormClosed(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // The keys below act on the list: bring it up to the filter first.
            if (_filter.Focused && (keyData == Keys.Down || keyData == Keys.Up || keyData == Keys.Enter))
            {
                _filterDebouncer.Flush();
            }

            // Arrow keys in the filter box move the list selection, so the list needs no focus.
            if (_filter.Focused && (keyData == Keys.Down || keyData == Keys.Up) && _list.Items.Count > 0)
            {
                int index = _list.SelectedIndices.Count > 0 ? _list.SelectedIndices[0] : -1;
                index = Math.Clamp(index + (keyData == Keys.Down ? 1 : -1), 0, _list.Items.Count - 1);
                _list.Items[index].Selected = true;
                _list.EnsureVisible(index);
                return true;
            }

            if (_filter.Focused && keyData == Keys.Enter)
            {
                Accept();
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void Filter_TextChanged(object sender, EventArgs e)
        {
            _filterDebouncer.Restart();
        }

        private void SourceButton_CheckedChanged(object sender, EventArgs e)
        {
            var button = (RadioButton)sender;
            if (button.Checked)
            {
                _sourceFilter = button.Tag as string;
                Populate();
            }
        }

        private void List_SelectedIndexChanged(object sender, EventArgs e)
        {
            ShowPreview();
        }

        private void List_DoubleClick(object sender, EventArgs e)
        {
            Accept();
        }

        private void List_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                Accept();
            }
        }

        private void Ok_Click(object sender, EventArgs e)
        {
            Accept();
        }

        private void SaveBlueprints_Click(object sender, EventArgs e)
        {
            List<MultiPickEntry> picked = Picked();
            if (picked.Count > 0 && _saveBlueprintsAction(this, picked) is { } done)
            {
                _info.Text = done;
            }
        }

        private void Populate()
        {
            _filterDebouncer.Cancel();
            string text = _filter.Text.Trim();
            int number = 0;
            bool numeric = text.Length > 0 && Utils.ConvertStringToInt(text, out number);
            string source = _sourceFilter;

            _list.BeginUpdate();
            try
            {
                _list.Items.Clear();
                foreach (MultiPickEntry entry in _entries)
                {
                    bool match = text.Length == 0
                        || entry.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
                        || (numeric && entry.Id == number);
                    if (!match || (source != null && entry.Source != source))
                    {
                        continue;
                    }

                    string idText = entry.Id.HasValue ? $"{entry.Id.Value,5} (0x{entry.Id.Value:X})" : string.Empty;
                    var item = new ListViewItem(idText) { Tag = entry };
                    item.SubItems.Add(entry.Name);
                    if (_list.Columns.Count > 2)
                    {
                        item.SubItems.Add(entry.Source ?? string.Empty);
                    }

                    _list.Items.Add(item);
                }
            }
            finally
            {
                _list.EndUpdate();
            }

            if (_list.Items.Count > 0)
            {
                _list.Items[0].Selected = true;
            }
            else
            {
                ShowPreview();
            }
        }

        private void ShowPreview()
        {
            Image old = _preview.Image;
            _preview.Image = null;
            old?.Dispose();

            MultiPickEntry entry = Current();
            _ok.Enabled = _saveBlueprints.Enabled = entry != null;
            if (entry == null)
            {
                _info.Text = string.Empty;
                return;
            }

            MultiComponentList comp = entry.Components;
            if (!entry.IsReadable && _list.SelectedItems.Count == 1)
            {
                // Listed from the client's index, but its items could not be read.
                _ok.Enabled = _saveBlueprints.Enabled = false;
                _info.Text = "This multi could not be read.";
                return;
            }

            _info.Text = _list.SelectedItems.Count > 1
                ? $"{_list.SelectedItems.Count} selected: each opens in its own tab"
                : $"{comp.Width}x{comp.Height}, {comp.SortedTiles.Length} tiles";
            _ok.Text = _list.SelectedItems.Count > 1 ? $"Open {_list.SelectedItems.Count}" : "Open";
            try
            {
                _preview.Image = comp.GetImage();
            }
            catch (Exception)
            {
                // A broken multi must not take the dialog down; the preview just stays empty.
            }
        }

        private MultiPickEntry Current()
        {
            return _list.SelectedItems.Count > 0 ? _list.SelectedItems[0].Tag as MultiPickEntry : null;
        }

        private List<MultiPickEntry> Picked()
        {
            var picked = new List<MultiPickEntry>();
            foreach (ListViewItem item in _list.SelectedItems)
            {
                // A client multi listed from the index may turn out unreadable: it is left out.
                if (item.Tag is MultiPickEntry entry && entry.IsReadable)
                {
                    picked.Add(entry);
                }
            }

            return picked;
        }

        private void Accept()
        {
            List<MultiPickEntry> picked = Picked();
            if (picked.Count == 0)
            {
                return;
            }

            SelectedEntries.Clear();
            SelectedEntries.AddRange(picked);
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
