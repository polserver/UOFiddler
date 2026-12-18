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
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Ultima;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Controls.Forms;
using UoFiddler.Controls.Helpers;

namespace UoFiddler.Controls.UserControls
{
    public partial class TexturesControl : UserControl, ITabCommands
    {
        // The key UiMemory remembers this tab's export format under.
        private const string _exportFormatKey = "Textures";

        private readonly UltimaClient _client;
        private readonly AppSettings _appSettings;
        private readonly BulkExportRunner _exportRunner = new BulkExportRunner();
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly AppEvents _events;
        private readonly TabNavigator _navigator;
        private readonly UiMemory _uiMemory;
        private readonly TabStatusLine _status;
        private readonly SaveButtonState.Binding _saveButtonState;

        /// <summary>
        /// The client this control reads from.
        /// </summary>
        public UltimaClient Client => _client;

        public TabCommandTable Commands { get; }

        public bool SavesFiles => true;

        public TexturesControl(UltimaClient client, AppSettings appSettings, ProfileSettings settings, FileChangeTracker changes,
            AppEvents events,
            TabNavigator navigator, UiMemory uiMemory)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);
            ArgumentNullException.ThrowIfNull(navigator);
            ArgumentNullException.ThrowIfNull(uiMemory);

            _client = client;
            _appSettings = appSettings;
            _settings = settings;
            _changes = changes;
            _events = events;
            _navigator = navigator;
            _uiMemory = uiMemory;
            InitializeComponent();

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            _reload = new DeferredReload(this, Reload);

            _status = new TabStatusLine(statusStrip, MessageLabel);
            _saveButtonState = SaveButtonState.Bind(SaveButton, _changes, FileChangeTracker.Texture);
            Disposed += (_, _) => _saveButtonState.Dispose();

            Commands = new TabCommandTable(() => TextureTileView.Focused);
            Commands.Add(StandardCommands.Save, () => OnClickSave(this, EventArgs.Empty), () => _loaded, SaveButton);
            Commands.Add(StandardCommands.GoToIndex, () => FocusSearchBox(searchByIdToolStripTextBox), null, searchByIdToolStripTextBox);
            Commands.Add(StandardCommands.FindName, () => FocusSearchBox(searchByIdToolStripTextBox));
            Commands.Add(StandardCommands.Export, () => ExportSelected(Utils.GetImageFormatFor(_uiMemory.GetExportFormat(_exportFormatKey))),
                HasValidSelection, exportImageToolStripMenuItem);
            Commands.Add(StandardCommands.Remove, () => OnClickRemove(this, EventArgs.Empty), HasValidSelection, removeToolStripMenuItem);
            Commands.Add(StandardCommands.Copy, () => OnClickCopyImage(this, EventArgs.Empty), CanCopyImage, copyImageToolStripMenuItem);
            Commands.Add(StandardCommands.Paste, () => OnClickPasteImage(this, EventArgs.Empty), CanPasteImage, pasteImageToolStripMenuItem);
        }

        private List<int> _textureList = new List<int>();
        private bool _showFreeSlots;
        private bool _loaded;

        // A reload after the client files changed, held while the tab is hidden.
        private readonly DeferredReload _reload;
        private int _selectedTextureId = -1;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int SelectedTextureId
        {
            get => _selectedTextureId;
            set
            {
                _selectedTextureId = value < 0 ? 0 : value;
                _status.ClearMessage();
                UpdateLabels(_selectedTextureId);
                TextureTileView.FocusIndex = _textureList.IndexOf(_selectedTextureId);
            }
        }

        internal bool SelectTexture(int textureId)
        {
            if (!_loaded)
            {
                OnLoad(this, EventArgs.Empty);
            }

            _reload.Flush();

            if (!_textureList.Contains(textureId))
            {
                return false;
            }

            TabPageNavigator.ActivateOwningTabPage(this);

            if (IsHandleCreated)
            {
                BeginInvoke(new Action(() =>
                {
                    // Reset focus index to ensure the view scrolls to the selected texture
                    TextureTileView.FocusIndex = -1;
                    SelectedTextureId = textureId;
                }));
            }
            else
            {
                TextureTileView.FocusIndex = -1;
                SelectedTextureId = textureId;
            }

            return true;
        }

        private void Reload()
        {
            if (!_loaded)
            {
                return;
            }

            _textureList = new List<int>();

            _showFreeSlots = false;
            showFreeSlotsToolStripMenuItem.Checked = false;

            _selectedTextureId = -1;
            _status.ClearMessage();

            OnLoad(this, new MyEventArgs(MyEventArgs.Types.ForceReload));
        }

        private void OnLoad(object sender, EventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            // A cross-tab Select loads the tab before its own Load event fires.
            if (_loaded && (!(e is MyEventArgs args) || args.Type != MyEventArgs.Types.ForceReload))
            {
                return;
            }

            using (new WaitCursorScope(this))
            {
                _changes.SetLoaded(FileChangeTracker.Texture, true);

                _textureList.Clear();

                int length = Client.Textures.GetIdxLength();
                for (int i = 0; i < length; ++i)
                {
                    if (Client.Textures.TestTexture(i))
                    {
                        _textureList.Add(i);
                    }
                }

                TextureTileView.VirtualListSize = _textureList.Count;

                UpdateTileView();

                if (!_loaded)
                {
                    _events.FilePathChanged += OnFilePathChangeEvent;
                    _events.TextureChanged += OnTextureChangeEvent;
                    _events.PreviewBackgroundColorChanged += OnPreviewBackgroundColorChanged;
                }

                _loaded = true;
            }
        }

        private void OnPreviewBackgroundColorChanged()
        {
            TextureTileView.BackColor = _settings.PreviewBackgroundColor;
            TextureTileView.Invalidate();
        }

        private void OnTextureChangeEvent(object sender, int index)
        {
            // A pending reload rebuilds the list from the files anyway.
            if (!_loaded || _reload.IsPending)
            {
                return;
            }

            if (ReferenceEquals(sender, this))
            {
                return;
            }

            if (Client.Textures.TestTexture(index))
            {
                bool done = false;

                for (int i = 0; i < _textureList.Count; ++i)
                {
                    if (index < _textureList[i])
                    {
                        _textureList.Insert(i, index);
                        done = true;
                        break;
                    }

                    if (index != _textureList[i])
                    {
                        continue;
                    }

                    done = true;

                    break;
                }

                if (!done)
                {
                    _textureList.Add(index);
                }
            }
            else
            {
                if (_showFreeSlots)
                {
                    return;
                }

                _textureList.Remove(index);
            }

            TextureTileView.VirtualListSize = _textureList.Count;
            TextureTileView.Invalidate();
        }

        private void OnFilePathChangeEvent()
        {
            _reload.Request();
        }

        private void OnClickFindNext(object sender, EventArgs e)
        {
            if (_showFreeSlots)
            {
                int i = _selectedTextureId > -1 ? _textureList.IndexOf(_selectedTextureId) + 1 : 0;
                for (; i < _textureList.Count; ++i)
                {
                    if (Client.Textures.TestTexture(_textureList[i]))
                    {
                        continue;
                    }

                    SelectedTextureId = _textureList[i];
                    TextureTileView.Invalidate();
                    break;
                }
            }
            else
            {
                int id, i;
                if (_selectedTextureId > -1)
                {
                    id = _selectedTextureId + 1;
                    i = _textureList.IndexOf(_selectedTextureId) + 1;
                }
                else
                {
                    id = 1;
                    i = 0;
                }

                for (; i < _textureList.Count; ++i, ++id)
                {
                    if (id >= _textureList[i])
                    {
                        continue;
                    }

                    SelectedTextureId = _textureList[i];
                    TextureTileView.Invalidate();

                    break;
                }
            }
        }

        private void OnClickRemove(object sender, EventArgs e)
        {
            var ids = GetSelectedTextureIds().Where(Client.Textures.TestTexture).ToList();
            if (ids.Count == 0)
            {
                return;
            }

            string prompt = ids.Count == 1
                ? $"Are you sure to remove 0x{ids[0]:X}"
                : $"Are you sure to remove {ids.Count} textures?";

            DialogResult result = MessageBox.Show(prompt, "Save",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (result != DialogResult.Yes)
            {
                return;
            }

            foreach (int id in ids)
            {
                Client.Textures.Remove(id);
                _events.RaiseTextureChanged(this, id);

                if (!_showFreeSlots)
                {
                    _textureList.Remove(id);
                }
            }

            TextureTileView.SelectedIndices.Clear();

            if (!_showFreeSlots)
            {
                TextureTileView.VirtualListSize = _textureList.Count;
                int moveToId = ids[0] - 1;
                SelectedTextureId = moveToId <= 0 ? 0 : moveToId; // TODO: get last index visible instead just curr -1
            }

            TextureTileView.Invalidate();

            _changes.SetChanged(FileChangeTracker.Texture, true);
        }

        private void OnClickCopyImage(object sender, EventArgs e)
        {
            // The clipboard holds one image, so a multi selection copies the focused texture.
            int id = _selectedTextureId;
            if (id < 0 || !Client.Textures.TestTexture(id))
            {
                return;
            }

            if (!ImageClipboard.TryCopy(Client.Textures.GetTexture(id), out string error))
            {
                MessageBox.Show(error, "Copy Image", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OnClickPasteImage(object sender, EventArgs e)
        {
            var ids = GetSelectedTextureIds();
            if (ids.Count == 0)
            {
                if (_selectedTextureId < 0)
                {
                    return;
                }

                ids.Add(_selectedTextureId);
            }

            using Bitmap pasted = ImageClipboard.TryPaste(out string error);
            if (pasted == null)
            {
                MessageBox.Show(error, "Paste Image", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!IsValidTextureSize(pasted))
            {
                MessageBox.Show(
                    $"Invalid texture dimensions!\n\n" +
                    $"Clipboard image: {pasted.Width}x{pasted.Height}\n" +
                    $"Textures must be 64x64 or 128x128 pixels.\n\n" +
                    "No changes made.",
                    "Invalid Size", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (ids.Count > 1)
            {
                DialogResult confirm = MessageBox.Show(
                    $"Paste this {pasted.Width}x{pasted.Height} image into {ids.Count} selected textures?",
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
                Client.Textures.Replace(id, ids.Count == 1 ? converted : (Bitmap)converted.Clone());
                _events.RaiseTextureChanged(this, id);
            }

            if (ids.Count > 1)
            {
                converted.Dispose();
            }

            TextureTileView.Invalidate();
            _changes.SetChanged(FileChangeTracker.Texture, true);
        }

        /// <summary>
        /// Texidx stores no dimensions - the client derives them from the encoded length - so a
        /// texture that is not 64x64 or 128x128 would be read back as the wrong size.
        /// </summary>
        private static bool IsValidTextureSize(Image image)
        {
            return (image.Width == 64 && image.Height == 64)
                   || (image.Width == 128 && image.Height == 128);
        }

        private void OnClickReplace(object sender, EventArgs e)
        {
            if (TextureTileView.SelectedIndices.Count > 1)
            {
                ReplaceMultipleSelected();
                return;
            }

            if (_selectedTextureId < 0)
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
                    if (!IsValidTextureSize(bmpTemp))
                    {
                        MessageBox.Show(
                            $"Invalid texture dimensions!\n\n" +
                            $"File: {Path.GetFileName(dialog.FileName)} ({bmpTemp.Width}x{bmpTemp.Height})\n" +
                            $"Textures must be 64x64 or 128x128 pixels.\n\n" +
                            "No changes made.",
                            "Invalid Size", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    Bitmap bitmap = new Bitmap(bmpTemp);

                    if (dialog.FileName.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase))
                    {
                        bitmap = Utils.ConvertBmpAndDispose(bitmap);
                    }

                    Client.Textures.Replace(_selectedTextureId, bitmap);

                    _events.RaiseTextureChanged(this, _selectedTextureId);

                    TextureTileView.Invalidate();

                    _changes.SetChanged(FileChangeTracker.Texture, true);
                }
            }
        }

        private void ReplaceMultipleSelected()
        {
            var ids = GetSelectedTextureIds();
            if (ids.Count == 0)
            {
                return;
            }

            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Multiselect = true;
                dialog.Title = $"Choose {ids.Count} image files to replace selected textures";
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
                        $"Selected {ids.Count} textures but chose {files.Length} images.\n\nNo changes made.",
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
                            bool validSize = (bmpTemp.Width == 64 && bmpTemp.Height == 64)
                                || (bmpTemp.Width == 128 && bmpTemp.Height == 128);

                            if (!validSize)
                            {
                                MessageBox.Show(
                                    $"Invalid texture dimensions!\n\n" +
                                    $"File: {Path.GetFileName(files[i])} ({bmpTemp.Width}x{bmpTemp.Height})\n" +
                                    $"Textures must be 64x64 or 128x128 pixels.\n\n" +
                                    $"No changes made.",
                                    "Invalid Size",
                                    MessageBoxButtons.OK,
                                    MessageBoxIcon.Warning);
                                return;
                            }

                            Bitmap bitmap = new Bitmap(bmpTemp);

                            if (files[i].EndsWith(".bmp", StringComparison.OrdinalIgnoreCase))
                            {
                                bitmap = Utils.ConvertBmpAndDispose(bitmap);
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
                    Client.Textures.Replace(ids[i], bitmaps[i]);
                    _events.RaiseTextureChanged(this, ids[i]);
                }

                TextureTileView.Invalidate();

                _changes.SetChanged(FileChangeTracker.Texture, true);
            }
        }

        private void OnTextChangedInsert(object sender, EventArgs e)
        {
            Color invalidColor = _appSettings.DarkMode ? Color.OrangeRed : Color.Red;
            if (Utils.ConvertStringToInt(InsertText.Text, out int index, 0, 0x3FFF))
            {
                InsertText.ForeColor = Client.Textures.TestTexture(index) ? invalidColor : SystemColors.ControlText;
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

            if (!Utils.ConvertStringToInt(InsertText.Text, out int index, 0, 0x3FFF))
            {
                return;
            }

            if (Client.Textures.TestTexture(index))
            {
                return;
            }

            contextMenuStrip.Close();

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

                using (Bitmap bmpTemp = new Bitmap(dialog.FileName))
                {
                    if ((bmpTemp.Width == 64 && bmpTemp.Height == 64) || (bmpTemp.Width == 128 && bmpTemp.Height == 128))
                    {
                        Bitmap bitmap = new Bitmap(bmpTemp);

                        if (dialog.FileName.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase))
                        {
                            bitmap = Utils.ConvertBmpAndDispose(bitmap);
                        }

                        Client.Textures.Replace(index, bitmap);

                        _events.RaiseTextureChanged(this, index);

                        bool done = false;
                        for (int i = 0; i < _textureList.Count; ++i)
                        {
                            if (index >= _textureList[i])
                            {
                                continue;
                            }

                            _textureList.Insert(i, index);

                            done = true;
                            break;
                        }

                        if (!done)
                        {
                            _textureList.Add(index);
                        }

                        TextureTileView.VirtualListSize = _textureList.Count;
                        TextureTileView.Invalidate();
                        SelectedTextureId = index;

                        _changes.SetChanged(FileChangeTracker.Texture, true);
                    }
                    else
                    {
                        MessageBox.Show("Height or Width Invalid", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error,
                            MessageBoxDefaultButton.Button1);
                    }
                }
            }
        }

        /// <summary>
        /// Writes texmaps on a worker with the forms locked, as the other tabs save. Textures have no UOP
        /// container, so the save does not go through <see cref="ClientFileSaveCommand"/>.
        /// </summary>
        private async void OnClickSave(object sender, EventArgs e)
        {
            // Nothing unsaved: nothing is written.
            if (_saveButtonState.SkipUnchanged(_status))
            {
                return;
            }

            TextureStore textures = Client.Textures;
            string outputPath = _settings.OutputPath;

            if (!await _exportRunner.RunAsync(this, "Save textures", 1, _ => textures.Save(outputPath)))
            {
                return;
            }

            _changes.SetChanged(FileChangeTracker.Texture, false);

            // texmaps.mul and texidx.mul
            SaveFeedback.Saved(FindForm(), outputPath, 2);
        }

        private void OnClickExportBmp(object sender, EventArgs e)
        {
            ExportSelectedAs(ImageFormat.Bmp);
        }

        private void OnClickExportTiff(object sender, EventArgs e)
        {
            ExportSelectedAs(ImageFormat.Tiff);
        }

        private void OnClickExportJpg(object sender, EventArgs e)
        {
            ExportSelectedAs(ImageFormat.Jpeg);
        }

        private void OnClickExportPng(object sender, EventArgs e)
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
        /// Exports the selected textures; false when none of them exists.
        /// </summary>
        private bool ExportSelected(ImageFormat imageFormat)
        {
            var ids = GetSelectedTextureIds().Where(Client.Textures.TestTexture).ToList();
            if (ids.Count == 0)
            {
                return false;
            }

            if (ids.Count == 1)
            {
                ExportTextureImage(ids[0], imageFormat);
                return true;
            }

            ExportMultipleTextureImages(ids, imageFormat);
            return true;
        }

        private bool HasValidSelection()
        {
            return GetSelectedTextureIds().Exists(Client.Textures.TestTexture);
        }

        private bool CanCopyImage()
        {
            return _selectedTextureId >= 0 && Client.Textures.TestTexture(_selectedTextureId);
        }

        private bool CanPasteImage()
        {
            return TextureTileView.SelectedIndices.Count > 0 || _selectedTextureId >= 0;
        }

        private static void FocusSearchBox(ToolStripTextBox box)
        {
            box.Focus();
            box.SelectAll();
        }

        private void ExportMultipleTextureImages(List<int> ids, ImageFormat imageFormat)
        {
            string fileExtension = Utils.GetFileExtensionFor(imageFormat);
            int written = 0;

            foreach (int index in ids)
            {
                var texture = Client.Textures.GetTexture(index);
                if (texture is null)
                {
                    continue;
                }

                string fileName = Path.Combine(_settings.OutputPath, $"Texture {Utils.FormatExportId(index, _appSettings)}.{fileExtension}");
                using (Bitmap bit = new Bitmap(texture))
                {
                    bit.Save(fileName, imageFormat);
                }

                ++written;
            }

            SaveFeedback.Saved(FindForm(), _settings.OutputPath, written);
        }

        private void ExportTextureImage(int index, ImageFormat imageFormat)
        {
            if (!Client.Textures.TestTexture(index))
            {
                return;
            }

            string fileExtension = Utils.GetFileExtensionFor(imageFormat);
            string fileName = Path.Combine(_settings.OutputPath, $"Texture {Utils.FormatExportId(index, _appSettings)}.{fileExtension}");

            using (Bitmap bit = new Bitmap(Client.Textures.GetTexture(index)))
            {
                bit.Save(fileName, imageFormat);
            }

            SaveFeedback.Exported(_status, fileName);
        }

        /// <summary>
        /// Resolves the current tile selection to a sorted list of texture IDs.
        /// </summary>
        private List<int> GetSelectedTextureIds()
        {
            var ids = new List<int>();
            foreach (int idx in TextureTileView.SelectedIndices)
            {
                if (idx >= 0 && idx < _textureList.Count)
                {
                    ids.Add(_textureList[idx]);
                }
            }
            ids.Sort();
            return ids;
        }

        private void TextureTileView_ItemSelectionChanged(object sender, ListViewItemSelectionChangedEventArgs e)
        {
            if (!e.IsSelected)
            {
                return;
            }

            if (_textureList.Count == 0)
            {
                return;
            }

            SelectedTextureId = e.ItemIndex < 0 || e.ItemIndex >= _textureList.Count
                ? _textureList[0]
                : _textureList[e.ItemIndex];
        }

        private void UpdateLabels(int graphic)
        {
            var width = Client.Textures.TestTexture(graphic) ? Client.Textures.GetTexture(graphic).Width : 0;

            GraphicLabel.Text = $"Graphic: {TabStatusLine.FormatId(graphic)} [{width}x{width}]";
        }

        private void TextureTileView_DrawItem(object sender, TileView.TileViewControl.DrawTileListItemEventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            Point itemPoint = new Point(e.Bounds.X + TextureTileView.TilePadding.Left, e.Bounds.Y + TextureTileView.TilePadding.Top);

            const int defaultTileWidth = 128;
            Size defaultTileSize = new Size(defaultTileWidth, defaultTileWidth);
            Rectangle tileRectangle = new Rectangle(itemPoint, defaultTileSize);

            GraphicsState state = e.Graphics.Save();
            try
            {
                DrawTextureTile(e, itemPoint, tileRectangle);
            }
            finally
            {
                e.Graphics.Restore(state);
            }
        }

        private void DrawTextureTile(TileView.TileViewControl.DrawTileListItemEventArgs e, Point itemPoint, Rectangle tileRectangle)
        {
            const int defaultTileWidth = 128;

            e.Graphics.SetClip(tileRectangle);

            Bitmap bitmap = Client.Textures.GetTexture(_textureList[e.Index], out bool patched);

            if (bitmap == null)
            {
                tileRectangle.X += 5;
                tileRectangle.Y += 5;

                tileRectangle.Width -= 10;
                tileRectangle.Height -= 10;

                e.Graphics.FillRectangle(Brushes.Red, tileRectangle);
            }
            else
            {
                if (patched)
                {
                    // different background for verdata patched tiles
                    e.Graphics.FillRectangle(Brushes.LightCoral, tileRectangle);
                }

                // center 64x64 instead of drawing int top left corner
                if (bitmap.Width < defaultTileWidth)
                {
                    itemPoint.Offset(bitmap.Width / 2, bitmap.Height / 2);
                }

                Rectangle textureRectangle = new Rectangle(itemPoint, new Size(bitmap.Width, bitmap.Height));
                e.Graphics.DrawImage(bitmap, textureRectangle);

                if (Client.Textures.IsModified(_textureList[e.Index]))
                {
                    ModifiedMarker.Draw(e.Graphics, tileRectangle);
                }
            }
        }

        private async void ExportAllAsBmp_Click(object sender, EventArgs e)
        {
            await ExportAllTexturesAs(ImageFormat.Bmp);
        }

        private async void ExportAllAsTiff_Click(object sender, EventArgs e)
        {
            await ExportAllTexturesAs(ImageFormat.Tiff);
        }

        private async void ExportAllAsJpeg_Click(object sender, EventArgs e)
        {
            await ExportAllTexturesAs(ImageFormat.Jpeg);
        }

        private async void ExportAllAsPng_Click(object sender, EventArgs e)
        {
            await ExportAllTexturesAs(ImageFormat.Png);
        }

        /// <summary>
        /// A format menu item's Export All: remembers the format for Ctrl+E once the export finished.
        /// </summary>
        private async Task ExportAllTexturesAs(ImageFormat imageFormat)
        {
            if (await ExportAllTextures(imageFormat))
            {
                _uiMemory.SetExportFormat(_exportFormatKey, Utils.GetFileExtensionFor(imageFormat));
            }
        }

        /// <summary>
        /// Exports every texture to a chosen folder; false when cancelled or failed.
        /// </summary>
        private async Task<bool> ExportAllTextures(ImageFormat imageFormat)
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

                int[] ids = _textureList.ToArray();
                string folder = dialog.SelectedPath;
                int written = 0;

                bool done = await _exportRunner.RunAsync(this, $"Export to {fileExtension}", ids.Length, i =>
                {
                    int index = ids[i];
                    if (!Client.Textures.TestTexture(index))
                    {
                        return;
                    }

                    Bitmap texture = Client.Textures.GetTexture(index);
                    if (texture is null)
                    {
                        return;
                    }

                    string fileName = Path.Combine(folder, $"Texture {Utils.FormatExportId(index, _appSettings)}.{fileExtension}");

                    // The copy is 32bpp ARGB, which is what the encoders write; the cached texture is 16bpp.
                    using (Bitmap bit = new Bitmap(texture))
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

        private void ReplaceStartingFrom_OnInsert(object sender, KeyEventArgs e)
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

            contextMenuStrip.Close();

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
                        AddSingleTexture(dialog.FileNames[i], currentIdx);
                    }
                }

                TextureTileView.VirtualListSize = _textureList.Count;
                TextureTileView.Invalidate();
                SelectedTextureId = index;

                _changes.SetChanged(FileChangeTracker.Texture, true);
            }
        }

        /// <summary>
        /// Check if it's valid index for texture. Textures has fixed size 0x4000.
        /// </summary>
        /// <param name="index">Starting Index</param>
        private bool IsIndexValid(int index)
        {
            return index < 0x4000;
        }

        /// <summary>
        /// Adds a single texture.
        /// </summary>
        /// <param name="fileName">Filename of the image to add.</param>
        /// <param name="index">Index where the texture will be added.</param>
        private void AddSingleTexture(string fileName, int index)
        {
            using (Bitmap bmpTemp = new Bitmap(fileName))
            {
                if ((bmpTemp.Width == 64 && bmpTemp.Height == 64) || (bmpTemp.Width == 128 && bmpTemp.Height == 128))
                {
                    Bitmap bitmap = new Bitmap(bmpTemp);

                    if (fileName.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase))
                    {
                        bitmap = Utils.ConvertBmpAndDispose(bitmap);
                    }

                    Client.Textures.Replace(index, bitmap);

                    _events.RaiseTextureChanged(this, index);

                    bool done = false;

                    for (int i = 0; i < _textureList.Count; ++i)
                    {
                        if (index > _textureList[i])
                        {
                            continue;
                        }

                        _textureList[i] = index;

                        done = true;
                        break;
                    }

                    if (!done)
                    {
                        _textureList.Add(index);
                    }
                }
                else
                {
                    MessageBox.Show("Invalid Height or Width", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error,
                        MessageBoxDefaultButton.Button1);
                }
            }
        }

        private void OnClickReplaceFromFolder(object sender, EventArgs e)
        {
            int replaced = ReplaceFromFolderRunner.Run(this, IsIndexValid, ReplaceTextureFromFile, "Texture ");

            TextureTileView.VirtualListSize = _textureList.Count;
            TextureTileView.Invalidate();

            if (replaced > 0)
            {
                _changes.SetChanged(FileChangeTracker.Texture, true);
            }

            if (_selectedTextureId >= 0)
            {
                UpdateLabels(_selectedTextureId);
            }
        }

        /// <summary>
        /// Replaces one texture from an image file; throws <see cref="ArgumentException"/> when the size does not fit.
        /// </summary>
        private void ReplaceTextureFromFile(string fileName, int index)
        {
            using (Bitmap bmpTemp = new Bitmap(fileName))
            {
                if (!IsValidTextureSize(bmpTemp))
                {
                    throw new ArgumentException($"{bmpTemp.Width}x{bmpTemp.Height}, textures must be 64x64 or 128x128");
                }

                Bitmap bitmap = new Bitmap(bmpTemp);

                if (fileName.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase))
                {
                    bitmap = Utils.ConvertBmpAndDispose(bitmap);
                }

                Client.Textures.Replace(index, bitmap);
            }

            _events.RaiseTextureChanged(this, index);

            int position = _textureList.BinarySearch(index);
            if (position < 0)
            {
                _textureList.Insert(~position, index);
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

        public void UpdateTileView()
        {
            TextureTileView.TileBorderColor = _settings.RemoveTileBorder
                ? Color.Transparent
                : Color.Gray;

            TextureTileView.BackColor = _settings.PreviewBackgroundColor;

            var sameFocusColor = TextureTileView.TileFocusColor == _settings.TileFocusColor;
            var sameSelectionColor = TextureTileView.TileHighlightColor == _settings.TileSelectionColor;
            if (sameFocusColor && sameSelectionColor)
            {
                return;
            }

            TextureTileView.TileFocusColor = _settings.TileFocusColor;
            TextureTileView.TileHighlightColor = _settings.TileSelectionColor;
            TextureTileView.Invalidate();
        }

        private void ShowFreeSlotsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            _showFreeSlots = !_showFreeSlots;

            if (_showFreeSlots)
            {
                int length = Client.Textures.GetIdxLength();
                for (int j = 0; j < length; ++j)
                {
                    if (_textureList.Count > j)
                    {
                        if (_textureList[j] != j)
                        {
                            _textureList.Insert(j, j);
                        }
                    }
                    else
                    {
                        _textureList.Insert(j, j);
                    }
                }

                var prevSelected = SelectedTextureId;

                TextureTileView.VirtualListSize = _textureList.Count;

                if (prevSelected >= 0)
                {
                    SelectedTextureId = prevSelected;
                }

                TextureTileView.Invalidate();
            }
            else
            {
                Reload();
            }
        }

        private void OnClickSelectInLandTiles(object sender, EventArgs e)
        {
            if (_selectedTextureId < 0)
            {
                return;
            }

            if (!_navigator.ShowLandTile(_selectedTextureId))
            {
                MessageBox.Show("You need to load the Land Tiles tab first.", "Information");
            }
        }

        // Keys are routed here rather than set as menu ShortcutKeys: a shortcut on a ContextMenuStrip is
        // processed for the whole form, which would swallow Ctrl+C/Ctrl+V in every text box on every tab.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            return Commands.TryRun(keyData) || base.ProcessCmdKey(ref msg, keyData);
        }

        private void contextMenuStrip_Opening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            int selectedCount = TextureTileView.SelectedIndices.Count;
            copyImageToolStripMenuItem.Enabled = CanCopyImage();
            pasteImageToolStripMenuItem.Enabled = selectedCount > 0 && ImageClipboard.ContainsImage();
            pasteImageToolStripMenuItem.Text = selectedCount > 1 ? $"Paste Image into {selectedCount}" : "Paste Image";
            removeToolStripMenuItem.Text = selectedCount > 1 ? $"Remove {selectedCount}" : "Remove";
            exportImageToolStripMenuItem.Text = selectedCount > 1 ? $"Export {selectedCount} Images" : "Export Image";
            replaceToolStripMenuItem.Text = selectedCount > 1 ? $"Replace {selectedCount}..." : "Replace...";

            bool hasLandTile = _selectedTextureId >= 0
                && _selectedTextureId < 0x4000
                && Client.Art.IsValidLand(_selectedTextureId);
            selectInLandTilesTabToolStripMenuItem.Enabled = hasLandTile;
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

            var maximumIndex = Client.Textures.GetIdxLength();

            if (indexValue < 0)
            {
                indexValue = 0;
            }

            if (indexValue > maximumIndex)
            {
                indexValue = maximumIndex;
            }

            // we have to invalidate focus so it will scroll to item
            TextureTileView.FocusIndex = -1;
            SelectedTextureId = indexValue;
        }
    }
}
