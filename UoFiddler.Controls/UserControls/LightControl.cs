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
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using Ultima;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Controls.Forms;
using UoFiddler.Controls.Helpers;

namespace UoFiddler.Controls.UserControls
{
    public partial class LightControl : UserControl, ITabCommands
    {
        private readonly UltimaClient _client;
        private readonly AppSettings _appSettings;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly AppEvents _events;
        private readonly UiMemory _uiMemory;
        private readonly TabStatusLine _status;
        private readonly SaveButtonState.Binding _saveButtonState;

        // The key UiMemory remembers this tab's export format under.
        private const string _exportFormatKey = "Light";

        public TabCommandTable Commands { get; }

        public bool SavesFiles => true;

        /// <summary>
        /// The client this control reads from.
        /// </summary>
        public UltimaClient Client => _client;

        public LightControl(UltimaClient client, AppSettings appSettings, ProfileSettings settings, FileChangeTracker changes,
            AppEvents events, UiMemory uiMemory)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);
            ArgumentNullException.ThrowIfNull(uiMemory);

            _client = client;
            _appSettings = appSettings;
            _settings = settings;
            _changes = changes;
            _events = events;
            _uiMemory = uiMemory;
            InitializeComponent();
            _reload = new DeferredReload(this, Reload);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            LandTileText.Text = _landTile.ToString();
            LightTileText.Text = _lightTile.ToString();

            Disposed += (_, _) => _ownedPreview?.Dispose();

            _status = new TabStatusLine(StatusStrip, MessageLabel);
            _saveButtonState = SaveButtonState.Bind(SaveButton, _changes, FileChangeTracker.Light);
            Disposed += (_, _) => _saveButtonState.Dispose();

            Commands = new TabCommandTable(() => listViewLights.Focused);
            Commands.Add(StandardCommands.Save, () => OnClickSave(this, EventArgs.Empty), () => _loaded, SaveButton);
            Commands.Add(StandardCommands.Export, () => ExportSelected(Utils.GetImageFormatFor(_uiMemory.GetExportFormat(_exportFormatKey))),
                HasSelection, exportImageToolStripMenuItem);
            Commands.Add(StandardCommands.Remove, () => OnClickRemove(this, EventArgs.Empty), HasSelection, removeToolStripMenuItem);
        }

        private bool _loaded;

        // The in-game preview bitmap shown in pictureBoxPreview, or null when it shows the store's light.
        private Bitmap _ownedPreview;
        private int _landTile = 0x3;
        private int _lightTile = 0x0B20;

        /// <summary>
        /// ReLoads if loaded
        /// </summary>
        private void Reload()
        {
            if (_loaded)
            {
                OnLoad(this, EventArgs.Empty);
            }
        }

        private void OnLoad(object sender, EventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            pictureBoxPreview.BackColor = _settings.PreviewBackgroundColor;
            _status.ClearMessage();

            using (new WaitCursorScope(this))
            {
                _changes.SetLoaded(FileChangeTracker.Light, true);

                listViewLights.BeginUpdate();
                try
                {
                    listViewLights.Items.Clear();
                    for (int i = 0; i < Client.Light.GetCount(); ++i)
                    {
                        if (!Client.Light.TestLight(i))
                        {
                            continue;
                        }

                        listViewLights.Items.Add(new ListViewItem(i.ToString()) { Tag = i });
                    }
                }
                finally
                {
                    listViewLights.EndUpdate();
                }

                if (listViewLights.Items.Count > 0)
                {
                    listViewLights.Items[0].Selected = true;
                    listViewLights.Items[0].EnsureVisible();
                }

                if (!_loaded)
                {
                    _events.FilePathChanged += OnFilePathChangeEvent;
                    _events.PreviewBackgroundColorChanged += OnPreviewBackgroundColorChanged;
                }

                _loaded = true;
            }
        }

        // A reload after the client files changed, held while the tab is hidden.
        private readonly DeferredReload _reload;

        private void OnFilePathChangeEvent()
        {
            _reload.Request();
        }

        private void OnPreviewBackgroundColorChanged()
        {
            pictureBoxPreview.BackColor = _settings.PreviewBackgroundColor;
            pictureBoxPreview.Invalidate();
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

        private bool HasSelection()
        {
            return GetSelectedLightId() >= 0;
        }

        private int GetSelectedLightId()
        {
            return listViewLights.SelectedItems.Count > 0 ? (int)listViewLights.SelectedItems[0].Tag : -1;
        }

        /// <summary>
        /// Shows the selected light in the preview. The in-game preview is a bitmap this control draws, so it
        /// is disposed when replaced; the plain light is the light store's and is left alone.
        /// </summary>
        private void ShowPreview()
        {
            Bitmap previous = _ownedPreview;
            Bitmap image = GetImage(out bool owned);
            pictureBoxPreview.Image = image;
            _ownedPreview = owned ? image : null;
            previous?.Dispose();
        }

        private unsafe Bitmap GetImage(out bool owned)
        {
            owned = false;

            int selectedId = GetSelectedLightId();
            if (selectedId < 0)
            {
                return null;
            }

            if (!iGPreviewToolStripMenuItem.Checked)
            {
                return Client.Light.GetLight(selectedId);
            }

            owned = true;

            var bit = new Bitmap(pictureBoxPreview.Width, pictureBoxPreview.Height);
            using (Graphics g = Graphics.FromImage(bit))
            {
                Bitmap background = Client.Art.GetLand(_landTile);
                if (background != null)
                {
                    int i = 0;
                    for (int y = -22; y <= bit.Height; y += 22)
                    {
                        int x = i % 2 == 0 ? 0 : -22;
                        for (; x <= bit.Width; x += 44)
                        {
                            g.DrawImage(background, x, y);
                        }
                        ++i;
                    }
                }

                Bitmap lightBit = Client.Art.GetStatic(_lightTile);
                if (lightBit != null)
                {
                    g.DrawImage(lightBit, (bit.Width - lightBit.Width) / 2, (bit.Height - lightBit.Height) / 2);
                }
            }

            byte[] light = Client.Light.GetRawLight(selectedId, out int lightWidth, out int lightHeight);

            if (light == null)
            {
                return bit;
            }

            BitmapData bd = bit.LockBits(new Rectangle(0, 0, bit.Width, bit.Height), ImageLockMode.ReadWrite, PixelFormat.Format24bppRgb);
            byte* imgPtr = (byte*)bd.Scan0;

            int lightStartX = (bit.Width / 2) - (lightWidth / 2);
            int lightStartY = 30 + (bit.Height / 2) - (lightHeight / 2);

            int lightEndX = lightStartX + lightWidth;
            int lightEndY = lightStartY + lightHeight;

            for (int y = 0; y < bd.Height; ++y)
            {
                for (int x = 0; x < bd.Width; ++x)
                {
                    byte b = *(imgPtr + 0);
                    byte g = *(imgPtr + 1);
                    byte r = *(imgPtr + 2);

                    double lightC = 0;

                    if (x >= lightStartX && x < lightEndX && y >= lightStartY && y < lightEndY)
                    {
                        // Light data is stored row by row, lightWidth bytes per row.
                        int offset = ((y - lightStartY) * lightWidth) + (x - lightStartX);
                        if (offset < light.Length)
                        {
                            lightC = light[offset];
                            if (lightC > 31)
                            {
                                lightC = 0;
                            }
                            else
                            {
                                lightC *= 3 / 31D;
                            }
                        }
                    }
                    r /= 3;
                    g /= 3;
                    b /= 3;
                    r = (byte)Math.Min(255, r + (r * lightC));
                    g = (byte)Math.Min(255, g + (g * lightC));
                    b = (byte)Math.Min(255, b + (b * lightC));

                    *imgPtr++ = b;
                    *imgPtr++ = g;
                    *imgPtr++ = r;
                }
                imgPtr += bd.Stride - (bd.Width * 3);
            }
            bit.UnlockBits(bd);

            return bit;
        }

        private void AfterSelect(object sender, EventArgs e)
        {
            _status.ClearMessage();
            UpdateStatusLabels();
            ShowPreview();
        }

        private void UpdateStatusLabels()
        {
            int id = GetSelectedLightId();
            if (id < 0)
            {
                IdLabel.Text = "ID:";
                SizeLabel.Text = "Size:";
                return;
            }

            IdLabel.Text = $"ID: {TabStatusLine.FormatId(id)}";
            Bitmap light = Client.Light.GetLight(id);
            SizeLabel.Text = light == null ? "Size:" : $"Size: {light.Width}x{light.Height}";
        }

        private void OnClickRemove(object sender, EventArgs e)
        {
            if (listViewLights.SelectedItems.Count == 0)
            {
                return;
            }

            var selected = listViewLights.SelectedItems[0];
            int i = (int)selected.Tag;
            DialogResult result = MessageBox.Show(string.Format("Are you sure to remove {0} (0x{0:X})", i), "Remove",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (result != DialogResult.Yes)
            {
                return;
            }

            Client.Light.Remove(i);
            listViewLights.Items.Remove(selected);
            listViewLights.Invalidate();
            _changes.SetChanged(FileChangeTracker.Light, true);
        }

        private void OnClickReplace(object sender, EventArgs e)
        {
            if (listViewLights.SelectedItems.Count == 0)
            {
                return;
            }

            using (var dialog = new OpenFileDialog())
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
                    var bitmap = new Bitmap(bmpTemp);

                    if (dialog.FileName.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase))
                    {
                        bitmap = Utils.ConvertBmpAndDispose(bitmap);
                    }

                    int i = (int)listViewLights.SelectedItems[0].Tag;

                    Client.Light.Replace(i, bitmap);

                    listViewLights.Invalidate();
                    AfterSelect(this, EventArgs.Empty);

                    _changes.SetChanged(FileChangeTracker.Light, true);
                }
            }
        }

        private void OnTextChangedInsert(object sender, EventArgs e)
        {
            Color invalidColor = _appSettings.DarkMode ? Color.OrangeRed : Color.Red;
            if (Utils.ConvertStringToInt(InsertText.Text, out int index, 0, 99))
            {
                InsertText.ForeColor = Client.Light.TestLight(index) ? invalidColor : SystemColors.ControlText;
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

            if (!Utils.ConvertStringToInt(InsertText.Text, out int index, 0, 99))
            {
                return;
            }

            if (Client.Light.TestLight(index))
            {
                return;
            }

            treeViewContextMenuStrip.Close();
            using (var dialog = new OpenFileDialog())
            {
                dialog.Multiselect = false;
                dialog.Title = string.Format("Choose image file to insert at {0} (0x{0:X})", index);
                dialog.CheckFileExists = true;
                dialog.Filter = "Image files (*.tif;*.tiff;*.bmp;*.png)|*.tif;*.tiff;*.bmp;*.png";
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                var bmp = new Bitmap(dialog.FileName);
                Client.Light.Replace(index, bmp);
                var newItem = new ListViewItem(index.ToString()) { Tag = index };
                bool done = false;
                foreach (ListViewItem item in listViewLights.Items)
                {
                    if ((int)item.Tag <= index)
                    {
                        continue;
                    }

                    listViewLights.Items.Insert(item.Index, newItem);
                    done = true;
                    break;
                }
                if (!done)
                {
                    listViewLights.Items.Add(newItem);
                }

                listViewLights.Invalidate();
                listViewLights.SelectedItems.Clear();
                newItem.Selected = true;
                newItem.EnsureVisible();
                _changes.SetChanged(FileChangeTracker.Light, true);
            }
        }

        private void OnClickSave(object sender, EventArgs e)
        {
            // Nothing unsaved: nothing is written.
            if (_saveButtonState.SkipUnchanged(_status))
            {
                return;
            }

            Client.Light.Save(_settings.OutputPath);
            _changes.SetChanged(FileChangeTracker.Light, false);
            SaveFeedback.Saved(FindForm(), _settings.OutputPath, 2);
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

        private void ExportSelectedAs(ImageFormat format)
        {
            if (ExportSelected(format))
            {
                _uiMemory.SetExportFormat(_exportFormatKey, Utils.GetFileExtensionFor(format));
            }
        }

        private bool ExportSelected(ImageFormat format)
        {
            int i = GetSelectedLightId();
            if (i < 0)
            {
                return false;
            }

            string fileName = Path.Combine(_settings.OutputPath, $"Light {Utils.FormatExportId(i, _appSettings)}.{Utils.GetFileExtensionFor(format)}");
            Client.Light.GetLight(i).Save(fileName, format);
            SaveFeedback.Exported(_status, fileName);
            return true;
        }

        private void IgPreviewClicked(object sender, EventArgs e)
        {
            iGPreviewToolStripMenuItem.Checked = !iGPreviewToolStripMenuItem.Checked;
            ShowPreview();
        }

        private void OnPictureSizeChanged(object sender, EventArgs e)
        {
            ShowPreview();
        }

        private void LandTileTextChanged(object sender, EventArgs e)
        {
            if (!_loaded)
            {
                return;
            }

            Color invalidColor = _appSettings.DarkMode ? Color.OrangeRed : Color.Red;
            if (Utils.ConvertStringToInt(LandTileText.Text, out int index, 0, 0x3FFF))
            {
                LandTileText.ForeColor = !Client.Art.IsValidLand(index) ? invalidColor : SystemColors.ControlText;
            }
            else
            {
                LandTileText.ForeColor = invalidColor;
            }
        }

        private void LandTileKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            if (!Utils.ConvertStringToInt(LandTileText.Text, out int index, 0, 0x3FFF))
            {
                return;
            }

            if (!Client.Art.IsValidLand(index))
            {
                return;
            }

            previewContextMenuStrip.Close();
            _landTile = index;
            ShowPreview();
        }

        private void LightTileTextChanged(object sender, EventArgs e)
        {
            if (!_loaded)
            {
                return;
            }

            Color invalidColor = _appSettings.DarkMode ? Color.OrangeRed : Color.Red;
            if (Utils.ConvertStringToInt(LightTileText.Text, out int index, 0, Client.Art.GetMaxItemId()))
            {
                LightTileText.ForeColor = !Client.Art.IsValidStatic(index) ? invalidColor : SystemColors.ControlText;
            }
            else
            {
                LightTileText.ForeColor = invalidColor;
            }
        }

        private void LightTileKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter ||
                !Utils.ConvertStringToInt(LightTileText.Text, out int index, 0, Client.Art.GetMaxItemId()) ||
                !Client.Art.IsValidStatic(index)
                )
            {
                return;
            }

            previewContextMenuStrip.Close();

            _lightTile = index;

            ShowPreview();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            return Commands.TryRun(keyData) || base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
