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
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Ultima;
using Ultima.Uop;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Controls.Forms;
using UoFiddler.Controls.Helpers;
using UoFiddler.Controls.Plugin;
using UoFiddler.Controls.UserControls.TileView;

namespace UoFiddler.Controls.UserControls
{
    public partial class ItemsControl : UserControl, ITabCommands
    {
        // The key UiMemory remembers this tab's export format under.
        private const string _exportFormatKey = "Items";

        private readonly UltimaClient _client;
        private readonly AppPaths _paths;
        private readonly AppSettings _appSettings;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly ClientFileSaveCommand _saveCommand;
        private readonly BulkExportRunner _exportRunner = new BulkExportRunner();

        // Tells the save command the preload reads the art; held from its start to its completed event.
        private IDisposable _preloadRead;
        private int _preloadTotal;
        private readonly AppEvents _events;
        private readonly TabNavigator _navigator;
        private readonly PluginMenus _pluginMenus;
        private readonly UiMemory _uiMemory;
        private readonly TabStatusLine _status;
        private readonly SaveButtonState.Binding _saveButtonState;

        /// <summary>
        /// The client this control reads from.
        /// </summary>
        public UltimaClient Client => _client;

        public TabCommandTable Commands { get; }

        public bool SavesFiles => true;

        public ItemsControl(UltimaClient client, AppPaths paths, AppSettings appSettings, ProfileSettings settings,
            FileChangeTracker changes, AppEvents events, PluginMenus pluginMenus,
            TabNavigator navigator, ClientFileSaveCommand saveCommand, UiMemory uiMemory)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(paths);
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);
            ArgumentNullException.ThrowIfNull(navigator);
            ArgumentNullException.ThrowIfNull(pluginMenus);
            ArgumentNullException.ThrowIfNull(saveCommand);
            ArgumentNullException.ThrowIfNull(uiMemory);

            _client = client;
            _paths = paths;
            _appSettings = appSettings;
            _settings = settings;
            _changes = changes;
            _events = events;
            _navigator = navigator;
            _pluginMenus = pluginMenus;
            _saveCommand = saveCommand;
            _uiMemory = uiMemory;
            InitializeComponent();

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            DetailTextBox.AddBasicContextMenu();

            _nameSearchDebouncer = new InputDebouncer(this, OnNameSearchDebounced);
            searchByNameToolStripTextBox.TextChanged += SearchByNameToolStripTextBox_TextChanged;

            _reload = new DeferredReload(this, Reload);

            _status = new TabStatusLine(StatusStrip, MessageLabel, ProgressBar);
            _saveButtonState = SaveButtonState.Bind(saveToolStripButton, _changes, FileChangeTracker.Art);
            Disposed += (_, _) => _saveButtonState.Dispose();

            Commands = new TabCommandTable(() => ItemsTileView.Focused);
            Commands.Add(StandardCommands.Save, () => OnClickSave(this, EventArgs.Empty), CanSave, saveToolStripButton);
            Commands.Add(StandardCommands.FindName, () => FocusSearchBox(searchByNameToolStripTextBox), null, searchByNameToolStripTextBox);
            Commands.Add(StandardCommands.GoToIndex, () => FocusSearchBox(searchByIdToolStripTextBox), null, searchByIdToolStripTextBox);
            Commands.Add(StandardCommands.FindNext, () => FindNextName(true), HasNameSearchText, searchByNameToolStripButton);
            Commands.Add(StandardCommands.FindPrevious, () => FindNextName(false), HasNameSearchText);
            Commands.Add(StandardCommands.Export, () => ExportSelected(Utils.GetImageFormatFor(_uiMemory.GetExportFormat(_exportFormatKey))),
                HasValidSelection, extractToolStripMenuItem);
            Commands.Add(StandardCommands.Remove, () => OnClickRemove(this, EventArgs.Empty), HasValidSelection, removeToolStripMenuItem);
            // The detail picture's Copy/Paste items are left out: the picture never takes focus, so the keys cannot act there.
            Commands.Add(StandardCommands.Copy, () => OnClickCopyImage(this, EventArgs.Empty),
                () => SelectedGraphicId >= 0 && Client.Art.IsValidStatic(SelectedGraphicId), copyImageToolStripMenuItem);
            Commands.Add(StandardCommands.Paste, () => OnClickPasteImage(this, EventArgs.Empty),
                () => ItemsTileView.SelectedIndices.Count > 0 || SelectedGraphicId >= 0, pasteImageToolStripMenuItem);
            Commands.Add(StandardCommands.PrimaryAction, OpenItemDetail, () => ItemsTileView.SelectedIndices.Count > 0);
        }

        private static readonly Regex _hexIndexRegex = new(@"0[xX][0-9a-fA-F]+", RegexOptions.Compiled);

        // A reload after the client files changed, held while the tab is hidden.
        private readonly DeferredReload _reload;

        private List<int> _itemList = new List<int>();
        private bool _showFreeSlots;
        private string _nameFilter = string.Empty;
        private readonly InputDebouncer _nameSearchDebouncer;

        private int _selectedGraphicId = -1;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int SelectedGraphicId
        {
            get => _selectedGraphicId;
            set
            {
                _selectedGraphicId = value < 0 ? 0 : value;
                ItemsTileView.FocusIndex = _itemList.Count == 0 ? -1 : _itemList.IndexOf(_selectedGraphicId);

                _status.ClearMessage();

                UpdateToolStripLabels(_selectedGraphicId);
                UpdateDetail(_selectedGraphicId);
            }
        }

        /// <summary>
        /// Ids shown in the tile view, in view order (narrowed by the name filter when it is on).
        /// </summary>
        public IReadOnlyList<int> ItemList { get => _itemList.AsReadOnly(); }

        /// <summary>
        /// Every valid static id, whatever the tile view shows.
        /// </summary>
        public List<int> GetAllItemIds()
        {
            bool[] validStatics = Client.Art.GetValidStatics();
            List<int> ids = new List<int>(validStatics.Length);
            for (int i = 0; i < validStatics.Length; ++i)
            {
                if (validStatics[i])
                {
                    ids.Add(i);
                }
            }

            return ids;
        }

        /// <summary>
        /// This control's tile view.
        /// </summary>
        internal TileViewControl ItemsTileViewControl => ItemsTileView;
        public bool IsLoaded { get; private set; }

        /// <summary>
        /// Loaded and not waiting for a reload: the list matches the client files.
        /// </summary>
        private bool IsCurrent => IsLoaded && !_reload.IsPending;

        /// <summary>
        /// Runs a reload held while the tab was hidden, so a caller from outside the tab reads current data.
        /// </summary>
        public void FlushPendingReload()
        {
            _reload.Flush();
        }

        /// <summary>
        /// Updates if TileSize is changed
        /// </summary>
        public void UpdateTileView()
        {
            var newSize = new Size(_settings.ArtItemSizeWidth, _settings.ArtItemSizeHeight);

            ItemsTileView.TileBorderColor = _settings.RemoveTileBorder
                ? Color.Transparent
                : Color.Gray;

            var sameBackColor = ItemsTileView.BackColor == _settings.PreviewBackgroundColor;
            ItemsTileView.BackColor = _settings.PreviewBackgroundColor;

            var sameTileSize = ItemsTileView.TileSize == newSize;
            var sameFocusColor = ItemsTileView.TileFocusColor == _settings.TileFocusColor;
            var sameSelectionColor = ItemsTileView.TileHighlightColor == _settings.TileSelectionColor;
            if (sameTileSize && sameFocusColor && sameSelectionColor && sameBackColor)
            {
                return;
            }

            ItemsTileView.TileFocusColor = _settings.TileFocusColor;
            ItemsTileView.TileHighlightColor = _settings.TileSelectionColor;

            ItemsTileView.TileSize = newSize;
            ItemsTileView.Invalidate();

            if (_selectedGraphicId != -1)
            {
                UpdateDetail(_selectedGraphicId);
            }
        }

        /// <summary>
        /// Searches graphic number and selects it
        /// </summary>
        /// <param name="graphic"></param>
        /// <returns></returns>
        internal bool SearchGraphic(int graphic)
        {
            if (!IsLoaded)
            {
                OnLoad(this, EventArgs.Empty);
            }

            _reload.Flush();

            ClearNameFilterFor(graphic);

            if (_itemList.TrueForAll(t => t != graphic))
            {
                return false;
            }

            TabPageNavigator.ActivateOwningTabPage(this);

            if (IsHandleCreated)
            {
                BeginInvoke(new Action(() =>
                {
                    // we have to invalidate focus so it will scroll to item
                    ItemsTileView.FocusIndex = -1;
                    SelectedGraphicId = graphic;
                }));
            }
            else
            {
                ItemsTileView.FocusIndex = -1;
                SelectedGraphicId = graphic;
            }

            return true;
        }

        /// <summary>
        /// Searches for name and selects
        /// </summary>
        /// <param name="name"></param>
        /// <param name="next">starting from current selected</param>
        /// <returns></returns>
        private bool SearchName(string name, bool next)
        {
            // Find next starts after the selection and wraps; a typed search starts at the first item.
            int start = next && _selectedGraphicId >= 0 ? _itemList.IndexOf(_selectedGraphicId) : -1;

            var searchMethod = SearchHelper.GetSearchMethod();

            for (int step = 0; step < _itemList.Count; ++step)
            {
                int i = SearchHelper.WrapPosition(start, step, _itemList.Count, true);
                var searchResult = searchMethod(name, Client.TileData.ItemTable[_itemList[i]].Name);
                if (searchResult.HasErrors)
                {
                    break;
                }

                if (!searchResult.EntryFound)
                {
                    continue;
                }

                // we have to invalidate focus so it will scroll to item
                ItemsTileView.FocusIndex = -1;
                SelectedGraphicId = _itemList[i];

                return true;
            }

            return false;
        }

        public void OnLoad(object sender, EventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            if (IsLoaded && (!(e is MyEventArgs args) || args.Type != MyEventArgs.Types.ForceReload))
            {
                return;
            }

            using (new WaitCursorScope(this))
            {
                _changes.SetLoaded(FileChangeTracker.TileData, true);
                _changes.SetLoaded(FileChangeTracker.Art, true);
                _changes.SetLoaded(FileChangeTracker.AnimData, true);
                _changes.SetLoaded(FileChangeTracker.Hues, true);

                if (!IsLoaded) // only once
                {
                    _pluginMenus.RaiseModifyItemsContextMenu(TileViewContextMenuStrip);
                }

                UpdateTileView();

                _showFreeSlots = false;
                showFreeSlotsToolStripMenuItem.Checked = false;

                RebuildItemList();

                if (!IsLoaded)
                {
                    _events.FilePathChanged += OnFilePathChangeEvent;
                    _events.ItemChanged += OnItemChangeEvent;
                    _events.TileDataChanged += OnTileDataChangeEvent;
                    _events.PreviewBackgroundColorChanged += OnPreviewBackgroundColorChanged;
                }

                IsLoaded = true;
            }
        }

        /// <summary>
        /// ReLoads if loaded
        /// </summary>
        private void Reload()
        {
            if (IsLoaded)
            {
                OnLoad(this, new MyEventArgs(MyEventArgs.Types.ForceReload));
            }
        }

        private void OnFilePathChangeEvent()
        {
            _reload.Request();
        }

        private void OnPreviewBackgroundColorChanged()
        {
            ItemsTileView.BackColor = _settings.PreviewBackgroundColor;
            ItemsTileView.Invalidate();
            if (_selectedGraphicId != -1)
            {
                UpdateDetail(_selectedGraphicId);
            }
        }

        private void OnTileDataChangeEvent(object sender, int id)
        {
            // A pending reload rebuilds the list and the selection's details from the files anyway.
            if (!IsCurrent)
            {
                return;
            }

            if (ReferenceEquals(sender, this))
            {
                return;
            }

            if (id < 0x4000)
            {
                return;
            }

            id -= 0x4000;

            // A renamed item may enter or leave the filtered list
            if (_nameFilter.Length > 0 && (_itemList.BinarySearch(id) >= 0) != BelongsInList(id))
            {
                RebuildItemList();
                return;
            }

            if (_selectedGraphicId != id)
            {
                return;
            }

            UpdateToolStripLabels(id);
            UpdateDetail(id);
        }

        private void OnItemChangeEvent(object sender, int index)
        {
            if (!IsCurrent)
            {
                return;
            }

            if (ReferenceEquals(sender, this))
            {
                return;
            }

            if (Client.Art.IsValidStatic(index))
            {
                InsertIntoList(index);
            }
            else
            {
                if (_showFreeSlots)
                {
                    return;
                }

                _itemList.Remove(index);
            }

            ItemsTileView.VirtualListSize = _itemList.Count;
            ItemsTileView.Invalidate();
        }

        private void ChangeBackgroundColorToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (colorDialog.ShowDialog() != DialogResult.OK)
            {
                return;
            }

            _settings.PreviewBackgroundColor = colorDialog.Color;
            _events.RaisePreviewBackgroundColorChanged();
        }

        /// <summary>
        /// The detail picture box's own bitmap, reused while the box keeps its size; the caller redraws all of it.
        /// </summary>
        private Bitmap GetDetailBuffer()
        {
            Size size = DetailPictureBox.Size;
            if (DetailPictureBox.Image is Bitmap current && current.Size == size)
            {
                return current;
            }

            Bitmap buffer = new Bitmap(size.Width, size.Height);
            DetailPictureBox.Image?.Dispose();
            DetailPictureBox.Image = buffer;
            return buffer;
        }

        private void UpdateDetail(int graphic)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            if (!IsCurrent)
            {
                return;
            }

            if (_scrolling)
            {
                return;
            }

            ItemData item = Client.TileData.ItemTable[graphic];
            Bitmap bit = Client.Art.GetStatic(graphic);

            int xMin = 0;
            int xMax = 0;
            int yMin = 0;
            int yMax = 0;

            const int defaultSplitterDistance = 180;
            if (bit == null)
            {
                splitContainer2.SplitterDistance = defaultSplitterDistance;
                Bitmap detail = GetDetailBuffer();
                using (Graphics newGraph = Graphics.FromImage(detail))
                {
                    newGraph.Clear(_settings.PreviewBackgroundColor);
                }

                DetailPictureBox.Invalidate();
            }
            else
            {
                var distance = bit.Size.Height + 10;
                splitContainer2.SplitterDistance = distance < defaultSplitterDistance ? defaultSplitterDistance : distance;

                Bitmap detail = GetDetailBuffer();
                using (Graphics newGraph = Graphics.FromImage(detail))
                {
                    newGraph.Clear(_settings.PreviewBackgroundColor);
                    newGraph.DrawImage(bit, (DetailPictureBox.Size.Width - bit.Width) / 2, 5);
                }

                DetailPictureBox.Invalidate();

                ArtCodec.Measure(bit, out xMin, out yMin, out xMax, out yMax);
            }

            var sb = new StringBuilder();
            sb.AppendLine($"Name: {item.Name}");
            sb.AppendLine($"Graphic: 0x{graphic:X4}");
            sb.AppendLine($"Height/Capacity: {item.Height}");
            sb.AppendLine($"Weight: {item.Weight}");
            sb.AppendLine($"Animation: {item.Animation}");
            sb.AppendLine($"Quality/Layer/Light: {item.Quality}");
            sb.AppendLine($"Quantity: {item.Quantity}");
            sb.AppendLine($"Hue: {item.Hue}");
            sb.AppendLine($"StackingOffset/Unk4: {item.StackingOffset}");
            sb.AppendLine($"Flags: {item.Flags}");
            sb.AppendLine($"Graphic pixel size width, height: {bit?.Width ?? 0} {bit?.Height ?? 0} ");
            sb.AppendLine($"Graphic pixel offset xMin, yMin, xMax, yMax: {xMin} {yMin} {xMax} {yMax}");

            if ((item.Flags & TileFlag.Animation) != 0)
            {
                AnimdataEntry info = Client.Animdata.GetAnimData(graphic);
                if (info != null)
                {
                    sb.AppendLine($"Animation FrameCount: {info.FrameCount} Interval: {info.FrameInterval}");
                }
            }

            DetailTextBox.Clear();
            DetailTextBox.AppendText(sb.ToString());
        }

        private void ChangeBackgroundColorToolStripMenuItemDetail_Click(object sender, EventArgs e)
        {
            if (colorDialog.ShowDialog() != DialogResult.OK)
            {
                return;
            }

            _settings.PreviewBackgroundColor = colorDialog.Color;
            _events.RaisePreviewBackgroundColorChanged();
        }

        private bool _scrolling;

        private void OnClickFindFree(object sender, EventArgs e)
        {
            if (_showFreeSlots)
            {
                int i = _selectedGraphicId > -1 ? _itemList.IndexOf(_selectedGraphicId) + 1 : 0;
                for (; i < _itemList.Count; ++i)
                {
                    if (Client.Art.IsValidStatic(_itemList[i]))
                    {
                        continue;
                    }

                    SelectedGraphicId = _itemList[i];
                    ItemsTileView.Invalidate();
                    break;
                }
            }
            else
            {
                // Selects the first listed item after the next free slot; checking the art itself
                // rather than gaps in the list, which the name filter also leaves
                int maxId = Client.Art.GetMaxItemId();
                for (int id = _selectedGraphicId + 1; id <= maxId; ++id)
                {
                    if (Client.Art.IsValidStatic(id))
                    {
                        continue;
                    }

                    int position = ~_itemList.BinarySearch(id);
                    if (position >= 0 && position < _itemList.Count)
                    {
                        SelectedGraphicId = _itemList[position];
                        ItemsTileView.Invalidate();
                    }

                    break;
                }
            }
        }

        private void OnClickCopyImage(object sender, EventArgs e)
        {
            // The clipboard holds one image, so a multi selection copies the focused tile.
            int id = SelectedGraphicId;
            if (id < 0 || !Client.Art.IsValidStatic(id))
            {
                return;
            }

            if (!ImageClipboard.TryCopy(Client.Art.GetStatic(id), out string error))
            {
                MessageBox.Show(error, "Copy Image", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OnClickPasteImage(object sender, EventArgs e)
        {
            var ids = GetSelectedGraphicIds();
            if (ids.Count == 0)
            {
                if (SelectedGraphicId < 0)
                {
                    return;
                }

                ids.Add(SelectedGraphicId);
            }

            using Bitmap pasted = ImageClipboard.TryPaste(out string error);
            if (pasted == null)
            {
                MessageBox.Show(error, "Paste Image", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (ids.Count > 1)
            {
                DialogResult confirm = MessageBox.Show(
                    $"Paste this {pasted.Width}x{pasted.Height} image into {ids.Count} selected items?",
                    "Paste Image", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2);

                if (confirm != DialogResult.Yes)
                {
                    return;
                }
            }

            Bitmap converted = Utils.ToUoBitmap(pasted);

            if (!ArtCodec.ValidateStaticSize(converted, out int estimatedSize))
            {
                converted.Dispose();

                MessageBox.Show(
                    $"Image is too large for MUL format!\n\n" +
                    $"Image dimensions: {pasted.Width}x{pasted.Height}\n" +
                    $"Encoded size: {estimatedSize:N0} ushorts\n" +
                    $"Maximum allowed: 65,535 ushorts\n\n" +
                    "Try a smaller image or one with more transparent pixels.",
                    "Image Too Large", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            foreach (int id in ids)
            {
                // Each slot needs its own bitmap: the SDK keeps the instance it is handed.
                Client.Art.ReplaceStatic(id, ids.Count == 1 ? converted : (Bitmap)converted.Clone());
                _events.RaiseItemChanged(this, id);
            }

            if (ids.Count > 1)
            {
                converted.Dispose();
            }

            ItemsTileView.Invalidate();

            if (SelectedGraphicId >= 0)
            {
                UpdateToolStripLabels(SelectedGraphicId);
                UpdateDetail(SelectedGraphicId);
            }

            _changes.SetChanged(FileChangeTracker.Art, true);
        }

        private void OnClickReplace(object sender, EventArgs e)
        {
            if (ItemsTileView.SelectedIndices.Count > 1)
            {
                ReplaceMultipleSelected();
                return;
            }

            if (_selectedGraphicId < 0)
            {
                return;
            }

            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Multiselect = false;
                dialog.Title = "Choose image file to replace";
                dialog.CheckFileExists = true;
                dialog.Filter = "Image files (*.tif;*.tiff;*.bmp;*.png)|*.tif;*.tiff;*.bmp;*.png";
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                using (var bmpTemp = new Bitmap(dialog.FileName))
                {
                    Bitmap bitmap = new Bitmap(bmpTemp);

                    if (dialog.FileName.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase))
                    {
                        bitmap = Utils.ConvertBmpAndDispose(bitmap);
                    }

                    // Validate image size before replacing
                    if (!ArtCodec.ValidateStaticSize(bitmap, out int estimatedSize))
                    {
                        MessageBox.Show(
                            $"Image is too large for MUL format!\n\n" +
                            $"Image dimensions: {bitmap.Width}x{bitmap.Height}\n" +
                            $"Encoded size: {estimatedSize:N0} ushorts\n" +
                            $"Maximum allowed: 65,535 ushorts\n\n" +
                            $"The static art format encodes opaque pixel runs only; cost per row is\n" +
                            $"2 ushorts per run + 1 ushort per opaque pixel + 2 end markers.\n" +
                            $"Reduce the image size or the amount of opaque content.",
                            "Image Too Large",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                        return;
                    }

                    Client.Art.ReplaceStatic(_selectedGraphicId, bitmap);

                    _events.RaiseItemChanged(this, _selectedGraphicId);

                    ItemsTileView.Invalidate();
                    UpdateToolStripLabels(_selectedGraphicId);
                    UpdateDetail(_selectedGraphicId);

                    _changes.SetChanged(FileChangeTracker.Art, true);
                }
            }
        }

        private void ReplaceMultipleSelected()
        {
            var ids = GetSelectedGraphicIds();
            if (ids.Count == 0)
            {
                return;
            }

            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Multiselect = true;
                dialog.Title = $"Choose {ids.Count} image files to replace selected items";
                dialog.CheckFileExists = true;
                dialog.Filter = "Image files (*.tif;*.tiff;*.bmp;*.png)|*.tif;*.tiff;*.bmp;*.png";

                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                var files = dialog.FileNames.OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase).ToArray();

                if (files.Length != ids.Count)
                {
                    MessageBox.Show(
                        $"Selected {ids.Count} items but chose {files.Length} images.\n\nNo changes made.",
                        "Selection Mismatch",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }

                // Load and validate all images first; abort the whole batch on any failure so no partial writes happen.
                var bitmaps = new List<Bitmap>(ids.Count);
                try
                {
                    for (int i = 0; i < ids.Count; ++i)
                    {
                        using (var bmpTemp = new Bitmap(files[i]))
                        {
                            Bitmap bitmap = new Bitmap(bmpTemp);

                            if (files[i].EndsWith(".bmp", StringComparison.OrdinalIgnoreCase))
                            {
                                bitmap = Utils.ConvertBmpAndDispose(bitmap);
                            }

                            if (!ArtCodec.ValidateStaticSize(bitmap, out int estimatedSize))
                            {
                                bitmap.Dispose();
                                MessageBox.Show(
                                    $"Image is too large for MUL format!\n\n" +
                                    $"File: {Path.GetFileName(files[i])}\n" +
                                    $"Encoded size: {estimatedSize:N0} ushorts\n" +
                                    $"Maximum allowed: 65,535 ushorts\n\n" +
                                    $"No changes made.",
                                    "Image Too Large",
                                    MessageBoxButtons.OK,
                                    MessageBoxIcon.Warning);
                                return;
                            }

                            bitmaps.Add(bitmap);
                        }
                    }
                }
                catch
                {
                    foreach (var bmp in bitmaps)
                    {
                        bmp.Dispose();
                    }
                    throw;
                }

                for (int i = 0; i < ids.Count; ++i)
                {
                    Client.Art.ReplaceStatic(ids[i], bitmaps[i]);
                    _events.RaiseItemChanged(this, ids[i]);
                }

                ItemsTileView.Invalidate();
                UpdateToolStripLabels(_selectedGraphicId);
                UpdateDetail(_selectedGraphicId);

                _changes.SetChanged(FileChangeTracker.Art, true);
            }
        }

        private void OnClickRemove(object sender, EventArgs e)
        {
            var ids = GetSelectedGraphicIds().Where(Client.Art.IsValidStatic).ToList();
            if (ids.Count == 0)
            {
                return;
            }

            string prompt = ids.Count == 1
                ? $"Are you sure to remove 0x{ids[0]:X}"
                : $"Are you sure to remove {ids.Count} items?";

            DialogResult result = MessageBox.Show(prompt, "Save",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (result != DialogResult.Yes)
            {
                return;
            }

            foreach (int id in ids)
            {
                Client.Art.RemoveStatic(id);
                _events.RaiseItemChanged(this, id);

                if (!_showFreeSlots)
                {
                    _itemList.Remove(id);
                }
            }

            ItemsTileView.SelectedIndices.Clear();

            if (!_showFreeSlots)
            {
                ItemsTileView.VirtualListSize = _itemList.Count;
                int moveToId = ids[0] - 1;
                SelectedGraphicId = moveToId <= 0 ? 0 : moveToId; // TODO: get last index visible instead just curr -1
            }
            ItemsTileView.Invalidate();

            _changes.SetChanged(FileChangeTracker.Art, true);
        }

        private void OnTextChangedInsert(object sender, EventArgs e)
        {
            Color invalidColor = _appSettings.DarkMode ? Color.OrangeRed : Color.Red;
            if (Utils.ConvertStringToInt(InsertText.Text, out int index, 0, Client.Art.GetMaxItemId()))
            {
                InsertText.ForeColor = Client.Art.IsValidStatic(index) ? invalidColor : SystemColors.ControlText;
            }
            else
            {
                InsertText.ForeColor = invalidColor;
            }
        }

        private void OnKeyDownInsertText(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            if (!Utils.ConvertStringToInt(InsertText.Text, out int index, 0, Client.Art.GetMaxItemId()))
            {
                return;
            }

            if (Client.Art.IsValidStatic(index))
            {
                return;
            }

            TileViewContextMenuStrip.Close();

            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Multiselect = false;
                dialog.Title = $"Choose images to replace starting at 0x{index:X}";
                dialog.CheckFileExists = true;
                dialog.Filter = "Image files (*.tif;*.tiff;*.bmp;*.png)|*.tif;*.tiff;*.bmp;*.png";

                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                try
                {
                    AddSingleItem(dialog.FileName, index);
                }
                catch (ArgumentException ex)
                {
                    MessageBox.Show($"{Path.GetFileName(dialog.FileName)}: {ex.Message}\n\nNo changes made.", "Insert", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private void UpdateToolStripLabels(int graphic)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            if (!IsCurrent)
            {
                return;
            }

            if (_scrolling)
            {
                return;
            }

            GraphicLabel.Text = $"Graphic: {TabStatusLine.FormatId(graphic)}";
            NameLabel.Text = !Client.Art.IsValidStatic(graphic) ? "Name: FREE" : $"Name: {Client.TileData.ItemTable[graphic].Name}";
        }

        // During a preload Save still runs: the save command refuses it with its own message.
        private bool CanSave()
        {
            return IsLoaded;
        }

        private async void OnClickSave(object sender, EventArgs e)
        {
            // Nothing unsaved: nothing is written.
            if (_saveButtonState.SkipUnchanged(_status))
            {
                return;
            }

            DialogResult result = MessageBox.Show("Are you sure? Will take a while", "Save", MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);

            if (result != DialogResult.Yes)
            {
                return;
            }

            await _saveCommand.RunAsync(this, FileType.ArtLegacyMul, (path, progress) => Client.Art.Save(path, progress), FileChangeTracker.Art,
                createProgress: () => new ProgressBarDialog(Client.Art.GetIdxLength(), "Save"));
        }

        private void OnClickShowFreeSlots(object sender, EventArgs e)
        {
            _showFreeSlots = !_showFreeSlots;
            RebuildItemList();
        }

        /// <summary>
        /// Rebuilds the id list from the valid statics, plus free slots and the name filter when they are on.
        /// </summary>
        private void RebuildItemList()
        {
            var prevSelected = SelectedGraphicId;

            // Art validity for every id in one pass; free slots list every id
            bool[] validStatics = _showFreeSlots ? null : Client.Art.GetValidStatics();
            int staticLength = Client.Art.GetMaxItemId();
            var list = new List<int>(staticLength + 1);
            for (int i = 0; i <= staticLength; ++i)
            {
                if (MatchesNameFilter(i) && (validStatics == null || validStatics[i]))
                {
                    list.Add(i);
                }
            }

            _itemList = list;
            ItemsTileView.VirtualListSize = _itemList.Count;

            if (_itemList.Count == 0)
            {
                // Nothing matches the name filter: don't leave a hidden item selected
                ClearSelection();
            }
            else if (prevSelected >= 0)
            {
                // we have to invalidate focus so it will scroll to item
                ItemsTileView.FocusIndex = -1;
                SelectedGraphicId = _itemList.BinarySearch(prevSelected) >= 0 ? prevSelected : _itemList[0];
            }

            ItemsTileView.Invalidate();
        }

        /// <summary>
        /// Whether <paramref name="id"/> is shown: a valid static (or any id with free slots on) whose name
        /// matches the name filter when it is on.
        /// </summary>
        private bool BelongsInList(int id)
        {
            // The name check runs first: it is a string compare, while the art check seeks the index
            return MatchesNameFilter(id) && (_showFreeSlots || Client.Art.IsValidStatic(id));
        }

        /// <summary>
        /// Whether <paramref name="id"/>'s tiledata name matches the name filter; true when the filter is off.
        /// </summary>
        private bool MatchesNameFilter(int id)
        {
            if (_nameFilter.Length == 0)
            {
                return true;
            }

            ItemData[] table = Client.TileData.ItemTable;
            return id < table.Length && SearchHelper.NameMatches(table[id].Name, _nameFilter);
        }

        /// <summary>
        /// Inserts <paramref name="id"/> into the sorted list unless it is there already or the name filter hides it.
        /// </summary>
        /// <returns>Whether the id is listed afterwards.</returns>
        private bool InsertIntoList(int id)
        {
            int position = _itemList.BinarySearch(id);
            if (position >= 0)
            {
                return true;
            }

            if (_nameFilter.Length > 0 && !BelongsInList(id))
            {
                return false;
            }

            _itemList.Insert(~position, id);
            return true;
        }

        /// <summary>
        /// Leaves no item selected and clears the labels and the detail pane.
        /// </summary>
        private void ClearSelection()
        {
            ItemsTileView.FocusIndex = -1;
            _selectedGraphicId = -1;
            GraphicLabel.Text = "Graphic:";
            NameLabel.Text = "Name:";
            _status.ClearMessage();
            DetailPictureBox.Image?.Dispose();
            DetailPictureBox.Image = null;
            DetailTextBox.Clear();
        }

        /// <summary>
        /// Applies the name box text as a list filter when the Filter button is checked.
        /// </summary>
        private void ApplyNameFilter()
        {
            string filter = filterByNameToolStripButton.Checked ? searchByNameToolStripTextBox.Text : string.Empty;
            if (filter == _nameFilter)
            {
                return;
            }

            _nameFilter = filter;
            if (!IsLoaded)
            {
                return;
            }

            RebuildItemList();
        }

        /// <summary>
        /// Turns the name filter off so an id outside the filtered list can be selected.
        /// </summary>
        private void ClearNameFilterFor(int graphic)
        {
            if (_nameFilter.Length > 0 && _itemList.BinarySearch(graphic) < 0)
            {
                filterByNameToolStripButton.Checked = false; // raises CheckedChanged → ApplyNameFilter
            }
        }

        private void FilterByNameToolStripButton_CheckedChanged(object sender, EventArgs e)
        {
            _nameSearchDebouncer.Cancel();
            ApplyNameFilter();
        }

        private void SearchByNameToolStripTextBox_TextChanged(object sender, EventArgs e)
        {
            _nameSearchDebouncer.Restart();
        }

        /// <summary>
        /// Runs once typing in the name box pauses: filters the list when the Filter button is checked,
        /// otherwise selects the first matching item.
        /// </summary>
        private void OnNameSearchDebounced()
        {
            if (filterByNameToolStripButton.Checked)
            {
                ApplyNameFilter();
                return;
            }

            if (!IsLoaded)
            {
                return;
            }

            SearchName(searchByNameToolStripTextBox.Text, false);
        }

        /// <summary>
        /// Before a find next/previous: a pending filter is applied so the list matches the text,
        /// a pending plain search is dropped so it doesn't move the selection afterwards.
        /// </summary>
        private void SettleNameSearch()
        {
            if (filterByNameToolStripButton.Checked)
            {
                _nameSearchDebouncer.Flush();
            }
            else
            {
                _nameSearchDebouncer.Cancel();
            }
        }

        private void Extract_Image_ClickBmp(object sender, EventArgs e)
        {
            ExportSelectedAs(ImageFormat.Bmp);
        }

        private void Extract_Image_ClickTiff(object sender, EventArgs e)
        {
            ExportSelectedAs(ImageFormat.Tiff);
        }

        private void Extract_Image_ClickJpg(object sender, EventArgs e)
        {
            ExportSelectedAs(ImageFormat.Jpeg);
        }

        private void Extract_Image_ClickPng(object sender, EventArgs e)
        {
            ExportSelectedAs(ImageFormat.Png);
        }

        /// <summary>
        /// A format menu item's export: remembers the format for Ctrl+E once the export succeeded.
        /// </summary>
        private void ExportSelectedAs(ImageFormat imageFormat)
        {
            if (ExportSelected(imageFormat))
            {
                _uiMemory.SetExportFormat(_exportFormatKey, Utils.GetFileExtensionFor(imageFormat));
            }
        }

        /// <summary>
        /// Exports the selected items; false when none of them is a valid item.
        /// </summary>
        private bool ExportSelected(ImageFormat imageFormat)
        {
            var ids = GetSelectedGraphicIds().Where(Client.Art.IsValidStatic).ToList();
            if (ids.Count == 0)
            {
                return false;
            }

            if (ids.Count == 1)
            {
                ExportItemImage(ids[0], imageFormat);
                return true;
            }

            ExportMultipleItemImages(ids, imageFormat);
            return true;
        }

        private bool HasValidSelection()
        {
            return GetSelectedGraphicIds().Exists(Client.Art.IsValidStatic);
        }

        private void ExportMultipleItemImages(List<int> ids, ImageFormat imageFormat)
        {
            string fileExtension = Utils.GetFileExtensionFor(imageFormat);
            int written = 0;

            foreach (int index in ids)
            {
                var artBitmap = Client.Art.GetStatic(index);
                if (artBitmap is null)
                {
                    continue;
                }

                string fileName = Path.Combine(_settings.OutputPath, $"Item {Utils.FormatExportId(index, _appSettings)}.{fileExtension}");
                using (Bitmap bit = new Bitmap(artBitmap))
                {
                    bit.Save(fileName, imageFormat);
                }

                ++written;
            }

            SaveFeedback.Saved(FindForm(), _settings.OutputPath, written);
        }

        private void ExportItemImage(int index, ImageFormat imageFormat)
        {
            if (!Client.Art.IsValidStatic(index))
            {
                return;
            }

            string fileExtension = Utils.GetFileExtensionFor(imageFormat);
            string fileName = Path.Combine(_settings.OutputPath, $"Item {Utils.FormatExportId(index, _appSettings)}.{fileExtension}");

            using (Bitmap bit = new Bitmap(Client.Art.GetStatic(index)))
            {
                bit.Save(fileName, imageFormat);
            }

            SaveFeedback.Exported(_status, fileName);
        }

        private void OnClickSelectTiledata(object sender, EventArgs e)
        {
            // Carry the whole selection over, so a set of tiles picked here can be
            // edited in one go on the TileData tab.
            List<int> ids = GetSelectedGraphicIds();
            if (ids.Count > 0)
            {
                _navigator.ShowTileData(ids, false);
            }
            else if (_selectedGraphicId >= 0)
            {
                _navigator.ShowTileData(_selectedGraphicId, false);
            }
        }

        private void OnClickSelectRadarCol(object sender, EventArgs e)
        {
            if (_selectedGraphicId >= 0)
            {
                _navigator.ShowRadarColor(_selectedGraphicId, false);
            }
        }

        private async void OnClick_SaveAllBmp(object sender, EventArgs e)
        {
            await ExportAllItemImagesAs(ImageFormat.Bmp);
        }

        private async void OnClick_SaveAllTiff(object sender, EventArgs e)
        {
            await ExportAllItemImagesAs(ImageFormat.Tiff);
        }

        private async void OnClick_SaveAllJpg(object sender, EventArgs e)
        {
            await ExportAllItemImagesAs(ImageFormat.Jpeg);
        }

        private async void OnClick_SaveAllPng(object sender, EventArgs e)
        {
            await ExportAllItemImagesAs(ImageFormat.Png);
        }

        /// <summary>
        /// A format menu item's Export All: remembers the format for Ctrl+E once the export finished.
        /// </summary>
        private async Task ExportAllItemImagesAs(ImageFormat imageFormat)
        {
            if (await ExportAllItemImages(imageFormat))
            {
                _uiMemory.SetExportFormat(_exportFormatKey, Utils.GetFileExtensionFor(imageFormat));
            }
        }

        /// <summary>
        /// Exports every valid item to a chosen folder; false when cancelled.
        /// </summary>
        private async Task<bool> ExportAllItemImages(ImageFormat imageFormat)
        {
            string fileExtension = Utils.GetFileExtensionFor(imageFormat);

            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Select directory";
                dialog.ShowNewFolderButton = true;
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return false;
                }

                // All items, not only the ones the name filter shows
                List<int> allIds = GetAllItemIds();
                string folder = dialog.SelectedPath;
                int written = 0;

                bool done = await _exportRunner.RunAsync(this, $"Export to {fileExtension}", allIds.Count, i =>
                {
                    int index = allIds[i];
                    if (index < 0)
                    {
                        return;
                    }

                    Bitmap artBitmap = Client.Art.GetStatic(index);
                    if (artBitmap is null)
                    {
                        return;
                    }

                    string fileName = Path.Combine(folder, $"Item {Utils.FormatExportId(index, _appSettings)}.{fileExtension}");

                    // The copy is 32bpp ARGB, which is what the encoders write; the cached art is 16bpp.
                    using (Bitmap bit = new Bitmap(artBitmap))
                    {
                        bit.Save(fileName, imageFormat);
                    }

                    Interlocked.Increment(ref written);
                });

                if (done)
                {
                    SaveFeedback.Saved(FindForm(), folder, written);
                }

                return done;
            }
        }

        private void OnClickExportItemsToSheet(object sender, EventArgs e)
        {
            const string title = "Export Items to Sheet";

            List<int> selected = GetSelectedGraphicIds();
            int initialStart = selected.Count > 0 ? selected[0] : -1;
            int initialEnd = selected.Count > 0 ? Math.Min(selected[^1], initialStart + ItemRangeInputForm.MaxRangeLength - 1) : -1;

            using var rangeForm = new ItemRangeInputForm(Client.Art.GetMaxItemId(), initialStart, initialEnd);
            if (rangeForm.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            using var folderDialog = new FolderBrowserDialog
            {
                Description = "Select the folder to save the packed sheet in",
                ShowNewFolderButton = true,
                SelectedPath = _uiMemory.GetSpriteSheetFolder(_settings.OutputPath)
            };
            if (folderDialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            _uiMemory.SpriteSheetFolder = folderDialog.SelectedPath;

            string baseName;
            int count;
            try
            {
                using (new WaitCursorScope(this))
                {
                    baseName = PackItems(rangeForm.StartId, rangeForm.EndId, folderDialog.SelectedPath, out count);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException)
            {
                MessageBox.Show($"Failed to export items: {ex.Message}", title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (baseName == null)
            {
                MessageBox.Show("No valid items found in the range.", title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            FileSavedDialog.Show(FindForm(), folderDialog.SelectedPath,
                $"Packed {count} items into {Path.GetFileName(baseName)} (.png, .json and _guide.png).");
        }

        /// <summary>
        /// Packs the valid items of <paramref name="startId"/>-<paramref name="endId"/> into
        /// <c>items_{start}-{end}.png</c> with a <c>.json</c> descriptor and a <c>_guide.png</c>.
        /// </summary>
        /// <returns>The output path without extension, or null if the range has no valid item.</returns>
        private string PackItems(int startId, int endId, string outDir, out int count)
        {
            const int maxWidth = 1024;
            const int spacing = 2;

            var layout = new SpriteSheetLayout(maxWidth, spacing);
            var entries = new List<PackedItemEntry>();
            var images = new List<Bitmap>();
            count = 0;

            try
            {
                for (int id = startId; id <= endId; ++id)
                {
                    if (!Client.Art.IsValidStatic(id))
                    {
                        continue;
                    }

                    Bitmap bitmap = Client.Art.GetStatic(id);
                    if (bitmap == null)
                    {
                        continue;
                    }

                    entries.Add(new PackedItemEntry { Index = id, Frame = layout.Place(bitmap.Width, bitmap.Height) });

                    // Art bitmaps are cache-owned
                    images.Add(new Bitmap(bitmap));
                }

                if (entries.Count == 0)
                {
                    return null;
                }

                string baseName = Path.Combine(outDir, $"items_{Utils.FormatExportId(startId, _appSettings)}-{Utils.FormatExportId(endId, _appSettings)}");
                string imageFile = baseName + ".png";
                List<PackedRect> rects = entries.Select(entry => entry.Frame).ToList();

                using (Bitmap sheet = SpriteSheetPacker.Compose(layout.Width, layout.Height, images, rects))
                {
                    sheet.Save(imageFile, ImageFormat.Png);
                    SpriteSheetPacker.WriteJson(baseName + ".json", new PackedItems
                    {
                        Meta = SpriteSheetPacker.CreateMeta(imageFile, sheet),
                        Items = entries
                    });

                    List<string> labels = entries.Select(entry => $"0x{entry.Index:X4}").ToList();
                    SpriteSheetPacker.SaveGuide(baseName + "_guide.png", sheet, rects, labels: labels, font: Font);
                }

                count = entries.Count;
                return baseName;
            }
            finally
            {
                foreach (Bitmap image in images)
                {
                    image.Dispose();
                }
            }
        }

        private void OnClickImportItemsFromSheet(object sender, EventArgs e)
        {
            const string title = "Import Items from Sheet";

            using var fileDialog = new OpenFileDialog
            {
                InitialDirectory = _uiMemory.GetSpriteSheetFolder(_settings.OutputPath),
                Filter = "Packed sheet (*.json)|*.json|All files (*.*)|*.*",
                Title = "Select the Json file of a packed item sheet"
            };
            if (fileDialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            _uiMemory.SpriteSheetFolder = Path.GetDirectoryName(fileDialog.FileName);

            // Read and check the whole sheet before anything is replaced
            var items = new List<(int Id, Bitmap Bitmap)>();
            var skipped = new List<string>();
            int handedOver = 0;
            try
            {
                try
                {
                    using (new WaitCursorScope(this))
                    {
                        ReadPackedItems(fileDialog.FileName, items, skipped);
                    }
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
                                           ArgumentException or OutOfMemoryException or System.Runtime.InteropServices.ExternalException)
                {
                    MessageBox.Show($"Failed to read the sheet: {ex.Message}", title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                string skippedText = FormatSkipped(skipped);
                if (items.Count == 0)
                {
                    MessageBox.Show($"No item of {Path.GetFileName(fileDialog.FileName)} could be imported.{skippedText}",
                        title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                int existing = items.Count(item => Client.Art.IsValidStatic(item.Id));
                if (MessageBox.Show(
                        $"Import {items.Count} items (0x{items[0].Id:X4}-0x{items[^1].Id:X4}), replacing {existing} existing item(s)?{skippedText}",
                        title, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    return;
                }

                foreach (var (id, bitmap) in items)
                {
                    Client.Art.ReplaceStatic(id, bitmap);
                    handedOver++;
                    _events.RaiseItemChanged(this, id);

                    // Ids that were free slots join the list when only valid items are shown
                    if (!_showFreeSlots)
                    {
                        InsertIntoList(id);
                    }
                }
            }
            finally
            {
                // Art owns the bitmaps it was given
                foreach (var (_, bitmap) in items.Skip(handedOver))
                {
                    bitmap.Dispose();
                }
            }

            _changes.SetChanged(FileChangeTracker.Art, true);

            ItemsTileView.VirtualListSize = _itemList.Count;
            ItemsTileView.Invalidate();
            if (_selectedGraphicId >= 0)
            {
                UpdateToolStripLabels(_selectedGraphicId);
                UpdateDetail(_selectedGraphicId);
            }
        }

        /// <summary>
        /// Reads every importable item of a packed item sheet into <paramref name="items"/>, sorted by id,
        /// and describes the ones it leaves out in <paramref name="skipped"/>.
        /// </summary>
        private void ReadPackedItems(string jsonFile, List<(int Id, Bitmap Bitmap)> items, List<string> skipped)
        {
            PackedItems packed = SpriteSheetPacker.ReadJson<PackedItems>(jsonFile);
            if (packed.Items == null || packed.Items.Count == 0)
            {
                throw new InvalidDataException($"{Path.GetFileName(jsonFile)} lists no items.");
            }

            int maxId = Client.Art.GetMaxItemId();
            var seen = new HashSet<int>();
            try
            {
                using (Bitmap sheet = SpriteSheetPacker.LoadSheet(jsonFile, packed.Meta))
                {
                    foreach (PackedItemEntry entry in packed.Items.Where(entry => entry != null).OrderBy(entry => entry.Index))
                    {
                        string id = $"0x{entry.Index:X4}";
                        if (entry.Index < 0 || entry.Index > maxId)
                        {
                            skipped.Add($"{id}: past the last item id 0x{maxId:X4}");
                            continue;
                        }

                        if (!seen.Add(entry.Index))
                        {
                            skipped.Add($"{id}: listed more than once");
                            continue;
                        }

                        if (!SpriteSheetPacker.IsInside(entry.Frame, sheet))
                        {
                            skipped.Add($"{id}: outside the sheet image");
                            continue;
                        }

                        Bitmap bitmap = SpriteSheetPacker.Crop(sheet, entry.Frame);
                        if (!ArtCodec.ValidateStaticSize(bitmap, out int estimatedSize))
                        {
                            bitmap.Dispose();
                            skipped.Add($"{id}: too large for the MUL format ({estimatedSize:N0} of 65,535 ushorts)");
                            continue;
                        }

                        items.Add((entry.Index, bitmap));
                    }
                }
            }
            catch
            {
                foreach (var (_, bitmap) in items)
                {
                    bitmap.Dispose();
                }

                items.Clear();
                throw;
            }
        }

        private static string FormatSkipped(List<string> skipped)
        {
            if (skipped.Count == 0)
            {
                return string.Empty;
            }

            const int maxShown = 10;
            string text = $"\n\nSkipped {skipped.Count}:\n" + string.Join("\n", skipped.Take(maxShown));
            if (skipped.Count > maxShown)
            {
                text += $"\n... and {skipped.Count - maxShown} more.";
            }

            return text;
        }

        private void OnClickPreLoad(object sender, EventArgs e)
        {
            if (PreLoader.IsBusy)
            {
                return;
            }

            _preloadTotal = _itemList.Count;
            _status.ShowProgress(0, _preloadTotal);

            // Saves of the art are refused until the worker is done (see PreLoaderCompleted).
            _preloadRead = _saveCommand.BeginBackgroundRead(FileType.ArtLegacyMul);

            // The worker gets its own copy: the list can change while it runs.
            PreLoader.RunWorkerAsync(_itemList.ToArray());
        }

        private void PreLoaderDoWork(object sender, DoWorkEventArgs e)
        {
            var items = (int[])e.Argument;
            int total = items.Length;
            int reportEvery = Math.Max(1, total / 200);
            int sinceReport = 0;
            int done = 0;
            foreach (int item in items)
            {
                Client.Art.GetStatic(item);
                ++done;
                if (++sinceReport >= reportEvery)
                {
                    sinceReport = 0;
                    PreLoader.ReportProgress(done);
                }
            }
            PreLoader.ReportProgress(done);
        }

        private void PreLoaderProgressChanged(object sender, ProgressChangedEventArgs e)
        {
            _status.ShowProgress(e.ProgressPercentage, _preloadTotal);
        }

        private void PreLoaderCompleted(object sender, RunWorkerCompletedEventArgs e)
        {
            _preloadRead?.Dispose();
            _preloadRead = null;
            _status.HideProgress();

            if (e.Error != null)
            {
                MessageBox.Show($"Preloading items stopped: {e.Error.Message}", "Preload", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ItemsTileView_DrawItem(object sender, TileViewControl.DrawTileListItemEventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            Point itemPoint = new Point(e.Bounds.X + ItemsTileView.TilePadding.Left, e.Bounds.Y + ItemsTileView.TilePadding.Top);

            Rectangle rect = new Rectangle(itemPoint, ItemsTileView.TileSize);

            GraphicsState state = e.Graphics.Save();
            try
            {
                DrawItemTile(e, itemPoint, rect);
            }
            finally
            {
                e.Graphics.Restore(state);
            }
        }

        private void DrawItemTile(TileViewControl.DrawTileListItemEventArgs e, Point itemPoint, Rectangle rect)
        {
            e.Graphics.SetClip(rect);

            var selected = ItemsTileView.SelectedIndices.Contains(e.Index);
            if (!selected)
            {
                e.Graphics.Clear(_settings.PreviewBackgroundColor);
            }

            var bitmap = Client.Art.GetStatic(_itemList[e.Index], out bool patched);
            if (bitmap == null)
            {
                rect.X += 5;
                rect.Y += 5;

                rect.Width -= 10;
                rect.Height -= 10;

                e.Graphics.FillRectangle(Brushes.Red, rect);
            }
            else
            {
                if (patched && !selected)
                {
                    e.Graphics.FillRectangle(Brushes.LightCoral, rect);
                }

                if (_settings.ArtItemClip)
                {
                    e.Graphics.DrawImage(bitmap, itemPoint);
                }
                else
                {
                    int width = bitmap.Width;
                    int height = bitmap.Height;
                    if (width > ItemsTileView.TileSize.Width)
                    {
                        width = ItemsTileView.TileSize.Width;
                        height = ItemsTileView.TileSize.Height * bitmap.Height / bitmap.Width;
                    }

                    if (height > ItemsTileView.TileSize.Height)
                    {
                        height = ItemsTileView.TileSize.Height;
                        width = ItemsTileView.TileSize.Width * bitmap.Width / bitmap.Height;
                    }

                    e.Graphics.DrawImage(bitmap, new Rectangle(itemPoint, new Size(width, height)));
                }

                if (Client.Art.IsStaticModified(_itemList[e.Index]))
                {
                    ModifiedMarker.Draw(e.Graphics, rect);
                }
            }
        }

        private void ItemsTileView_ItemSelectionChanged(object sender, ListViewItemSelectionChangedEventArgs e)
        {
            if (!e.IsSelected)
            {
                return;
            }

            UpdateSelection(e.ItemIndex);
        }

        private void ItemsTileView_FocusSelectionChanged(object sender, TileViewControl.ListViewFocusedItemSelectionChangedEventArgs e)
        {
            if (!e.IsFocused)
            {
                return;
            }

            UpdateSelection(e.FocusedItemIndex);
        }

        /// <summary>
        /// Resolves the current tile selection to a sorted list of graphic IDs.
        /// </summary>
        private List<int> GetSelectedGraphicIds()
        {
            var ids = new List<int>();
            foreach (int idx in ItemsTileView.SelectedIndices)
            {
                if (idx >= 0 && idx < _itemList.Count)
                {
                    ids.Add(_itemList[idx]);
                }
            }
            ids.Sort();
            return ids;
        }

        private void UpdateSelection(int itemIndex)
        {
            if (_itemList.Count == 0)
            {
                return;
            }

            SelectedGraphicId = itemIndex < 0 || itemIndex >= _itemList.Count
                ? _itemList[0]
                : _itemList[itemIndex];
        }

        public void ItemsTileView_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            OpenItemDetail();
        }

        /// <summary>
        /// Opens the item detail window for the first selected item (double-click and Enter).
        /// </summary>
        private void OpenItemDetail()
        {
            if (ItemsTileView.SelectedIndices.Count == 0)
            {
                return;
            }

            ItemDetailForm f = new ItemDetailForm(Client, _itemList[ItemsTileView.SelectedIndices[0]], _paths, _appSettings,
                _settings, _changes, _events)
            {
                TopMost = true
            };
            f.Show();
        }

        private void ItemsTileView_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyData == Keys.PageDown || e.KeyData == Keys.PageUp)
            {
                _scrolling = true;
            }
        }

        private void ItemsTileView_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.KeyData != Keys.PageDown && e.KeyData != Keys.PageUp)
            {
                return;
            }

            _scrolling = false;

            if (ItemsTileView.FocusIndex > 0)
            {
                UpdateToolStripLabels(_selectedGraphicId);
                UpdateDetail(_selectedGraphicId);
            }
        }

        private const int _maleGumpOffset = 50_000;
        private const int _femaleGumpOffset = 60_000;

        private void SelectInGumpsTab(int graphicId, bool female = false)
        {
            int gumpOffset = female ? _femaleGumpOffset : _maleGumpOffset;
            var itemData = Client.TileData.ItemTable[graphicId];

            _navigator.ShowGump(itemData.Animation + gumpOffset);
        }

        private void SelectInGumpsTabMaleToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (SelectedGraphicId <= 0)
            {
                return;
            }

            SelectInGumpsTab(SelectedGraphicId);
        }

        private void SelectInGumpsTabFemaleToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (SelectedGraphicId <= 0)
            {
                return;
            }

            SelectInGumpsTab(SelectedGraphicId, true);
        }

        private void DetailPictureBoxContextMenuStrip_Opening(object sender, CancelEventArgs e)
        {
            copyImageToolStripMenuItemDetail.Enabled = SelectedGraphicId >= 0 && Client.Art.IsValidStatic(SelectedGraphicId);
            pasteImageToolStripMenuItemDetail.Enabled = SelectedGraphicId >= 0 && ImageClipboard.ContainsImage();
        }

        private void TileViewContextMenuStrip_Opening(object sender, CancelEventArgs e)
        {
            int selectedCount = ItemsTileView.SelectedIndices.Count;
            copyImageToolStripMenuItem.Enabled = SelectedGraphicId >= 0 && Client.Art.IsValidStatic(SelectedGraphicId);
            pasteImageToolStripMenuItem.Enabled = selectedCount > 0 && ImageClipboard.ContainsImage();
            pasteImageToolStripMenuItem.Text = selectedCount > 1 ? $"Paste Image into {selectedCount}" : "Paste Image";
            removeToolStripMenuItem.Text = selectedCount > 1 ? $"Remove {selectedCount}" : "Remove";
            extractToolStripMenuItem.Text = selectedCount > 1 ? $"Export {selectedCount} Images" : "Export Image";
            replaceToolStripMenuItem.Text = selectedCount > 1 ? $"Replace {selectedCount}..." : "Replace...";
            selectInTileDataTabToolStripMenuItem.Text = selectedCount > 1
                ? $"Select {selectedCount} in TileData"
                : "Select in TileData";

            if (SelectedGraphicId <= 0)
            {
                selectInGumpsTabMaleToolStripMenuItem.Enabled = false;
                selectInGumpsTabFemaleToolStripMenuItem.Enabled = false;
            }
            else
            {
                var itemData = Client.TileData.ItemTable[SelectedGraphicId];

                if (itemData.Animation > 0)
                {
                    selectInGumpsTabMaleToolStripMenuItem.Enabled =
                        _navigator.HasGump(itemData.Animation + _maleGumpOffset);

                    selectInGumpsTabFemaleToolStripMenuItem.Enabled =
                        _navigator.HasGump(itemData.Animation + _femaleGumpOffset);
                }
                else
                {
                    selectInGumpsTabMaleToolStripMenuItem.Enabled = false;
                    selectInGumpsTabFemaleToolStripMenuItem.Enabled = false;
                }
            }
        }

        private void ReplaceStartingFromText_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            if (!Utils.ConvertStringToInt(ReplaceStartingFromText.Text, out int index, 0, Client.Art.GetMaxItemId()))
            {
                return;
            }

            TileViewContextMenuStrip.Close();

            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Multiselect = true;
                dialog.Title = $"Choose image file replace starting at 0x{index:X}";
                dialog.CheckFileExists = true;
                dialog.Filter = "Image files (*.tif;*.tiff;*.bmp;*.png)|*.tif;*.tiff;*.bmp;*.png";

                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                var failed = new List<string>();
                for (int i = 0; i < dialog.FileNames.Length; i++)
                {
                    var currentIdx = index + i;

                    if (IsIndexValid(currentIdx))
                    {
                        try
                        {
                            AddSingleItem(dialog.FileNames[i], currentIdx);
                        }
                        catch (ArgumentException ex)
                        {
                            failed.Add($"0x{currentIdx:X4} {Path.GetFileName(dialog.FileNames[i])}: {ex.Message}");
                        }
                    }
                }

                if (failed.Count > 0)
                {
                    MessageBox.Show($"Skipped {failed.Count} file(s):\n\n{string.Join("\n", failed)}", "Replace", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }

                ItemsTileView.VirtualListSize = _itemList.Count;
                ItemsTileView.Invalidate();

                if (_itemList.BinarySearch(index) >= 0)
                {
                    SelectedGraphicId = index;

                    UpdateToolStripLabels(index);
                    UpdateDetail(index);
                }
            }
        }

        /// <summary>
        /// Adds a single static item.
        /// </summary>
        /// <param name="fileName">Filename of the image to add.</param>
        /// <param name="index">Index where the static item will be added.</param>
        /// <exception cref="ArgumentException">Thrown when the image is too large for the MUL format</exception>
        private void AddSingleItem(string fileName, int index)
        {
            using (var bmpTemp = new Bitmap(fileName))
            {
                Bitmap bitmap = new Bitmap(bmpTemp);

                if (fileName.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase))
                {
                    bitmap = Utils.ConvertBmpAndDispose(bitmap);
                }

                // Checked before anything changes, so a failed file leaves the list as it was.
                if (!ArtCodec.ValidateStaticSize(bitmap, out int estimatedSize))
                {
                    string size = $"{bitmap.Width}x{bitmap.Height}";
                    bitmap.Dispose();
                    throw new ArgumentException($"image too large: {size}, {estimatedSize:N0} of 65,535 ushorts");
                }

                Client.Art.ReplaceStatic(index, bitmap);

                _events.RaiseItemChanged(this, index);

                _changes.SetChanged(FileChangeTracker.Art, true);

                if (_showFreeSlots)
                {
                    // An id hidden by the name filter is replaced but not selected
                    if (_itemList.BinarySearch(index) >= 0)
                    {
                        SelectedGraphicId = index;

                        UpdateToolStripLabels(index);
                        UpdateDetail(index);
                    }
                }
                else
                {
                    bool listed = InsertIntoList(index);

                    ItemsTileView.VirtualListSize = _itemList.Count;
                    ItemsTileView.Invalidate();

                    // An id hidden by the name filter is replaced but not selected
                    if (listed)
                    {
                        SelectedGraphicId = index;

                        UpdateToolStripLabels(index);
                        UpdateDetail(index);
                    }
                }
            }
        }

        /// <summary>
        /// Check if it's valid index for land tile. Land tiles has fixed size 0x4000.
        /// </summary>
        /// <param name="index">Starting Index</param>
        private bool IsIndexValid(int index)
        {
            return index >= 0 && index <= Client.Art.GetMaxItemId();
        }

        private void OnClickReplaceFromFolder(object sender, EventArgs e)
        {
            using FolderBrowserDialog dialog = new FolderBrowserDialog();
            dialog.Description = "Select folder containing images to replace";

            if (dialog.ShowDialog() != DialogResult.OK)
            {
                return;
            }

            string[] allFiles = Directory.GetFiles(dialog.SelectedPath);
            var replacedLines = new List<string>();
            var skippedLines = new List<string>();

            foreach (string file in allFiles)
            {
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext != ".bmp" && ext != ".jpg" && ext != ".jpeg" && ext != ".png" && ext != ".tif" && ext != ".tiff")
                {
                    continue;
                }

                string name = Path.GetFileName(file);
                Match match = _hexIndexRegex.Match(Path.GetFileNameWithoutExtension(file));
                if (!match.Success)
                {
                    skippedLines.Add($"  {name}  (no hex ID in filename)");
                    continue;
                }

                int index;
                try
                {
                    index = Convert.ToInt32(match.Value, 16);
                }
                catch
                {
                    skippedLines.Add($"  {name}  (invalid hex value)");
                    continue;
                }

                if (!IsIndexValid(index))
                {
                    skippedLines.Add($"  {name}  (index 0x{index:X} out of range)");
                    continue;
                }

                try
                {
                    AddSingleItem(file, index);
                    replacedLines.Add($"  0x{index:X4}  {name}");
                }
                catch (ArgumentException ex)
                {
                    skippedLines.Add($"  {name}  ({ex.Message})");
                }
                catch
                {
                    skippedLines.Add($"  {name}  (failed to load image)");
                }
            }

            ItemsTileView.VirtualListSize = _itemList.Count;
            ItemsTileView.Invalidate();

            var sb = new StringBuilder();
            sb.AppendLine($"Replaced: {replacedLines.Count}    Skipped: {skippedLines.Count}");

            if (replacedLines.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine($"Replaced ({replacedLines.Count}):");
                foreach (string line in replacedLines)
                {
                    sb.AppendLine(line);
                }
            }

            if (skippedLines.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine($"Skipped ({skippedLines.Count}):");
                foreach (string line in skippedLines)
                {
                    sb.AppendLine(line);
                }
            }

            using var resultForm = new ReplaceFromFolderResultForm(sb.ToString());
            resultForm.ShowDialog(this);
        }

        // Typing selects the entry with that id; keys that do not change the text (Ctrl+G, F3) leave the selection alone.
        private void SearchByIdToolStripTextBox_TextChanged(object sender, EventArgs e)
        {
            SelectEntryByIndexText();
        }

        // Enter selects the entry again, as it did when every key-up searched.
        private void SearchByIdToolStripTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            e.Handled = true;
            e.SuppressKeyPress = true;
            SelectEntryByIndexText();
        }

        private void SelectEntryByIndexText()
        {
            if (!Utils.ConvertStringToInt(searchByIdToolStripTextBox.Text, out int indexValue))
            {
                return;
            }

            var maximumIndex = Client.Art.GetMaxItemId();

            if (indexValue < 0)
            {
                indexValue = 0;
            }

            if (indexValue > maximumIndex)
            {
                indexValue = maximumIndex;
            }

            ClearNameFilterFor(indexValue);

            // we have to invalidate focus so it will scroll to item
            ItemsTileView.FocusIndex = -1;
            SelectedGraphicId = indexValue;
        }

        // Keys are routed here rather than set as menu ShortcutKeys: a shortcut on a ContextMenuStrip is
        // processed for the whole form, which would swallow Ctrl+C/Ctrl+V in every text box on every tab.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            return Commands.TryRun(keyData) || base.ProcessCmdKey(ref msg, keyData);
        }

        private static void FocusSearchBox(ToolStripTextBox box)
        {
            box.Focus();
            box.SelectAll();
        }

        private bool HasNameSearchText()
        {
            return !string.IsNullOrEmpty(searchByNameToolStripTextBox.Text);
        }

        /// <summary>
        /// F3 / Shift+F3 and the Find next button: the next or previous item whose name matches the name box.
        /// </summary>
        private void FindNextName(bool forward)
        {
            SettleNameSearch();
            if (forward)
            {
                SearchName(searchByNameToolStripTextBox.Text, true);
            }
            else
            {
                SearchNamePrevious(searchByNameToolStripTextBox.Text);
            }
        }

        private bool SearchNamePrevious(string name)
        {
            var searchMethod = SearchHelper.GetSearchMethod();

            // Starts before the selection and wraps to the last item.
            int start = _selectedGraphicId >= 0 ? _itemList.IndexOf(_selectedGraphicId) : -1;

            for (int step = 0; step < _itemList.Count; ++step)
            {
                int i = SearchHelper.WrapPosition(start, step, _itemList.Count, false);
                var searchResult = searchMethod(name, Client.TileData.ItemTable[_itemList[i]].Name);
                if (searchResult.HasErrors)
                {
                    break;
                }

                if (!searchResult.EntryFound)
                {
                    continue;
                }

                ItemsTileView.FocusIndex = -1;
                SelectedGraphicId = _itemList[i];
                return true;
            }

            return false;
        }

        private void SearchByNameToolStripTextBox_KeyUp(object sender, KeyEventArgs e)
        {
            // F3 / Shift+F3 run through the command table; typing is handled by TextChanged through the debouncer; Enter runs it at once
            if (e.KeyCode == Keys.Enter)
            {
                _nameSearchDebouncer.Flush();
            }
        }

        private void SearchByNameToolStripButton_Click(object sender, EventArgs e)
        {
            FindNextName(true);
        }
    }
}
