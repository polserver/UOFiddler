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
using System.Threading.Tasks;
using System.Windows.Forms;
using Ultima;
using Ultima.Uop;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Forms;
using UoFiddler.Controls.Helpers;

namespace UoFiddler.Controls.UserControls
{
    public partial class LandTilesControl : UserControl
    {
        private readonly UltimaClient _client;
        private readonly AppSettings _appSettings;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly ClientFileSaveCommand _saveCommand;
        private readonly BulkExportRunner _exportRunner = new BulkExportRunner();
        private readonly AppEvents _events;
        private readonly TabNavigator _navigator;

        /// <summary>
        /// The client this control reads from.
        /// </summary>
        public UltimaClient Client => _client;

        public LandTilesControl(UltimaClient client, AppSettings appSettings, ProfileSettings settings, FileChangeTracker changes,
            AppEvents events,
            TabNavigator navigator, ClientFileSaveCommand saveCommand)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);
            ArgumentNullException.ThrowIfNull(navigator);
            ArgumentNullException.ThrowIfNull(saveCommand);

            _client = client;
            _appSettings = appSettings;
            _settings = settings;
            _changes = changes;
            _events = events;
            _navigator = navigator;
            _saveCommand = saveCommand;
            InitializeComponent();

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            _nameSearchDebouncer = new InputDebouncer(this, OnNameSearchDebounced);
            searchByNameToolStripTextBox.TextChanged += SearchByNameToolStripTextBox_TextChanged;

            _reload = new DeferredReload(this, Reload);
        }

        public bool IsLoaded { get; private set; }

        // A reload after the client files changed, held while the tab is hidden.
        private readonly DeferredReload _reload;

        /// <summary>
        /// Loaded and not waiting for a reload: the list matches the client files.
        /// </summary>
        private bool IsCurrent => IsLoaded && !_reload.IsPending;

        private static readonly Regex _hexIndexRegex = new(@"0[xX][0-9a-fA-F]+", RegexOptions.Compiled);

        private const int _landTileMax = 0x4000;

        /// <summary>
        /// Land art is stored as a fixed size raw block, so every land bitmap is this wide and tall.
        /// </summary>
        private const int LandTileSize = 44;

        private int _selectedGraphicId = -1;
        private readonly List<int> _tileList = new List<int>();
        private bool _showFreeSlots;
        private string _nameFilter = string.Empty;
        private readonly InputDebouncer _nameSearchDebouncer;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int SelectedGraphicId
        {
            get => _selectedGraphicId;
            set
            {
                _selectedGraphicId = value < 0 ? 0 : value;
                UpdateToolStripLabels(_selectedGraphicId);
                LandTilesTileView.FocusIndex = _tileList.IndexOf(_selectedGraphicId);
            }
        }

        /// <summary>
        /// Searches Objtype and Select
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

            if (_tileList.TrueForAll(t => t != graphic))
            {
                return false;
            }

            TabPageNavigator.ActivateOwningTabPage(this);

            if (IsHandleCreated)
            {
                BeginInvoke(new Action(() =>
                {
                    // we have to invalidate focus so it will scroll to item
                    LandTilesTileView.FocusIndex = -1;
                    SelectedGraphicId = graphic;
                }));
            }
            else
            {
                LandTilesTileView.FocusIndex = -1;
                SelectedGraphicId = graphic;
            }

            return true;
        }

        /// <summary>
        /// Searches for name and selects
        /// </summary>
        /// <param name="name"></param>
        /// <param name="next">private bool Loaded = false;</param>
        /// <returns></returns>
        private bool SearchName(string name, bool next)
        {
            int index = 0;
            if (next)
            {
                if (_selectedGraphicId >= 0)
                {
                    index = _tileList.IndexOf(_selectedGraphicId) + 1;
                }

                if (index >= _tileList.Count)
                {
                    index = 0;
                }
            }

            var searchMethod = SearchHelper.GetSearchMethod();

            for (int i = index; i < _tileList.Count; ++i)
            {
                var searchResult = searchMethod(name, Client.TileData.LandTable[_tileList[i]].Name);
                if (searchResult.HasErrors)
                {
                    break;
                }

                if (!searchResult.EntryFound)
                {
                    continue;
                }

                // we have to invalidate focus so it will scroll to item
                LandTilesTileView.FocusIndex = -1;
                SelectedGraphicId = _tileList[i];

                return true;
            }

            return false;
        }

        /// <summary>
        /// ReLoads if loaded
        /// </summary>
        private void Reload()
        {
            if (!IsLoaded)
            {
                return;
            }

            _selectedGraphicId = -1;
            _tileList.Clear();

            OnLoad(this, new MyEventArgs(MyEventArgs.Types.ForceReload));
        }

        private void OnLoad(object sender, EventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            // A cross-tab Select loads the tab before its own Load event fires.
            if (IsLoaded && (!(e is MyEventArgs args) || args.Type != MyEventArgs.Types.ForceReload))
            {
                return;
            }

            using (new WaitCursorScope(this))
            {
                _changes.SetLoaded(FileChangeTracker.TileData, true);
                _changes.SetLoaded(FileChangeTracker.Art, true);

                _showFreeSlots = false;
                showFreeSlotsToolStripMenuItem.Checked = false;

                RebuildTileList();
                UpdateTileView();

                if (!IsLoaded)
                {
                    _events.FilePathChanged += OnFilePathChangeEvent;
                    _events.LandTileChanged += OnLandTileChangeEvent;
                    _events.TileDataChanged += OnTileDataChangeEvent;
                    _events.PreviewBackgroundColorChanged += OnPreviewBackgroundColorChanged;
                }

                IsLoaded = true;
            }
        }

        private void OnFilePathChangeEvent()
        {
            _reload.Request();
        }

        private void OnPreviewBackgroundColorChanged()
        {
            LandTilesTileView.BackColor = _settings.PreviewBackgroundColor;
            LandTilesTileView.Invalidate();
        }

        private void UpdateToolStripLabels(int graphic)
        {
            if (!IsCurrent)
            {
                return;
            }

            NameLabel.Text = $"Name: {Client.TileData.LandTable[graphic].Name}";
            GraphicLabel.Text = string.Format("ID: 0x{0:X4} ({0})", graphic);
            FlagsLabel.Text = $"Flags: {Client.TileData.LandTable[graphic].Flags}";
        }

        private void OnTileDataChangeEvent(object sender, int id)
        {
            // A pending reload rebuilds the list and the labels from the files anyway.
            if (!IsCurrent)
            {
                return;
            }

            if (ReferenceEquals(sender, this))
            {
                return;
            }

            if (id < 0 || id > 0x3FFF)
            {
                return;
            }

            // A renamed tile may enter or leave the filtered list
            if (_nameFilter.Length > 0 && (_tileList.BinarySearch(id) >= 0) != BelongsInList(id))
            {
                RebuildTileList();
                return;
            }

            if (_selectedGraphicId != id)
            {
                return;
            }

            UpdateToolStripLabels(id);
        }

        private void OnLandTileChangeEvent(object sender, int index)
        {
            if (!IsCurrent)
            {
                return;
            }

            if (ReferenceEquals(sender, this))
            {
                return;
            }

            if (Client.Art.IsValidLand(index))
            {
                InsertIntoList(index);
            }
            else
            {
                if (_showFreeSlots)
                {
                    return;
                }

                _tileList.Remove(index);
            }

            LandTilesTileView.VirtualListSize = _tileList.Count;
            LandTilesTileView.Invalidate();
        }

        private void OnClickFindFree(object sender, EventArgs e)
        {
            if (_showFreeSlots)
            {
                int i = _selectedGraphicId > -1 ? _tileList.IndexOf(_selectedGraphicId) + 1 : 0;
                for (; i < _tileList.Count; ++i)
                {
                    if (Client.Art.IsValidLand(_tileList[i]))
                    {
                        continue;
                    }

                    SelectedGraphicId = _tileList[i];
                    LandTilesTileView.Invalidate();
                    break;
                }
            }
            else
            {
                // Selects the first listed tile after the next free slot; checking the art itself
                // rather than gaps in the list, which the name filter also leaves
                for (int id = _selectedGraphicId + 1; id < _landTileMax; ++id)
                {
                    if (Client.Art.IsValidLand(id))
                    {
                        continue;
                    }

                    int position = ~_tileList.BinarySearch(id);
                    if (position >= 0 && position < _tileList.Count)
                    {
                        SelectedGraphicId = _tileList[position];
                        LandTilesTileView.Invalidate();
                    }

                    break;
                }
            }
        }

        private void OnClickRemove(object sender, EventArgs e)
        {
            var ids = GetSelectedGraphicIds().Where(Client.Art.IsValidLand).ToList();
            if (ids.Count == 0)
            {
                return;
            }

            string prompt = ids.Count == 1
                ? $"Are you sure to remove {ids[0]}"
                : $"Are you sure to remove {ids.Count} land tiles?";

            DialogResult result =
                        MessageBox.Show(prompt, "Save",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1);
            if (result != DialogResult.Yes)
            {
                return;
            }

            foreach (int id in ids)
            {
                Client.Art.RemoveLand(id);
                _events.RaiseLandTileChanged(this, id);

                if (!_showFreeSlots)
                {
                    _tileList.Remove(id);
                }
            }

            LandTilesTileView.SelectedIndices.Clear();

            if (!_showFreeSlots)
            {
                LandTilesTileView.VirtualListSize = _tileList.Count;
                int moveToId = ids[0] - 1;
                SelectedGraphicId = moveToId <= 0 ? 0 : moveToId; // TODO: get last index visible instead just curr -1
            }
            LandTilesTileView.Invalidate();

            _changes.SetChanged(FileChangeTracker.Art, true);
        }

        private void OnClickCopyImage(object sender, EventArgs e)
        {
            // The clipboard holds one image, so a multi selection copies the focused tile.
            int id = _selectedGraphicId;
            if (id < 0 || !Client.Art.IsValidLand(id))
            {
                return;
            }

            if (!ImageClipboard.TryCopy(Client.Art.GetLand(id), out string error))
            {
                MessageBox.Show(error, "Copy Image", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OnClickPasteImage(object sender, EventArgs e)
        {
            var ids = GetSelectedGraphicIds();
            if (ids.Count == 0)
            {
                if (_selectedGraphicId < 0)
                {
                    return;
                }

                ids.Add(_selectedGraphicId);
            }

            using Bitmap pasted = ImageClipboard.TryPaste(out string error);
            if (pasted == null)
            {
                MessageBox.Show(error, "Paste Image", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // Land art is a fixed 44x44 raw block - anything else would be written out as garbage.
            if (pasted.Width != LandTileSize || pasted.Height != LandTileSize)
            {
                MessageBox.Show(
                    $"Invalid land tile dimensions!\n\n" +
                    $"Clipboard image: {pasted.Width}x{pasted.Height}\n" +
                    $"Land tiles must be {LandTileSize}x{LandTileSize} pixels.\n\n" +
                    "No changes made.",
                    "Invalid Size", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (ids.Count > 1)
            {
                DialogResult confirm = MessageBox.Show(
                    $"Paste this image into {ids.Count} selected land tiles?",
                    "Paste Image", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2);

                if (confirm != DialogResult.Yes)
                {
                    return;
                }
            }

            Bitmap converted = Utils.ToUoBitmap(pasted);

            foreach (int id in ids)
            {
                // Each slot needs its own bitmap: the SDK keeps the instance it is handed.
                Client.Art.ReplaceLand(id, ids.Count == 1 ? converted : (Bitmap)converted.Clone());
                _events.RaiseLandTileChanged(this, id);
            }

            if (ids.Count > 1)
            {
                converted.Dispose();
            }

            LandTilesTileView.Invalidate();

            if (_selectedGraphicId >= 0)
            {
                UpdateToolStripLabels(_selectedGraphicId);
            }

            _changes.SetChanged(FileChangeTracker.Art, true);
        }

        private void OnClickReplace(object sender, EventArgs e)
        {
            if (LandTilesTileView.SelectedIndices.Count > 1)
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

                    if (!CheckLandTileSize(bitmap, Path.GetFileName(dialog.FileName)))
                    {
                        bitmap.Dispose();
                        return;
                    }

                    Client.Art.ReplaceLand(_selectedGraphicId, bitmap);

                    _events.RaiseLandTileChanged(this, _selectedGraphicId);

                    LandTilesTileView.Invalidate();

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
                dialog.Title = $"Choose {ids.Count} image files to replace selected land tiles";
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
                        $"Selected {ids.Count} land tiles but chose {files.Length} images.\n\nNo changes made.",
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

                            if (!CheckLandTileSize(bitmap, Path.GetFileName(files[i])))
                            {
                                bitmap.Dispose();
                                foreach (var loaded in bitmaps)
                                {
                                    loaded.Dispose();
                                }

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
                    Client.Art.ReplaceLand(ids[i], bitmaps[i]);
                    _events.RaiseLandTileChanged(this, ids[i]);
                }

                LandTilesTileView.Invalidate();
                UpdateToolStripLabels(_selectedGraphicId);

                _changes.SetChanged(FileChangeTracker.Art, true);
            }
        }

        private void OnTextChangedInsert(object sender, EventArgs e)
        {
            Color invalidColor = _appSettings.DarkMode ? Color.OrangeRed : Color.Red;
            if (Utils.ConvertStringToInt(InsertText.Text, out int index, 0, 0x3FFF))
            {
                InsertText.ForeColor = Client.Art.IsValidLand(index) ? invalidColor : SystemColors.ControlText;
            }
            else
            {
                InsertText.ForeColor = invalidColor;
            }
        }

        private void OnKeyDownInsert(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            const int graphicIdMin = 0;
            const int graphicIdMax = 0x3FFF;

            if (!Utils.ConvertStringToInt(InsertText.Text, out int index, graphicIdMin, graphicIdMax))
            {
                return;
            }

            if (Client.Art.IsValidLand(index))
            {
                return;
            }

            LandTilesContextMenuStrip.Close();

            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Multiselect = false;
                dialog.Title = $"Choose image file to insert at 0x{index:X}";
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

                    if (!CheckLandTileSize(bitmap, Path.GetFileName(dialog.FileName)))
                    {
                        bitmap.Dispose();
                        return;
                    }

                    Client.Art.ReplaceLand(index, bitmap);

                    _events.RaiseLandTileChanged(this, index);

                    _changes.SetChanged(FileChangeTracker.Art, true);

                    if (_showFreeSlots)
                    {
                        // A slot hidden by the name filter is filled but not selected
                        if (_tileList.BinarySearch(index) >= 0)
                        {
                            SelectedGraphicId = index;
                            UpdateToolStripLabels(index);
                        }
                    }
                    else
                    {
                        bool listed = InsertIntoList(index);

                        LandTilesTileView.VirtualListSize = _tileList.Count;
                        LandTilesTileView.Invalidate();
                        if (listed)
                        {
                            SelectedGraphicId = index;
                        }
                    }
                }
            }
        }

        private async void OnClickSave(object sender, EventArgs e)
        {
            DialogResult result =
                        MessageBox.Show("Are you sure? Will take a while", "Save",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (result != DialogResult.Yes)
            {
                return;
            }

            await _saveCommand.RunAsync(this, FileType.ArtLegacyMul, path => Client.Art.Save(path), FileChangeTracker.Art);
        }

        private void OnClickExportBmp(object sender, EventArgs e)
        {
            ExportSelected(ImageFormat.Bmp);
        }

        private void OnClickExportTiff(object sender, EventArgs e)
        {
            ExportSelected(ImageFormat.Tiff);
        }

        private void OnClickExportJpg(object sender, EventArgs e)
        {
            ExportSelected(ImageFormat.Jpeg);
        }

        private void OnClickExportPng(object sender, EventArgs e)
        {
            ExportSelected(ImageFormat.Png);
        }

        private void ExportSelected(ImageFormat imageFormat)
        {
            var ids = GetSelectedGraphicIds().Where(Client.Art.IsValidLand).ToList();
            if (ids.Count == 0)
            {
                return;
            }

            if (ids.Count == 1)
            {
                ExportLandTileImage(ids[0], imageFormat);
                return;
            }

            ExportMultipleLandTileImages(ids, imageFormat);
        }

        private void ExportMultipleLandTileImages(List<int> ids, ImageFormat imageFormat)
        {
            string fileExtension = Utils.GetFileExtensionFor(imageFormat);

            foreach (int index in ids)
            {
                var landTile = Client.Art.GetLand(index);
                if (landTile is null)
                {
                    continue;
                }

                string fileName = Path.Combine(_settings.OutputPath, $"Landtile {Utils.FormatExportId(index, _appSettings)}.{fileExtension}");
                using (Bitmap bit = new Bitmap(landTile))
                {
                    bit.Save(fileName, imageFormat);
                }
            }

            FileSavedDialog.Show(FindForm(), _settings.OutputPath, $"{ids.Count} land tiles saved successfully.");
        }

        private void ExportLandTileImage(int index, ImageFormat imageFormat)
        {
            if (!Client.Art.IsValidLand(index))
            {
                return;
            }

            string fileExtension = Utils.GetFileExtensionFor(imageFormat);
            string fileName = Path.Combine(_settings.OutputPath, $"Landtile {Utils.FormatExportId(index, _appSettings)}.{fileExtension}");

            using (Bitmap bit = new Bitmap(Client.Art.GetLand(index)))
            {
                bit.Save(fileName, imageFormat);
            }

            MessageBox.Show($"Landtile saved to {fileName}", "Saved", MessageBoxButtons.OK, MessageBoxIcon.Information,
                MessageBoxDefaultButton.Button1);
        }

        private void OnClickSelectTiledata(object sender, EventArgs e)
        {
            // Carry the whole selection over, so a set of tiles picked here can be
            // edited in one go on the TileData tab.
            List<int> ids = GetSelectedGraphicIds();
            if (ids.Count > 0)
            {
                _navigator.ShowTileData(ids, true);
            }
            else if (_selectedGraphicId >= 0)
            {
                _navigator.ShowTileData(_selectedGraphicId, true);
            }
        }

        private void OnClickSelectRadarCol(object sender, EventArgs e)
        {
            if (_selectedGraphicId >= 0)
            {
                _navigator.ShowRadarColor(_selectedGraphicId, true);
            }
        }

        private void OnClickSelectTexture(object sender, EventArgs e)
        {
            if (_selectedGraphicId < 0)
            {
                return;
            }

            int textureId = Client.TileData.LandTable[_selectedGraphicId].TextureId;
            if (!_navigator.ShowTexture(textureId))
            {
                MessageBox.Show("You need to load the Textures tab first.", "Information");
            }
        }

        private void LandTilesContextMenuStrip_Opening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            int selectedCount = LandTilesTileView.SelectedIndices.Count;
            copyImageToolStripMenuItem.Enabled = _selectedGraphicId >= 0 && Client.Art.IsValidLand(_selectedGraphicId);
            pasteImageToolStripMenuItem.Enabled = selectedCount > 0 && ImageClipboard.ContainsImage();
            pasteImageToolStripMenuItem.Text = selectedCount > 1 ? $"Paste Image into {selectedCount}" : "Paste Image";
            removeToolStripMenuItem.Text = selectedCount > 1 ? $"Remove {selectedCount}" : "Remove";
            exportImageToolStripMenuItem.Text = selectedCount > 1 ? $"Export {selectedCount} Images..." : "Export Image..";
            replaceToolStripMenuItem.Text = selectedCount > 1 ? $"Replace {selectedCount}" : "Replace";
            selectInTileDataTabToolStripMenuItem.Text = selectedCount > 1
                ? $"Select {selectedCount} in TileData tab"
                : "Select in TileData tab";

            bool hasTexture = _selectedGraphicId >= 0
                && Client.TileData.LandTable[_selectedGraphicId].TextureId != 0
                && Client.Textures.TestTexture(Client.TileData.LandTable[_selectedGraphicId].TextureId);
            selectInTexturesTabToolStripMenuItem.Enabled = hasTexture;
        }

        private async void OnClick_SaveAllBmp(object sender, EventArgs e)
        {
            await ExportAllLandTiles(ImageFormat.Bmp);
        }

        private async void OnClick_SaveAllTiff(object sender, EventArgs e)
        {
            await ExportAllLandTiles(ImageFormat.Tiff);
        }

        private async void OnClick_SaveAllJpg(object sender, EventArgs e)
        {
            await ExportAllLandTiles(ImageFormat.Jpeg);
        }

        private async void OnClick_SaveAllPng(object sender, EventArgs e)
        {
            await ExportAllLandTiles(ImageFormat.Png);
        }

        private async Task ExportAllLandTiles(ImageFormat imageFormat)
        {
            string fileExtension = Utils.GetFileExtensionFor(imageFormat);

            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Select directory";
                dialog.ShowNewFolderButton = true;
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                string folder = dialog.SelectedPath;

                // All land tiles, not only the ones the name filter shows
                bool done = await _exportRunner.RunAsync(this, $"Export to {fileExtension}", _landTileMax, index =>
                {
                    if (!Client.Art.IsValidLand(index))
                    {
                        return;
                    }

                    Bitmap landTile = Client.Art.GetLand(index);
                    if (landTile is null)
                    {
                        return;
                    }

                    string fileName = Path.Combine(folder, $"Landtile {Utils.FormatExportId(index, _appSettings)}.{fileExtension}");

                    // The copy is 32bpp ARGB, which is what the encoders write; the cached art is 16bpp.
                    using (Bitmap bit = new Bitmap(landTile))
                    {
                        bit.Save(fileName, imageFormat);
                    }
                });

                if (done)
                {
                    FileSavedDialog.Show(FindForm(), folder, "All land tiles saved successfully.");
                }
            }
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

        private void LandTilesTileView_DrawItem(object sender, TileView.TileViewControl.DrawTileListItemEventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            Point itemPoint = new Point(e.Bounds.X + LandTilesTileView.TilePadding.Left, e.Bounds.Y + LandTilesTileView.TilePadding.Top);
            Size itemSize = new Size(LandTileSize, LandTileSize);
            Rectangle itemRec = new Rectangle(itemPoint, itemSize);

            GraphicsState state = e.Graphics.Save();
            try
            {
                DrawLandTile(e, itemRec);
            }
            finally
            {
                e.Graphics.Restore(state);
            }
        }

        private void DrawLandTile(TileView.TileViewControl.DrawTileListItemEventArgs e, Rectangle itemRec)
        {
            e.Graphics.SetClip(itemRec);

            var selected = LandTilesTileView.SelectedIndices.Contains(e.Index);
            if (!selected)
            {
                e.Graphics.Clear(_settings.PreviewBackgroundColor);
            }

            Bitmap bitmap = Client.Art.GetLand(_tileList[e.Index], out bool patched);

            if (bitmap == null)
            {
                itemRec.X += 5;
                itemRec.Y += 5;

                itemRec.Width -= 10;
                itemRec.Height -= 10;

                e.Graphics.FillRectangle(Brushes.Red, itemRec);
            }
            else
            {
                if (patched)
                {
                    // different background for verdata patched tiles
                    e.Graphics.FillRectangle(Brushes.LightCoral, itemRec);
                }

                e.Graphics.DrawImage(bitmap, itemRec);

                if (Client.Art.IsLandModified(_tileList[e.Index]))
                {
                    ModifiedMarker.Draw(e.Graphics, itemRec);
                }
            }
        }

        /// <summary>
        /// Resolves the current tile selection to a sorted list of graphic IDs.
        /// </summary>
        private List<int> GetSelectedGraphicIds()
        {
            var ids = new List<int>();
            foreach (int idx in LandTilesTileView.SelectedIndices)
            {
                if (idx >= 0 && idx < _tileList.Count)
                {
                    ids.Add(_tileList[idx]);
                }
            }
            ids.Sort();
            return ids;
        }

        private void LandTilesTileView_ItemSelectionChanged(object sender, ListViewItemSelectionChangedEventArgs e)
        {
            if (!e.IsSelected)
            {
                return;
            }

            if (_tileList.Count == 0)
            {
                return;
            }

            SelectedGraphicId = e.ItemIndex < 0 || e.ItemIndex >= _tileList.Count
                ? _tileList[0]
                : _tileList[e.ItemIndex];
        }

        private void ReplaceStartingFromTb_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            const int graphicIdMin = 0;
            const int graphicIdMax = 0x3FFF;

            if (!Utils.ConvertStringToInt(ReplaceStartingFromTb.Text, out int index, graphicIdMin, graphicIdMax))
            {
                return;
            }

            LandTilesContextMenuStrip.Close();

            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Multiselect = true;
                dialog.Title = $"Choose images to replace starting at 0x{index:X}";
                dialog.CheckFileExists = true;
                dialog.Filter = "Image files (*.tif;*.tiff;*.bmp;*.png)|*.tif;*.tiff;*.bmp;*.png";

                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                for (int i = 0; i < dialog.FileNames.Length; i++)
                {
                    var currentIdx = index + i;

                    if (IsIndexValid(currentIdx))
                    {
                        AddSingleLandTile(dialog.FileNames[i], currentIdx);
                    }
                }

                LandTilesTileView.VirtualListSize = _tileList.Count;
                LandTilesTileView.Invalidate();
                if (_tileList.BinarySearch(index) >= 0)
                {
                    SelectedGraphicId = index;
                }

                _changes.SetChanged(FileChangeTracker.Art, true);
            }
        }

        /// <summary>
        /// Check if it's valid index for land tile. Land tiles has fixed size 0x4000.
        /// </summary>
        /// <param name="index">Starting Index</param>
        private bool IsIndexValid(int index)
        {
            return index < 0x4000;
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
                    AddSingleLandTile(file, index);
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

            LandTilesTileView.VirtualListSize = _tileList.Count;
            LandTilesTileView.Invalidate();

            if (replacedLines.Count > 0)
            {
                _changes.SetChanged(FileChangeTracker.Art, true);
            }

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

        /// <summary>
        /// Adds a single land tile.
        /// </summary>
        /// <param name="fileName">Filename of the image to add.</param>
        /// <param name="index">Index where the land tile will be added.</param>
        private void AddSingleLandTile(string fileName, int index)
        {
            using (var bmpTemp = new Bitmap(fileName))
            {
                Bitmap bitmap = new Bitmap(bmpTemp);

                if (fileName.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase))
                {
                    bitmap = Utils.ConvertBmpAndDispose(bitmap);
                }

                if (bitmap.Width != LandTileSize || bitmap.Height != LandTileSize)
                {
                    string size = $"{bitmap.Width}x{bitmap.Height}";
                    bitmap.Dispose();
                    throw new ArgumentException($"{size}, land tiles must be {LandTileSize}x{LandTileSize}");
                }

                Client.Art.ReplaceLand(index, bitmap);

                _events.RaiseLandTileChanged(this, index);

                InsertIntoList(index);
            }
        }

        /// <summary>
        /// Land art is a fixed 44x44 block; anything else would be written out as garbage.
        /// </summary>
        private bool CheckLandTileSize(Bitmap bitmap, string source)
        {
            if (bitmap.Width == LandTileSize && bitmap.Height == LandTileSize)
            {
                return true;
            }

            MessageBox.Show(
                $"Invalid land tile dimensions!\n\n" +
                $"{source}: {bitmap.Width}x{bitmap.Height}\n" +
                $"Land tiles must be {LandTileSize}x{LandTileSize} pixels.\n\n" +
                "No changes made.",
                "Invalid Size", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        public void UpdateTileView()
        {
            LandTilesTileView.TileBorderColor = _settings.RemoveTileBorder
                ? Color.Transparent
                : Color.Gray;

            LandTilesTileView.BackColor = _settings.PreviewBackgroundColor;

            var sameFocusColor = LandTilesTileView.TileFocusColor == _settings.TileFocusColor;
            var sameSelectionColor = LandTilesTileView.TileHighlightColor == _settings.TileSelectionColor;
            if (sameFocusColor && sameSelectionColor)
            {
                return;
            }

            LandTilesTileView.TileFocusColor = _settings.TileFocusColor;
            LandTilesTileView.TileHighlightColor = _settings.TileSelectionColor;
            LandTilesTileView.Invalidate();
        }

        private void ShowFreeSlotsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            _showFreeSlots = !_showFreeSlots;
            RebuildTileList();
        }

        /// <summary>
        /// Rebuilds the id list from the valid land tiles, plus free slots and the name filter when they are on.
        /// </summary>
        private void RebuildTileList()
        {
            var prevSelected = SelectedGraphicId;

            _tileList.Clear();
            for (int i = 0; i < _landTileMax; ++i)
            {
                if (BelongsInList(i))
                {
                    _tileList.Add(i);
                }
            }

            LandTilesTileView.VirtualListSize = _tileList.Count;

            if (_tileList.Count == 0)
            {
                // Nothing matches the name filter: don't leave a hidden tile selected
                ClearSelection();
            }
            else if (prevSelected >= 0)
            {
                // we have to invalidate focus so it will scroll to item
                LandTilesTileView.FocusIndex = -1;
                SelectedGraphicId = _tileList.BinarySearch(prevSelected) >= 0 ? prevSelected : _tileList[0];
            }

            LandTilesTileView.Invalidate();
        }

        /// <summary>
        /// Whether <paramref name="id"/> is shown: a valid land tile (or any id with free slots on) whose name
        /// matches the name filter when it is on.
        /// </summary>
        private bool BelongsInList(int id)
        {
            // The name check runs first: it is a string compare, while the art check seeks the index
            if (_nameFilter.Length > 0)
            {
                LandData[] table = Client.TileData.LandTable;
                if (id >= table.Length || !SearchHelper.NameMatches(table[id].Name, _nameFilter))
                {
                    return false;
                }
            }

            return _showFreeSlots || Client.Art.IsValidLand(id);
        }

        /// <summary>
        /// Inserts <paramref name="id"/> into the sorted list unless it is there already or the name filter hides it.
        /// </summary>
        /// <returns>Whether the id is listed afterwards.</returns>
        private bool InsertIntoList(int id)
        {
            int position = _tileList.BinarySearch(id);
            if (position >= 0)
            {
                return true;
            }

            if (_nameFilter.Length > 0 && !BelongsInList(id))
            {
                return false;
            }

            _tileList.Insert(~position, id);
            return true;
        }

        /// <summary>
        /// Leaves no tile selected and clears the labels.
        /// </summary>
        private void ClearSelection()
        {
            LandTilesTileView.FocusIndex = -1;
            _selectedGraphicId = -1;
            NameLabel.Text = "Name:";
            GraphicLabel.Text = "Graphic:";
            FlagsLabel.Text = "Flags:";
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

            RebuildTileList();
        }

        /// <summary>
        /// Turns the name filter off so an id outside the filtered list can be selected.
        /// </summary>
        private void ClearNameFilterFor(int graphic)
        {
            if (_nameFilter.Length > 0 && _tileList.BinarySearch(graphic) < 0)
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
        /// otherwise selects the first matching tile.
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

        private void SearchByIdToolStripTextBox_KeyUp(object sender, KeyEventArgs e)
        {
            if (!Utils.ConvertStringToInt(searchByIdToolStripTextBox.Text, out int indexValue))
            {
                return;
            }

            const int maximumIndex = 0x3FFF;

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
            LandTilesTileView.FocusIndex = -1;
            SelectedGraphicId = indexValue;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // Copy/paste is handled here rather than as menu ShortcutKeys: a shortcut on a
            // ContextMenuStrip is processed for the whole form, which would swallow Ctrl+C/Ctrl+V in
            // every text box on every tab.
            if (keyData == (Keys.Control | Keys.C) && LandTilesTileView.Focused)
            {
                OnClickCopyImage(this, EventArgs.Empty);
                return true;
            }

            if (keyData == (Keys.Control | Keys.V) && LandTilesTileView.Focused)
            {
                OnClickPasteImage(this, EventArgs.Empty);
                return true;
            }

            if (keyData == (Keys.Control | Keys.F))
            {
                searchByNameToolStripTextBox.Focus();
                searchByNameToolStripTextBox.SelectAll();
                return true;
            }

            if (keyData == (Keys.Control | Keys.G))
            {
                searchByIdToolStripTextBox.Focus();
                searchByIdToolStripTextBox.SelectAll();
                return true;
            }

            if (keyData == Keys.F3 || keyData == (Keys.F3 | Keys.Shift))
            {
                if (searchByNameToolStripTextBox.TextBox.Focused)
                {
                    return false;
                }

                if (!string.IsNullOrEmpty(searchByNameToolStripTextBox.Text))
                {
                    SettleNameSearch();
                    if (keyData == Keys.F3)
                    {
                        SearchName(searchByNameToolStripTextBox.Text, true);
                    }
                    else
                    {
                        SearchNamePrevious(searchByNameToolStripTextBox.Text);
                    }
                }
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private bool SearchNamePrevious(string name)
        {
            var searchMethod = SearchHelper.GetSearchMethod();

            int index = _tileList.Count - 1;
            if (_selectedGraphicId >= 0)
            {
                index = _tileList.IndexOf(_selectedGraphicId) - 1;
                if (index < 0)
                {
                    index = _tileList.Count - 1;
                }
            }

            for (int i = index; i >= 0; --i)
            {
                var searchResult = searchMethod(name, Client.TileData.LandTable[_tileList[i]].Name);
                if (searchResult.HasErrors)
                {
                    break;
                }

                if (!searchResult.EntryFound)
                {
                    continue;
                }

                LandTilesTileView.FocusIndex = -1;
                SelectedGraphicId = _tileList[i];
                return true;
            }

            return false;
        }

        private void SearchByNameToolStripTextBox_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F3)
            {
                SettleNameSearch();
                if (e.Shift)
                {
                    SearchNamePrevious(searchByNameToolStripTextBox.Text);
                }
                else
                {
                    SearchName(searchByNameToolStripTextBox.Text, true);
                }
                return;
            }

            // Typing is handled by TextChanged through the debouncer; Enter runs it at once
            if (e.KeyCode == Keys.Enter)
            {
                _nameSearchDebouncer.Flush();
            }
        }

        private void SearchByNameToolStripButton_Click(object sender, EventArgs e)
        {
            SettleNameSearch();
            SearchName(searchByNameToolStripTextBox.Text, true);
        }
    }
}
