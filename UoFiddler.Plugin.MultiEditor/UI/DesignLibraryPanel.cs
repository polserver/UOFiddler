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
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Ultima;
using Ultima.Multis;
using UoFiddler.Controls.Classes;
using UoFiddler.Plugin.MultiEditor.Model;
using UoFiddler.Plugin.MultiEditor.Storage;

namespace UoFiddler.Plugin.MultiEditor.UI
{
    /// <summary>
    /// A library of UO Architect designs: every .uoa file (single designs and batches) and design
    /// set (Designs.idx + .bin) under a folder, listed by the category and subsection stored in
    /// them, with a filter and a preview. A design can be opened as a new multi or placed into
    /// the one being edited.
    /// </summary>
    internal sealed partial class DesignLibraryPanel : UserControl
    {
        /// <summary>Designs with more items than this are not drawn as a preview on selection: it would stall the list.</summary>
        private const int _previewLimit = 8000;

        private const int _previewSize = 220;

        private readonly List<UoaDesign> _all = new List<UoaDesign>();
        private readonly List<UoaDesign> _shown = new List<UoaDesign>();

        // The titles of _shown, index for index: worked out once per rebuild.
        private readonly List<string> _shownTitles = new List<string>();
        private bool _loaded;

        // The list is rebuilt once typing in the filter pauses, not on every keystroke.
        private readonly InputDebouncer _filterDebouncer;

        /// <summary>The category and subsection chosen in the tree; null means any.</summary>
        private string _category;
        private string _subsection;

        private readonly UltimaClient _client;
        private readonly EditorSettingsStore _editorSettings;
        private readonly AppPaths _paths;

        /// <summary>The client whose art the previews are drawn with.</summary>
        public UltimaClient Client => _client;

        public DesignLibraryPanel(UltimaClient client, EditorSettingsStore editorSettings, AppPaths paths)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(editorSettings);
            ArgumentNullException.ThrowIfNull(paths);

            _client = client;
            _editorSettings = editorSettings;
            _paths = paths;
            InitializeComponent();
            _filterDebouncer = new InputDebouncer(this, RebuildList);

            Disposed += DesignLibraryPanel_Disposed;
        }

        private void DesignLibraryPanel_Disposed(object sender, EventArgs e)
        {
            // The timer is disposed with the designer's components; the preview image is ours.
            _preview.Image?.Dispose();
        }

        private void ChooseButton_Click(object sender, EventArgs e)
        {
            ChooseFolder();
        }

        private void RefreshButton_Click(object sender, EventArgs e)
        {
            LoadLibrary();
        }

        private void Filter_TextChanged(object sender, EventArgs e)
        {
            _filterDebouncer.Restart();
        }

        private void Tree_AfterSelect(object sender, TreeViewEventArgs e)
        {
            (_category, _subsection) = e.Node?.Tag is ValueTuple<string, string> key ? key : (null, null);
            RebuildList();
        }

        private void List_RetrieveVirtualItem(object sender, RetrieveVirtualItemEventArgs e)
        {
            UoaDesign design = _shown[e.ItemIndex];
            e.Item = new ListViewItem(_shownTitles[e.ItemIndex]);
            e.Item.SubItems.Add($"{design.Width}x{design.Height}");
            e.Item.SubItems.Add(design.ItemCount.ToString("N0"));
        }

        private void List_SelectedIndexChanged(object sender, EventArgs e)
        {
            OnSelectionChanged();
        }

        // Shift ranges in a virtual list.
        private void List_VirtualItemsSelectionRangeChanged(object sender, ListViewVirtualItemsSelectionRangeChangedEventArgs e)
        {
            OnSelectionChanged();
        }

        private void List_DoubleClick(object sender, EventArgs e)
        {
            RaiseOpen();
        }

        private void List_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                RaiseOpen();
                e.Handled = e.SuppressKeyPress = true;
            }
        }

        private void Open_Click(object sender, EventArgs e)
        {
            RaiseOpen();
        }

        private void Place_Click(object sender, EventArgs e)
        {
            if (Selected is { } design)
            {
                PlaceRequested?.Invoke(design);
            }
        }

        /// <summary>Saves the selected designs as blueprints, optionally one group per design category.</summary>
        private void SaveBlueprints_Click(object sender, EventArgs e)
        {
            List<UoaDesign> designs = SelectedDesigns;
            if (designs.Count == 0)
            {
                return;
            }

            var designOf = new Dictionary<BlueprintSource, UoaDesign>();
            var sources = new List<BlueprintSource>();
            UltimaClient client = Client;
            foreach (UoaDesign design in designs)
            {
                var source = new BlueprintSource(DocumentIO.DesignTitle(design), design.ItemCount,
                    () => Blueprints.FromComponents(UoaDesignFile.Load(client, design)));
                sources.Add(source);
                designOf[source] = design;
            }

            if (BlueprintSaveDialog.Run(FindForm(), _paths, _editorSettings, sources, out string showGroup, "One group per design category (designs without one go to the group above)",
                    s => CategoryGroup(designOf[s])) is { } result)
            {
                _info.Text = BlueprintSaveDialog.Describe(result, showGroup);
                BlueprintsSaved?.Invoke(showGroup);
            }
        }

        /// <summary>The group a design goes to by its category: "Category - Subsection", empty without a category.</summary>
        private static string CategoryGroup(UoaDesign design)
        {
            string category = design.Category?.Trim() ?? string.Empty;
            string subsection = design.Subsection?.Trim() ?? string.Empty;
            if (category.Length == 0)
            {
                return subsection;
            }

            return Blueprints.SafeName(subsection.Length == 0 ? category : $"{category} - {subsection}");
        }

        private void PreviewTimer_Tick(object sender, EventArgs e)
        {
            // The top-level form is disabled while a save reads the art on another thread; the timer keeps
            // running and carries on once the form is enabled again.
            if (FindForm() is { Enabled: false })
            {
                return;
            }

            _previewTimer.Stop();
            ShowPreview();
        }

        /// <summary>Open the designs, each as a new multi.</summary>
        public event Action<IReadOnlyList<UoaDesign>> OpenRequested;

        /// <summary>Place the design into the multi being edited.</summary>
        public event Action<UoaDesign> PlaceRequested;

        /// <summary>Designs were saved as blueprints; carries the group to show (null for all).</summary>
        public event Action<string> BlueprintsSaved;

        private List<UoaDesign> SelectedDesigns
        {
            get
            {
                var designs = new List<UoaDesign>();
                foreach (int index in _list.SelectedIndices)
                {
                    if (index < _shown.Count)
                    {
                        designs.Add(_shown[index]);
                    }
                }

                return designs;
            }
        }

        private UoaDesign Selected => _list.SelectedIndices.Count > 0 && _list.SelectedIndices[0] < _shown.Count ? _shown[_list.SelectedIndices[0]] : null;

        /// <summary>A design's tiles for pasting: from the lowest X, Y and Z of its items.</summary>
        public static List<ClipboardTile> ToTiles(MultiComponentList multi)
        {
            var tiles = new List<ClipboardTile>(multi.SortedTiles.Length);
            if (multi.SortedTiles.Length == 0)
            {
                return tiles;
            }

            int minX = multi.SortedTiles.Min(t => t.OffsetX), minY = multi.SortedTiles.Min(t => t.OffsetY), minZ = multi.SortedTiles.Min(t => t.OffsetZ);
            foreach (MultiComponentList.MultiTileEntry tile in multi.SortedTiles)
            {
                tiles.Add(new ClipboardTile(tile.ItemId, tile.OffsetX - minX, tile.OffsetY - minY, tile.OffsetZ - minZ, false, 0));
            }

            return tiles;
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && !_loaded)
            {
                LoadLibrary();
            }
        }

        private void ChooseFolder()
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = "Folder with UO Architect designs (.uoa)",
                UseDescriptionForTitle = true,
                SelectedPath = _editorSettings.Current.DesignLibraryFolder
            };
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            EditorSettings settings = _editorSettings.Current.Clone();
            settings.DesignLibraryFolder = dialog.SelectedPath;
            _editorSettings.Apply(settings);
            LoadLibrary();
        }

        /// <summary>Reads the header of every design under the folder. The items are only read when a design is used.</summary>
        private void LoadLibrary()
        {
            _loaded = true;
            _all.Clear();
            string folder = _editorSettings.Current.DesignLibraryFolder;
            _folderLabel.Text = string.IsNullOrEmpty(folder) ? "no folder chosen" : folder;
            _folderLabel.ToolTipText = folder;

            if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
            {
                Cursor previous = Cursor.Current;
                Cursor.Current = Cursors.WaitCursor;
                try
                {
                    foreach (string pattern in new[] { "*.uoa", "*.idx" })
                    {
                        foreach (string file in Directory.EnumerateFiles(folder, pattern, SearchOption.AllDirectories))
                        {
                            // An .idx counts only with its .bin: other tools use the extension too.
                            if (pattern == "*.idx" && !File.Exists(Path.ChangeExtension(file, ".bin")))
                            {
                                continue;
                            }

                            _all.AddRange(UoaDesignFile.ReadHeaders(file).Where(d => d.ItemCount > 0));
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // What could be read is listed.
                }
                finally
                {
                    Cursor.Current = previous;
                }
            }

            RebuildTree();
            RebuildList();
        }

        private static string CategoryOf(UoaDesign design) => string.IsNullOrWhiteSpace(design.Category) ? "(no category)" : design.Category.Trim();

        private static string SubsectionOf(UoaDesign design) => string.IsNullOrWhiteSpace(design.Subsection) ? "(none)" : design.Subsection.Trim();

        private void RebuildTree()
        {
            _tree.BeginUpdate();
            try
            {
                _tree.Nodes.Clear();
                _category = _subsection = null;
                var root = new TreeNode($"All designs ({_all.Count:N0})") { Tag = ((string)null, (string)null) };
                _tree.Nodes.Add(root);
                foreach (IGrouping<string, UoaDesign> category in _all.GroupBy(CategoryOf).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
                {
                    var node = new TreeNode($"{category.Key} ({category.Count():N0})") { Tag = (category.Key, (string)null) };
                    List<IGrouping<string, UoaDesign>> subsections = category.GroupBy(SubsectionOf).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase).ToList();
                    if (subsections.Count > 1)
                    {
                        foreach (IGrouping<string, UoaDesign> subsection in subsections)
                        {
                            node.Nodes.Add(new TreeNode($"{subsection.Key} ({subsection.Count():N0})") { Tag = (category.Key, subsection.Key) });
                        }
                    }

                    root.Nodes.Add(node);
                }

                root.Expand();
                _tree.SelectedNode = root;
            }
            finally
            {
                _tree.EndUpdate();
            }
        }

        private void RebuildList()
        {
            _filterDebouncer.Cancel();
            string filter = _filter.Text.Trim();
            List<(string Title, UoaDesign Design)> matches = new List<(string Title, UoaDesign Design)>();
            foreach (UoaDesign design in _all)
            {
                if ((_category == null || CategoryOf(design) == _category) &&
                    (_subsection == null || SubsectionOf(design) == _subsection))
                {
                    string title = DocumentIO.DesignTitle(design);
                    if (filter.Length == 0 || title.Contains(filter, StringComparison.OrdinalIgnoreCase))
                    {
                        matches.Add((title, design));
                    }
                }
            }

            matches.Sort((a, b) => string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase));
            _shown.Clear();
            _shownTitles.Clear();
            foreach ((string title, UoaDesign design) in matches)
            {
                _shown.Add(design);
                _shownTitles.Add(title);
            }

            _list.SelectedIndices.Clear();
            _list.VirtualListSize = _shown.Count;
            _list.Invalidate();
            OnSelectionChanged();
        }

        private void OnSelectionChanged()
        {
            UoaDesign design = Selected;
            int count = _list.SelectedIndices.Count;
            _open.Enabled = design != null;
            _open.Text = count > 1 ? $"Open {count} in Tabs" : "Open in a New Tab";

            // Placing is a paste under the cursor: one design at a time.
            _place.Enabled = count == 1;
            _saveBlueprints.Enabled = design != null;
            _saveBlueprints.Text = count > 1 ? $"Save {count} as Blueprints..." : "Save as Blueprint...";
            if (design == null)
            {
                SetPreview(null);
                _info.Text = _all.Count == 0
                    ? "Choose a folder with UO Architect designs (.uoa files)."
                    : $"{_shown.Count:N0} designs";
                return;
            }

            _info.Text = count > 1
                ? $"{count} designs selected: each opens in its own tab"
                : $"{CategoryOf(design)} / {SubsectionOf(design)}\r\n{Path.GetFileName(design.FileName)}";
            _previewTimer.Stop();
            _previewTimer.Start();
        }

        private void ShowPreview()
        {
            UoaDesign design = Selected;
            if (design == null)
            {
                return;
            }

            if (design.ItemCount > _previewLimit)
            {
                SetPreview(null);
                _info.Text = $"{design.ItemCount:N0} items: too large to preview here. Open it to see it.";
                return;
            }

            try
            {
                MultiComponentList multi = UoaDesignFile.Load(Client, design);
                SetPreview(multi == MultiComponentList.Empty ? null : Blueprints.Thumbnail(Client, ToTiles(multi), _previewSize));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                SetPreview(null);
            }
        }

        private void SetPreview(Image image)
        {
            Image old = _preview.Image;
            _preview.Image = image;
            old?.Dispose();
        }

        private void RaiseOpen()
        {
            List<UoaDesign> designs = SelectedDesigns;
            if (designs.Count > 0)
            {
                OpenRequested?.Invoke(designs);
            }
        }
    }
}
