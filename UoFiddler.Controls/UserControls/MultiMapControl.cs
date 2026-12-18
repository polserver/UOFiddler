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
using System.Text;
using System.Windows.Forms;
using Ultima;
using Ultima.Gdi;
using Ultima.Imaging;
using Ultima.Maps;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Controls.Helpers;

namespace UoFiddler.Controls.UserControls
{
    public partial class MultiMapControl : UserControl, ITabCommands
    {
        private readonly UltimaClient _client;
        private readonly ProfileSettings _settings;
        private readonly AppEvents _events;
        private readonly UiMemory _uiMemory;
        private readonly TabStatusLine _status;

        private const string ExportFormatKey = "Facets";

        public TabCommandTable Commands { get; }

        public bool SavesFiles => false;

        /// <summary>
        /// The client this control reads from.
        /// </summary>
        public UltimaClient Client => _client;

        public MultiMapControl(UltimaClient client, ProfileSettings settings, AppEvents events, UiMemory uiMemory)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(events);
            ArgumentNullException.ThrowIfNull(uiMemory);

            _client = client;
            _settings = settings;
            _events = events;
            _uiMemory = uiMemory;
            InitializeComponent();
            _reload = new DeferredReload(this, Reload);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            multiMapToolStripMenuItem.Tag = -1;
            facet00ToolStripMenuItem.Tag = 0;
            facet01ToolStripMenuItem.Tag = 1;
            facet02ToolStripMenuItem.Tag = 2;
            facet03ToolStripMenuItem.Tag = 3;
            facet04ToolStripMenuItem.Tag = 4;
            facet05ToolStripMenuItem.Tag = 5;

            _status = new TabStatusLine(statusStrip1, MessageLabel);
            Commands = new TabCommandTable(() => false);
            Commands.Add(StandardCommands.Export, () => ExportMultiMapImage(Utils.GetImageFormatFor(_uiMemory.GetExportFormat(ExportFormatKey))),
                HasImage, toolStripDropDownButton3);
            UpdateImageStatus();
        }

        private bool HasImage()
        {
            return pictureBox.Image != null;
        }

        private void UpdateImageStatus()
        {
            Image image = pictureBox.Image;
            sizeToolStripStatusLabel.Text = image == null ? string.Empty : $"Size: {image.Width} x {image.Height}";
            mapToolStripStatusLabel.Text = image == null ? string.Empty : $"Map: {CheckedToString()}";
        }

        private bool _moving;
        private Point _movingPoint;

        private bool _loaded;

        /// <summary>
        /// ReLoads if loaded
        /// </summary>
        private void Reload()
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            if (!_loaded)
            {
                return;
            }

            _moving = false;
            ToolStripMenuItem strip;
            if (multiMapToolStripMenuItem.Checked)
            {
                strip = multiMapToolStripMenuItem;
            }
            else if (facet00ToolStripMenuItem.Checked)
            {
                strip = facet00ToolStripMenuItem;
            }
            else if (facet01ToolStripMenuItem.Checked)
            {
                strip = facet01ToolStripMenuItem;
            }
            else if (facet02ToolStripMenuItem.Checked)
            {
                strip = facet02ToolStripMenuItem;
            }
            else if (facet03ToolStripMenuItem.Checked)
            {
                strip = facet03ToolStripMenuItem;
            }
            else if (facet04ToolStripMenuItem.Checked)
            {
                strip = facet04ToolStripMenuItem;
            }
            else if (facet05ToolStripMenuItem.Checked)
            {
                strip = facet05ToolStripMenuItem;
            }
            else
            {
                return;
            }

            strip.Checked = false;
            ShowImage(strip, EventArgs.Empty);
        }

        private void OnResize(object sender, EventArgs e)
        {
            if (pictureBox.Image == null)
            {
                return;
            }

            DisplayScrollBars();
            SetScrollBarValues();
            pictureBox.Invalidate();
        }

        private void HandleScroll(object sender, ScrollEventArgs e)
        {
            pictureBox.Invalidate();
        }

        private void DisplayScrollBars()
        {
            hScrollBar.Enabled = pictureBox.Width <= pictureBox.Image.Width - vScrollBar.Width;
            vScrollBar.Enabled = pictureBox.Height <= pictureBox.Image.Height - hScrollBar.Height;
        }

        private void SetScrollBarValues()
        {
            vScrollBar.Minimum = 0;
            hScrollBar.Minimum = 0;
            if (pictureBox.Image.Size.Width - pictureBox.ClientSize.Width > 0)
            {
                hScrollBar.Maximum = pictureBox.Image.Size.Width - pictureBox.ClientSize.Width;
            }

            hScrollBar.LargeChange = hScrollBar.Maximum / 10;
            hScrollBar.SmallChange = hScrollBar.Maximum / 20;

            hScrollBar.Maximum += hScrollBar.LargeChange;

            if (pictureBox.Image.Size.Height - pictureBox.ClientSize.Height > 0)
            {
                vScrollBar.Maximum = pictureBox.Image.Size.Height - pictureBox.ClientSize.Height;
            }

            vScrollBar.LargeChange = vScrollBar.Maximum / 10;
            vScrollBar.SmallChange = vScrollBar.Maximum / 20;

            vScrollBar.Maximum += vScrollBar.LargeChange;
        }

        private void OnMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _moving = true;
                _movingPoint.X = e.X;
                _movingPoint.Y = e.Y;
                Cursor = Cursors.Hand;
            }
            else
            {
                _moving = false;
                Cursor = Cursors.Default;
            }
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (!_moving)
            {
                return;
            }

            if (pictureBox.Image == null)
            {
                return;
            }

            int deltaX = -1 * (e.X - _movingPoint.X);
            int deltaY = -1 * (e.Y - _movingPoint.Y);

            _movingPoint.X = e.X;
            _movingPoint.Y = e.Y;

            hScrollBar.Value = Math.Max(0, Math.Min(hScrollBar.Maximum, hScrollBar.Value + deltaX));
            vScrollBar.Value = Math.Max(0, Math.Min(vScrollBar.Maximum, vScrollBar.Value + deltaY));

            pictureBox.Invalidate();
        }

        private void OnMouseUp(object sender, MouseEventArgs e)
        {
            _moving = false;
            Cursor = Cursors.Default;
        }

        // A reload after the client files changed, held while the tab is hidden.
        private readonly DeferredReload _reload;

        private void OnFilePathChangeEvent()
        {
            _reload.Request();
        }

        private void OnClickExportBmp(object sender, EventArgs e)
        {
            ExportMultiMapImage(ImageFormat.Bmp);
        }

        private void OnClickExportTiff(object sender, EventArgs e)
        {
            ExportMultiMapImage(ImageFormat.Tiff);
        }

        private void OnClickExportJpg(object sender, EventArgs e)
        {
            ExportMultiMapImage(ImageFormat.Jpeg);
        }

        private void OnClickExportPng(object sender, EventArgs e)
        {
            ExportMultiMapImage(ImageFormat.Png);
        }

        private void OnExportDropDownOpening(object sender, EventArgs e)
        {
            bool hasImage = HasImage();
            asBmpToolStripMenuItem1.Enabled = hasImage;
            asTiffToolStripMenuItem1.Enabled = hasImage;
            asPngToolStripMenuItem.Enabled = hasImage;
            asPngToolStripMenuItem1.Enabled = hasImage;
        }

        private void ExportMultiMapImage(ImageFormat imageFormat)
        {
            if (!HasImage())
            {
                return;
            }

            string fileExtension = Utils.GetFileExtensionFor(imageFormat);
            string fileName = Path.Combine(_settings.OutputPath, $"{CheckedToString()}.{fileExtension}");

            pictureBox.Image.Save(fileName, imageFormat);

            SaveFeedback.Exported(_status, fileName);
            _uiMemory.SetExportFormat(ExportFormatKey, fileExtension);
        }

        private string CheckedToString()
        {
            if (multiMapToolStripMenuItem.Checked)
            {
                return "MultiMap";
            }

            if (facet00ToolStripMenuItem.Checked)
            {
                return "Facet00";
            }
            if (facet01ToolStripMenuItem.Checked)
            {
                return "Facet01";
            }
            if (facet02ToolStripMenuItem.Checked)
            {
                return "Facet02";
            }
            if (facet03ToolStripMenuItem.Checked)
            {
                return "Facet03";
            }
            if (facet04ToolStripMenuItem.Checked)
            {
                return "Facet04";
            }
            if (facet05ToolStripMenuItem.Checked)
            {
                return "Facet05";
            }

            return "Unk";
        }

        private void ShowImage(object sender, EventArgs e)
        {
            if (!(sender is ToolStripMenuItem strip))
            {
                return;
            }

            if (strip.Checked)
            {
                return;
            }

            using (new WaitCursorScope(this))
            {
                multiMapToolStripMenuItem.Checked =
                    facet00ToolStripMenuItem.Checked =
                    facet01ToolStripMenuItem.Checked =
                    facet02ToolStripMenuItem.Checked =
                    facet03ToolStripMenuItem.Checked =
                    facet04ToolStripMenuItem.Checked =
                    facet05ToolStripMenuItem.Checked = false;

                strip.Checked = true;

                try
                {
                    UoImage shown = (int)strip.Tag == -1
                        ? Client.MultiMaps.GetMultiMap()
                        : Client.MultiMaps.GetFacetImage((int)strip.Tag);
                    pictureBox.Image = shown.ToBitmap();

                    if (pictureBox.Image != null)
                    {
                        DisplayScrollBars();
                        SetScrollBarValues();
                    }
                }
                finally
                {
                    _status.ClearMessage();
                    UpdateImageStatus();
                }
            }
        }

        private void OnClickGenerateRLE(object sender, EventArgs e)
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Select Image to convert";
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                try
                {
                    using (new WaitCursorScope(this))
                    {
                        string path = _settings.OutputPath;
                        string fileName = Path.Combine(path, "MultiMap.rle");

                        // Disposed before the dialogs, which also releases the lock on the image file.
                        using (Bitmap bitmap = new Bitmap(dialog.FileName))
                        {
                            if (bitmap.Height != 2048 || bitmap.Width != 2560)
                            {
                                bitmap.Dispose();
                                MessageBox.Show("Invalid image height or width", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1);
                                return;
                            }

                            UoImage image = bitmap.ToUoImage(UoPixelFormat.Argb1555);
                            using (FileStream fs = new FileStream(fileName, FileMode.Create, FileAccess.Write, FileShare.Write))
                            {
                                BinaryWriter bin = new BinaryWriter(fs, Encoding.Unicode);
                                MultiMapCodec.SaveMultiMap(image, bin);
                            }
                        }

                        SaveFeedback.Saved(FindForm(), fileName);
                    }
                }
                catch (FileNotFoundException)
                {
                    MessageBox.Show("No image found", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error,
                        MessageBoxDefaultButton.Button1);
                }
            }
        }

        private void OnClickGenerateFacetFromImage(object sender, EventArgs e)
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = "Select Image to convert";
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                try
                {
                    using (new WaitCursorScope(this))
                    {
                        string path = _settings.OutputPath;
                        string fileName = Path.Combine(path, "facet.mul");
                        using (Bitmap bitmap = new Bitmap(dialog.FileName))
                        {
                            MultiMapCodec.SaveFacetImage(fileName, bitmap.ToUoImage(UoPixelFormat.Argb1555));
                        }

                        SaveFeedback.Saved(FindForm(), fileName);
                    }
                }
                catch (FileNotFoundException)
                {
                    MessageBox.Show("No image found", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error,
                        MessageBoxDefaultButton.Button1);
                }
            }
        }

        private void OnLoad(object sender, EventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            if (_loaded)
            {
                return;
            }

            multiMapToolStripMenuItem.Checked = true;
            try
            {
                pictureBox.Image = Client.MultiMaps.GetMultiMap().ToBitmap();
                if (pictureBox.Image != null)
                {
                    DisplayScrollBars();
                    SetScrollBarValues();
                }
            }
            finally
            {
                _status.ClearMessage();
                UpdateImageStatus();
            }
            _events.FilePathChanged += OnFilePathChangeEvent;
            _loaded = true;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            return Commands.TryRun(keyData) || base.ProcessCmdKey(ref msg, keyData);
        }

        private void OnPaint(object sender, PaintEventArgs e)
        {
            e.Graphics.Clear(Color.White);
            if (pictureBox.Image != null)
            {
                e.Graphics.DrawImage(pictureBox.Image,
                    e.ClipRectangle,
                    hScrollBar.Value + e.ClipRectangle.X, vScrollBar.Value + e.ClipRectangle.Y, e.ClipRectangle.Width, e.ClipRectangle.Height,
                    GraphicsUnit.Pixel);
            }
        }
    }
}
