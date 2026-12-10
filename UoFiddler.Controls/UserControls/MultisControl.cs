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
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Xml;
using Ultima;
using Ultima.Uop;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Forms;
using UoFiddler.Controls.Helpers;

namespace UoFiddler.Controls.UserControls
{
    public partial class MultisControl : UserControl
    {
        private readonly UltimaClient _client;
        private readonly AppSettings _appSettings;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;

        /// <summary>
        /// The client this control reads from.
        /// </summary>
        public UltimaClient Client => _client;

        private readonly string _multiXmlFileName;
        private readonly XmlDocument _xmlDocument;
        private readonly XmlElement _xmlElementMultis;
        private readonly AppEvents _events;

        public MultisControl(UltimaClient client, AppPaths paths, AppSettings appSettings, ProfileSettings settings,
            FileChangeTracker changes, AppEvents events)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(paths);
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);

            _client = client;
            _appSettings = appSettings;
            _settings = settings;
            _changes = changes;
            _events = events;
            _multiXmlFileName = Path.Combine(paths.AppDataPath, "Multilist.xml");
            InitializeComponent();
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            _refMarker = this;

            ApplyDarkModeIfNeeded();

            if (!File.Exists(_multiXmlFileName))
            {
                return;
            }

            _xmlDocument = new XmlDocument();
            _xmlDocument.Load(_multiXmlFileName);
            _xmlElementMultis = _xmlDocument["Multis"];
        }

        private bool _loaded;
        private bool _showFreeSlots;
        private readonly MultisControl _refMarker;

        // Virtual ListView backing: row index → multi id. _mulIds includes both
        // present and (when _showFreeSlots is on) empty slots; emptiness is
        // resolved at draw time via MultiStore.GetComponents.
        private int[] _mulIds = Array.Empty<int>();
        private int[] _uopIds = Array.Empty<int>();

        private int GetSelectedMulId()
        {
            return listViewMulti.SelectedIndices.Count > 0 && listViewMulti.SelectedIndices[0] < _mulIds.Length
                ? _mulIds[listViewMulti.SelectedIndices[0]]
                : -1;
        }

        private int GetSelectedUopId()
        {
            return listViewUop.SelectedIndices.Count > 0 && listViewUop.SelectedIndices[0] < _uopIds.Length
                ? _uopIds[listViewUop.SelectedIndices[0]]
                : -1;
        }

        private void OnRetrieveMultiVirtualItem(object sender, RetrieveVirtualItemEventArgs e)
        {
            if ((uint)e.ItemIndex >= (uint)_mulIds.Length)
            {
                e.Item = new ListViewItem(string.Empty);
                return;
            }

            int id = _mulIds[e.ItemIndex];
            // Special-case the "missing UOP file" placeholder row (id == -1).
            if (id < 0)
            {
                e.Item = new ListViewItem("multicollection.uop not found or path is not set.") { Tag = -1 };
                return;
            }

            var lvi = new ListViewItem(BuildNodeLabel(id))
            {
                Tag = id,
                ToolTipText = BuildToolTip(id)
            };
            if (_showFreeSlots && Client.Multis.GetComponents(id) == MultiComponentList.Empty)
            {
                lvi.ForeColor = Color.Red;
            }
            e.Item = lvi;
        }

        private void OnRetrieveUopVirtualItem(object sender, RetrieveVirtualItemEventArgs e)
        {
            if ((uint)e.ItemIndex >= (uint)_uopIds.Length)
            {
                e.Item = new ListViewItem(string.Empty);
                return;
            }

            int id = _uopIds[e.ItemIndex];
            if (id < 0)
            {
                e.Item = new ListViewItem("multicollection.uop not found or path is not set.") { Tag = -1 };
                return;
            }

            e.Item = new ListViewItem(BuildNodeLabel(id))
            {
                Tag = id,
                ToolTipText = BuildToolTip(id)
            };
        }

        private string BuildToolTip(int id)
        {
            if (_xmlElementMultis == null)
            {
                return null;
            }
            string name = "";
            foreach (XmlNode xMultiNode in _xmlElementMultis.SelectNodes("/Multis/Multi[@id='" + id + "']"))
            {
                name = xMultiNode.Attributes["name"].Value;
            }
            string tooltipText = null;
            foreach (XmlNode xMultiNode in _xmlElementMultis.SelectNodes("/Multis/ToolTip[@id='" + id + "']"))
            {
                tooltipText = xMultiNode.Attributes["text"].Value;
            }
            if (tooltipText != null)
            {
                return name + "\r\n" + tooltipText;
            }
            return name;
        }

        private void SelectMulRow(int rowPos)
        {
            listViewMulti.SelectedIndices.Clear();
            if ((uint)rowPos < (uint)_mulIds.Length)
            {
                listViewMulti.SelectedIndices.Add(rowPos);
                listViewMulti.EnsureVisible(rowPos);
                listViewMulti.FocusedItem = listViewMulti.Items[rowPos];
            }
        }

        private void SelectUopRow(int rowPos)
        {
            listViewUop.SelectedIndices.Clear();
            if ((uint)rowPos < (uint)_uopIds.Length)
            {
                listViewUop.SelectedIndices.Add(rowPos);
                listViewUop.EnsureVisible(rowPos);
                listViewUop.FocusedItem = listViewUop.Items[rowPos];
            }
        }
        private bool _useTransparencyForPng = true;
        private bool _previewFitMode = true;
        private Bitmap _mulBitmap;
        private Bitmap _uopBitmap;
        private bool _mulSelectPending;
        private bool _uopSelectPending;
        private Panel _redrawSuspendedPanel;
        private bool _isPanning;
        private Point _panStartScreen;
        private double _zoomLevel = 1.0;
        private const double _zoomFactor = 1.25;
        private const double _zoomMin = 0.25;
        private const double _zoomMax = 2.0;
        private string _mulStatusBase = string.Empty;
        private string _uopStatusBase = string.Empty;
        private MouseWheelFilter _mouseWheelFilter;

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

        private string BuildNodeLabel(int i)
        {
            if (_xmlDocument == null)
            {
                return string.Format("{0,5} (0x{0:X})", i);
            }

            XmlNodeList xMultiNodeList = _xmlElementMultis.SelectNodes("/Multis/Multi[@id='" + i + "']");
            string name = "";
            foreach (XmlNode xMultiNode in xMultiNodeList)
            {
                name = xMultiNode.Attributes["name"].Value;
            }

            return $"{i,5} (0x{i:X}) {name}";
        }

        private void ApplyDarkModeIfNeeded()
        {
            if (_appSettings.DarkMode)
            {
                Color tabBg = Color.FromArgb(32, 32, 32);
                TabPage[] tabPages = { tabPage5, tabPage6, tabPageMul, tabPageUop, tabPageUopPreview, tabPageUopComponents };
                foreach (var tp in tabPages)
                {
                    tp.UseVisualStyleBackColor = false;
                    tp.BackColor = tabBg;
                }

                // WinForms dark mode draws a nested TabControl's headers light when its handle is
                // created along with the form; created after load (like the uop one) it is dark.
                // OnLoad shows it again.
                tabControl3.Visible = false;
            }

            ApplyPreviewBackgroundColor();
            _events.PreviewBackgroundColorChanged += ApplyPreviewBackgroundColor;
        }

        private void ApplyPreviewBackgroundColor()
        {
            MultiPictureBox.BackColor = _settings.PreviewBackgroundColor;
            UopPictureBox.BackColor = _settings.PreviewBackgroundColor;
        }

        private void OnLoad(object sender, EventArgs e)
        {
            if (IsAncestorSiteInDesignMode || FormsDesignerHelper.IsInDesignMode())
            {
                return;
            }

            if (!tabControl3.Visible)
            {
                BeginInvoke(() => tabControl3.Visible = true);
            }

            using (new WaitCursorScope(this))
            {
                _changes.SetLoaded(FileChangeTracker.TileData, true);
                _changes.SetLoaded(FileChangeTracker.Art, true);
                _changes.SetLoaded(FileChangeTracker.Multis, true);
                _changes.SetLoaded(FileChangeTracker.Hues, true);

                RebuildMulIds(includeEmpty: false);

                if (_mulIds.Length > 0)
                {
                    SelectMulRow(0);
                }

                if (!_loaded)
                {
                    _events.FilePathChanged += OnFilePathChangeEvent;
                    _events.MultiChanged += OnMultiChangeEvent;
                    _events.PreviewBackgroundColorChanged += OnPreviewBackgroundColorChanged;
                }

                _loaded = true;

                LoadUopTree();
            }
        }

        private void OnFilePathChangeEvent()
        {
            Client.Multis.ReloadUop();
            Reload();
        }

        private void OnPreviewBackgroundColorChanged()
        {
            MultiPictureBox.BackColor = _settings.PreviewBackgroundColor;
            UopPictureBox.BackColor = _settings.PreviewBackgroundColor;
        }

        private void OnMultiChangeEvent(object sender, int id)
        {
            if (!_loaded)
            {
                return;
            }

            if (sender.Equals(this))
            {
                return;
            }

            MultiComponentList multi = Client.Multis.GetComponents(id);
            if (multi == MultiComponentList.Empty)
            {
                return;
            }

            int existing = Array.IndexOf(_mulIds, id);
            if (existing >= 0)
            {
                // Already in the list — just repaint the row (text might depend
                // on XML lookups that could now resolve differently).
                listViewMulti.RedrawItems(existing, existing, false);
                if (listViewMulti.SelectedIndices.Count > 0 && listViewMulti.SelectedIndices[0] == existing)
                {
                    AfterSelect_Multi(this, EventArgs.Empty);
                }
                return;
            }

            // Find insertion point to keep the list sorted by id.
            int insertAt = _mulIds.Length;
            for (int i = 0; i < _mulIds.Length; ++i)
            {
                if (id < _mulIds[i])
                {
                    insertAt = i;
                    break;
                }
            }

            var next = new int[_mulIds.Length + 1];
            Array.Copy(_mulIds, 0, next, 0, insertAt);
            next[insertAt] = id;
            Array.Copy(_mulIds, insertAt, next, insertAt + 1, _mulIds.Length - insertAt);
            _mulIds = next;
            listViewMulti.VirtualListSize = _mulIds.Length;
            listViewMulti.Invalidate();
        }

        public void ChangeMulti(int id, MultiComponentList multi)
        {
            if (multi == MultiComponentList.Empty)
            {
                return;
            }

            int pos = Array.IndexOf(_refMarker._mulIds, id);
            if (pos < 0)
            {
                // Not yet in the list — insert sorted.
                _refMarker.OnMultiChangeEvent(null, id);
                pos = Array.IndexOf(_refMarker._mulIds, id);
                if (pos < 0)
                {
                    return;
                }
            }

            _refMarker.SelectMulRow(pos);
            _refMarker.AfterSelect_Multi(this, EventArgs.Empty);
            _events.RaiseMultiChanged(this, id);
        }

        // A virtual ListView raises SelectedIndexChanged twice per click (deselect, then select).
        // Defer to one update so the empty in-between state never reaches the preview.
        private void OnMulSelectionChanged(object sender, EventArgs e)
        {
            if (_mulSelectPending)
            {
                return;
            }

            _mulSelectPending = true;
            BeginInvoke(() =>
            {
                if (_mulSelectPending && !IsDisposed)
                {
                    AfterSelect_Multi(this, EventArgs.Empty);
                }
            });
        }

        private void AfterSelect_Multi(object sender, EventArgs e)
        {
            _mulSelectPending = false;
            int id = GetSelectedMulId();
            MultiComponentList multi = id >= 0 ? Client.Multis.GetComponents(id) : MultiComponentList.Empty;
            if (multi == MultiComponentList.Empty)
            {
                HeightChangeMulti.Maximum = 0;
                toolTip.SetToolTip(HeightChangeMulti, "MaxHeight: 0");
                SetMulStatus("Size: 0,0 MaxHeight: 0 MultiRegion: 0,0,0,0");
            }
            else
            {
                HeightChangeMulti.Maximum = multi.MaxHeight;
                toolTip.SetToolTip(HeightChangeMulti,
                    $"MaxHeight: {HeightChangeMulti.Maximum - HeightChangeMulti.Value}");
                SetMulStatus($"Size: {multi.Width},{multi.Height} MaxHeight: {multi.MaxHeight} MultiRegion: {multi.Min.X},{multi.Min.Y},{multi.Max.X},{multi.Max.Y} Surface: {multi.Surface}");
            }
            ChangeComponentList(multi);
            RefreshMulBitmap();
            UpdateMulPictureBox();
        }

        private void RefreshMulBitmap()
        {
            _mulBitmap?.Dispose();
            _mulBitmap = null;
            int id = GetSelectedMulId();
            if (id >= 0)
            {
                MultiComponentList multi = Client.Multis.GetComponents(id);
                if (multi != MultiComponentList.Empty)
                {
                    int h = HeightChangeMulti.Maximum - HeightChangeMulti.Value;
                    _mulBitmap = multi.GetImage(h);
                }
            }
        }

        private void RebuildMulIds(bool includeEmpty)
        {
            var ids = new List<int>(MultiStore.MaximumMultiIndex);
            for (int i = 0; i < MultiStore.MaximumMultiIndex; ++i)
            {
                if (includeEmpty || Client.Multis.GetComponents(i) != MultiComponentList.Empty)
                {
                    ids.Add(i);
                }
            }
            _mulIds = ids.ToArray();
            listViewMulti.VirtualListSize = _mulIds.Length;
            listViewMulti.Invalidate();
        }

        private void UpdateMulPictureBox()
        {
            WithoutPanelRedraw(panelMultiScroll, () =>
            {
                if (_previewFitMode || _mulBitmap == null)
                {
                    MultiPictureBox.Dock = DockStyle.Fill;
                    MultiPictureBox.Cursor = Cursors.Default;
                }
                else
                {
                    MultiPictureBox.Dock = DockStyle.None;
                    CenterPictureBox(MultiPictureBox, panelMultiScroll, GetZoomedSize(_mulBitmap.Size));
                    MultiPictureBox.Cursor = Cursors.Hand;
                }
            });
            MultiPictureBox.Invalidate();
        }

        private const int _wmSetRedraw = 0x000B;
        private const uint _rdwInvalidate = 0x0001;
        private const uint _rdwErase = 0x0004;
        private const uint _rdwAllChildren = 0x0080;
        private const uint _rdwFrame = 0x0400;

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);

        // Moving and resizing the preview takes several window moves (dock, size, location, panel
        // auto-scroll), and each one shows on screen. Hold the panel's redraw until all are done.
        private void WithoutPanelRedraw(Panel panel, Action change)
        {
            if (!panel.IsHandleCreated || _redrawSuspendedPanel == panel)
            {
                change();
                return;
            }

            _redrawSuspendedPanel = panel;
            SendMessage(panel.Handle, _wmSetRedraw, IntPtr.Zero, IntPtr.Zero);
            try
            {
                change();
            }
            finally
            {
                SendMessage(panel.Handle, _wmSetRedraw, new IntPtr(1), IntPtr.Zero);
                _redrawSuspendedPanel = null;
                RedrawWindow(panel.Handle, IntPtr.Zero, IntPtr.Zero, _rdwInvalidate | _rdwErase | _rdwAllChildren | _rdwFrame);
            }
        }

        private void OnPaint_MultiPic(object sender, PaintEventArgs e)
        {
            if (_mulBitmap == null)
            {
                e.Graphics.Clear(MultiPictureBox.BackColor);
                return;
            }

            if (_previewFitMode)
            {
                DrawFit(e.Graphics, _mulBitmap, MultiPictureBox.Size);
            }
            else
            {
                e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                e.Graphics.DrawImage(_mulBitmap, 0, 0, MultiPictureBox.Width, MultiPictureBox.Height);
            }
        }

        private static void DrawFit(Graphics g, Bitmap bmp, Size box)
        {
            Point location = Point.Empty;
            Rectangle destRect;
            if (bmp.Height < box.Height && bmp.Width < box.Width)
            {
                location.X = (box.Width - bmp.Width) / 2;
                location.Y = (box.Height - bmp.Height) / 2;
                destRect = new Rectangle(location, bmp.Size);
            }
            else if (bmp.Height < box.Height)
            {
                location.Y = (box.Height - bmp.Height) / 2;
                destRect = bmp.Width > box.Width
                    ? new Rectangle(location, new Size(box.Width, bmp.Height))
                    : new Rectangle(location, bmp.Size);
            }
            else if (bmp.Width < box.Width)
            {
                location.X = (box.Width - bmp.Width) / 2;
                destRect = bmp.Height > box.Height
                    ? new Rectangle(location, new Size(bmp.Width, box.Height))
                    : new Rectangle(location, bmp.Size);
            }
            else
            {
                destRect = new Rectangle(Point.Empty, box);
            }

            g.DrawImage(bmp, destRect, 0, 0, bmp.Width, bmp.Height, GraphicsUnit.Pixel);
        }

        private void OnValue_HeightChangeMulti(object sender, EventArgs e)
        {
            toolTip.SetToolTip(HeightChangeMulti, $"MaxHeight: {HeightChangeMulti.Maximum - HeightChangeMulti.Value}");
            RefreshMulBitmap();
            UpdateMulPictureBox();
        }

        private void ChangeComponentList(MultiComponentList multi)
        {
            MultiComponentBox.Clear();
            if (multi == MultiComponentList.Empty)
            {
                return;
            }

            bool isUohsa = Client.Art.IsUOAHS();
            for (int x = 0; x < multi.Width; ++x)
            {
                for (int y = 0; y < multi.Height; ++y)
                {
                    foreach (var mTile in multi.Tiles[x][y])
                    {
                        MultiComponentBox.AppendText(
                            isUohsa
                                ? $"0x{mTile.Id:X4} {x,3} {y,3} {mTile.Z,2} {mTile.Flag,2} {mTile.Unk1,2}\n"
                                : $"0x{mTile.Id:X4} {x,3} {y,3} {mTile.Z,2} {mTile.Flag,2}\n");
                    }
                }
            }
        }

        private void Extract_Image_ClickBmp(object sender, EventArgs e)
        {
            ExtractMultiImage(ImageFormat.Bmp, _settings.PreviewBackgroundColor);
        }

        private void Extract_Image_ClickTiff(object sender, EventArgs e)
        {
            ExtractMultiImage(ImageFormat.Tiff, _settings.PreviewBackgroundColor);
        }

        private void Extract_Image_ClickJpg(object sender, EventArgs e)
        {
            ExtractMultiImage(ImageFormat.Jpeg, _settings.PreviewBackgroundColor);
        }

        private void Extract_Image_ClickPng(object sender, EventArgs e)
        {
            ExtractMultiImage(ImageFormat.Png, _useTransparencyForPng ? Color.Transparent : _settings.PreviewBackgroundColor);
        }

        private void ExtractMultiImage(ImageFormat imageFormat, Color backgroundColor)
        {
            if (_mulBitmap == null)
            {
                return;
            }

            string fileExtension = Utils.GetFileExtensionFor(imageFormat);
            string floorSuffix = HeightChangeMulti.Value > 0 ? $"_Z{HeightChangeMulti.Value:000}" : string.Empty;
            string fileName = Path.Combine(_settings.OutputPath, $"Multi {Utils.FormatExportId(GetSelectedMulId(), _appSettings)}{floorSuffix}.{fileExtension}");
            SaveImage(_mulBitmap, fileName, imageFormat, backgroundColor);
            FileSavedDialog.Show(FindForm(), fileName, "Multi saved successfully.");
        }

        private static void SaveImage(Image sourceImage, string fileName, ImageFormat imageFormat, Color backgroundColor)
        {
            using (Bitmap newBitmap = new Bitmap(sourceImage.Width, sourceImage.Height))
            using (Graphics newGraph = Graphics.FromImage(newBitmap))
            {
                newGraph.Clear(backgroundColor);
                newGraph.DrawImage(sourceImage, new Point(0, 0));
                newGraph.Save();

                newBitmap.Save(fileName, imageFormat);
            }
        }

        private void OnClickFreeSlots(object sender, EventArgs e)
        {
            _showFreeSlots = !_showFreeSlots;
            RebuildMulIds(includeEmpty: _showFreeSlots);
        }

        private void OnExportTextFile(object sender, EventArgs e)
        {
            int id = GetSelectedMulId();
            if (id < 0)
            {
                return;
            }

            MultiComponentList multi = Client.Multis.GetComponents(id);
            if (multi == MultiComponentList.Empty)
            {
                return;
            }

            string path = _settings.OutputPath;
            string fileName = Path.Combine(path, $"Multi {Utils.FormatExportId(id, _appSettings)}.txt");
            multi.ExportToTextFile(fileName);

            FileSavedDialog.Show(FindForm(), fileName, "Multi saved successfully.");
        }

        private void OnExportWscFile(object sender, EventArgs e)
        {
            int id = GetSelectedMulId();
            if (id < 0)
            {
                return;
            }

            MultiComponentList multi = Client.Multis.GetComponents(id);
            if (multi == MultiComponentList.Empty)
            {
                return;
            }

            string path = _settings.OutputPath;
            string fileName = Path.Combine(path, $"Multi {Utils.FormatExportId(id, _appSettings)}.wsc");
            multi.ExportToWscFile(fileName);

            FileSavedDialog.Show(FindForm(), fileName, "Multi saved successfully.");
        }

        private void OnExportUOAFile(object sender, EventArgs e)
        {
            int id = GetSelectedMulId();
            if (id < 0)
            {
                return;
            }

            MultiComponentList multi = Client.Multis.GetComponents(id);
            if (multi == MultiComponentList.Empty)
            {
                return;
            }

            string path = _settings.OutputPath;
            string fileName = Path.Combine(path, $"Multi {Utils.FormatExportId(id, _appSettings)}.uoa");
            multi.ExportToUOAFile(fileName);

            FileSavedDialog.Show(FindForm(), fileName, "Multi saved successfully.");
        }

        private void OnClickSave(object sender, EventArgs e)
        {
            ClientFileSaveCommand.Run(this, Client, _settings, _changes, FileType.MultiCollection, Client.Multis.Save, FileChangeTracker.Multis);
        }

        private void OnClickRemove(object sender, EventArgs e)
        {
            int id = GetSelectedMulId();
            if (id < 0)
            {
                return;
            }

            MultiComponentList multi = Client.Multis.GetComponents(id);
            if (multi == MultiComponentList.Empty)
            {
                return;
            }
            DialogResult result = MessageBox.Show(string.Format("Are you sure to remove {0} (0x{0:X})", id), "Remove",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
            if (result != DialogResult.Yes)
            {
                return;
            }

            Client.Multis.Remove(id);
            int pos = Array.IndexOf(_mulIds, id);
            if (pos >= 0)
            {
                var next = new int[_mulIds.Length - 1];
                Array.Copy(_mulIds, 0, next, 0, pos);
                Array.Copy(_mulIds, pos + 1, next, pos, _mulIds.Length - pos - 1);
                _mulIds = next;
                listViewMulti.VirtualListSize = _mulIds.Length;
                listViewMulti.Invalidate();
            }
            _changes.SetChanged(FileChangeTracker.Multis, true);
            _events.RaiseMultiChanged(this, id);
        }

        private void OnClickImport(object sender, EventArgs e)
        {
            int id = GetSelectedMulId();
            if (id < 0)
            {
                return;
            }
            MultiComponentList multi = Client.Multis.GetComponents(id);
            if (multi != MultiComponentList.Empty)
            {
                DialogResult result = MessageBox.Show(string.Format("Are you sure to replace {0} (0x{0:X})", id),
                    "Import", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (result != DialogResult.Yes)
                {
                    return;
                }
            }

            using (var dialog = new MultiImportForm(Client, id, ChangeMulti, _changes))
            {
                dialog.TopMost = true;
                dialog.ShowDialog();
            }
        }

        private void OnClick_SaveAllBmp(object sender, EventArgs e)
        {
            ExportAllMultis(ImageFormat.Bmp, _settings.PreviewBackgroundColor);
        }

        private void OnClick_SaveAllTiff(object sender, EventArgs e)
        {
            ExportAllMultis(ImageFormat.Tiff, _settings.PreviewBackgroundColor);
        }

        private void OnClick_SaveAllJpg(object sender, EventArgs e)
        {
            ExportAllMultis(ImageFormat.Jpeg, _settings.PreviewBackgroundColor);
        }

        private void OnClick_SaveAllPng(object sender, EventArgs e)
        {
            ExportAllMultis(ImageFormat.Png, _useTransparencyForPng ? Color.Transparent : _settings.PreviewBackgroundColor);
        }

        private void ExportAllMultis(ImageFormat imageFormat, Color backgroundColor)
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

                for (int i = 0; i < _refMarker._mulIds.Length; i++)
                {
                    int index = _refMarker._mulIds[i];
                    if (index < 0)
                    {
                        continue;
                    }

                    const int maximumMultiHeight = 127;
                    string fileName = Path.Combine(dialog.SelectedPath, $"Multi {Utils.FormatExportId(index, _appSettings)}.{fileExtension}");

                    using (Bitmap multiBitmap = Client.Multis.GetComponents(index)?.GetImage(maximumMultiHeight))
                    {
                        if (multiBitmap != null)
                        {
                            SaveImage(multiBitmap, fileName, imageFormat, backgroundColor);
                        }
                    }
                }

                FileSavedDialog.Show(FindForm(), dialog.SelectedPath, "All Multis saved successfully.");
            }
        }

        private void OnClick_SaveAllText(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Select directory";
                dialog.ShowNewFolderButton = true;
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                for (int i = 0; i < _refMarker._mulIds.Length; ++i)
                {
                    int index = _refMarker._mulIds[i];
                    if (index < 0)
                    {
                        continue;
                    }

                    MultiComponentList multi = Client.Multis.GetComponents(index);
                    if (multi == MultiComponentList.Empty)
                    {
                        continue;
                    }

                    string fileName = Path.Combine(dialog.SelectedPath, $"Multi {Utils.FormatExportId(index, _appSettings)}.txt");
                    multi.ExportToTextFile(fileName);
                }

                FileSavedDialog.Show(FindForm(), dialog.SelectedPath, "All Multis saved successfully.");
            }
        }

        private void OnClick_SaveAllUOA(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Select directory";
                dialog.ShowNewFolderButton = true;
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                for (int i = 0; i < _refMarker._mulIds.Length; ++i)
                {
                    int index = _refMarker._mulIds[i];
                    if (index < 0)
                    {
                        continue;
                    }

                    MultiComponentList multi = Client.Multis.GetComponents(index);
                    if (multi == MultiComponentList.Empty)
                    {
                        continue;
                    }

                    string fileName = Path.Combine(dialog.SelectedPath, $"Multi {Utils.FormatExportId(index, _appSettings)}.uoa");
                    multi.ExportToUOAFile(fileName);
                }

                FileSavedDialog.Show(FindForm(), dialog.SelectedPath, "All Multis saved successfully.");
            }
        }

        private void OnClick_SaveAllWSC(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Select directory";
                dialog.ShowNewFolderButton = true;
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                for (int i = 0; i < _refMarker._mulIds.Length; ++i)
                {
                    int index = _refMarker._mulIds[i];
                    if (index < 0)
                    {
                        continue;
                    }

                    MultiComponentList multi = Client.Multis.GetComponents(index);
                    if (multi == MultiComponentList.Empty)
                    {
                        continue;
                    }

                    string fileName = Path.Combine(dialog.SelectedPath, $"Multi {Utils.FormatExportId(index, _appSettings)}.wsc");
                    multi.ExportToWscFile(fileName);
                }

                FileSavedDialog.Show(FindForm(), dialog.SelectedPath, "All Multis saved successfully.");
            }
        }

        private void OnClick_SaveAllCSV(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Select directory";
                dialog.ShowNewFolderButton = true;
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                for (int i = 0; i < _refMarker._mulIds.Length; ++i)
                {
                    int index = _refMarker._mulIds[i];
                    if (index < 0)
                    {
                        continue;
                    }

                    MultiComponentList multi = Client.Multis.GetComponents(index);
                    if (multi == MultiComponentList.Empty)
                    {
                        continue;
                    }

                    string fileName = Path.Combine(dialog.SelectedPath, $"{index:D4}.csv");
                    multi.ExportToCsvFile(fileName);
                }

                FileSavedDialog.Show(FindForm(), dialog.SelectedPath, "All Multis saved successfully.");
            }
        }

        private void OnClick_SaveAllUox3(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Select directory";
                dialog.ShowNewFolderButton = true;
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                for (int i = 0; i < _refMarker._mulIds.Length; ++i)
                {
                    int index = _refMarker._mulIds[i];
                    if (index < 0)
                    {
                        continue;
                    }

                    MultiComponentList multi = Client.Multis.GetComponents(index);
                    if (multi == MultiComponentList.Empty)
                    {
                        continue;
                    }

                    string fileName = Path.Combine(dialog.SelectedPath, $"Multi {Utils.FormatExportId(index, _appSettings)}.uox3");
                    multi.ExportToUox3File(fileName);
                }

                FileSavedDialog.Show(FindForm(), dialog.SelectedPath, "All Multis saved successfully.");
            }
        }

        private void OnExportCsvFile(object sender, EventArgs e)
        {
            int id = GetSelectedMulId();
            if (id < 0)
            {
                return;
            }

            MultiComponentList multi = Client.Multis.GetComponents(id);
            if (multi == MultiComponentList.Empty)
            {
                return;
            }

            string path = _settings.OutputPath;
            string fileName = Path.Combine(path, $"{id:D4}.csv");
            multi.ExportToCsvFile(fileName);
            FileSavedDialog.Show(FindForm(), fileName, "Multi saved successfully.");
        }

        private void OnExportUox3File(object sender, EventArgs e)
        {
            int id = GetSelectedMulId();
            if (id < 0)
            {
                return;
            }

            MultiComponentList multi = Client.Multis.GetComponents(id);
            if (multi == MultiComponentList.Empty)
            {
                return;
            }

            string path = _settings.OutputPath;
            string fileName = Path.Combine(path, $"Multi {Utils.FormatExportId(id, _appSettings)}.uox3");
            multi.ExportToUox3File(fileName);
            FileSavedDialog.Show(FindForm(), fileName, "Multi saved successfully.");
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

        private void UseTransparencyForPNGToolStripMenuItem_CheckedChanged(object sender, EventArgs e)
        {
            _useTransparencyForPng = UseTransparencyForPNGToolStripMenuItem.Checked;
        }

        private void LoadUopTree()
        {
            if (!Client.Multis.HasUopFile)
            {
                _uopIds = new[] { -1 }; // placeholder row rendered as the "not found" message
                listViewUop.VirtualListSize = 1;
                listViewUop.Invalidate();
                return;
            }

            var ids = new List<int>(MultiStore.MaximumMultiIndex);
            for (int i = 0; i < MultiStore.MaximumMultiIndex; ++i)
            {
                if (Client.Multis.GetUopComponents(i) != MultiComponentList.Empty)
                {
                    ids.Add(i);
                }
            }
            _uopIds = ids.ToArray();
            listViewUop.VirtualListSize = _uopIds.Length;
            listViewUop.Invalidate();

            if (_uopIds.Length > 0)
            {
                SelectUopRow(0);
            }
        }

        private void OnUopSelectionChanged(object sender, EventArgs e)
        {
            if (_uopSelectPending)
            {
                return;
            }

            _uopSelectPending = true;
            BeginInvoke(() =>
            {
                if (_uopSelectPending && !IsDisposed)
                {
                    AfterSelect_UopMulti(this, EventArgs.Empty);
                }
            });
        }

        private void AfterSelect_UopMulti(object sender, EventArgs e)
        {
            _uopSelectPending = false;
            int id = GetSelectedUopId();
            MultiComponentList multi = id >= 0 ? Client.Multis.GetUopComponents(id) : MultiComponentList.Empty;
            if (multi == MultiComponentList.Empty)
            {
                HeightChangeUop.Maximum = 0;
                toolTip.SetToolTip(HeightChangeUop, "MaxHeight: 0");
                SetUopStatus("Size: 0,0 MaxHeight: 0 MultiRegion: 0,0,0,0");
            }
            else
            {
                HeightChangeUop.Maximum = multi.MaxHeight;
                toolTip.SetToolTip(HeightChangeUop, $"MaxHeight: {HeightChangeUop.Maximum - HeightChangeUop.Value}");
                SetUopStatus($"Size: {multi.Width},{multi.Height} MaxHeight: {multi.MaxHeight} MultiRegion: {multi.Min.X},{multi.Min.Y},{multi.Max.X},{multi.Max.Y} Surface: {multi.Surface}");
            }

            ChangeUopComponentList(multi);
            RefreshUopBitmap();
            UpdateUopPictureBox();
        }

        private void RefreshUopBitmap()
        {
            _uopBitmap?.Dispose();
            _uopBitmap = null;
            int id = GetSelectedUopId();
            if (id >= 0)
            {
                MultiComponentList multi = Client.Multis.GetUopComponents(id);
                if (multi != MultiComponentList.Empty)
                {
                    int h = HeightChangeUop.Maximum - HeightChangeUop.Value;
                    _uopBitmap = multi.GetImage(h);
                }
            }
        }

        private void UpdateUopPictureBox()
        {
            WithoutPanelRedraw(panelUopScroll, () =>
            {
                if (_previewFitMode || _uopBitmap == null)
                {
                    UopPictureBox.Dock = DockStyle.Fill;
                    UopPictureBox.Cursor = Cursors.Default;
                }
                else
                {
                    UopPictureBox.Dock = DockStyle.None;
                    CenterPictureBox(UopPictureBox, panelUopScroll, GetZoomedSize(_uopBitmap.Size));
                    UopPictureBox.Cursor = Cursors.Hand;
                }
            });
            UopPictureBox.Invalidate();
        }

        private void ChangeUopComponentList(MultiComponentList multi)
        {
            UopComponentBox.Clear();
            if (multi == MultiComponentList.Empty)
            {
                return;
            }

            bool isUohsa = Client.Art.IsUOAHS();
            for (int x = 0; x < multi.Width; ++x)
            {
                for (int y = 0; y < multi.Height; ++y)
                {
                    foreach (var mTile in multi.Tiles[x][y])
                    {
                        UopComponentBox.AppendText(
                            isUohsa
                                ? $"0x{mTile.Id:X4} {x,3} {y,3} {mTile.Z,2} {mTile.Flag,2} {mTile.Unk1,2}\n"
                                : $"0x{mTile.Id:X4} {x,3} {y,3} {mTile.Z,2} {mTile.Flag,2}\n");
                    }
                }
            }
        }

        private void OnValue_HeightChangeUop(object sender, EventArgs e)
        {
            toolTip.SetToolTip(HeightChangeUop, $"MaxHeight: {HeightChangeUop.Maximum - HeightChangeUop.Value}");
            RefreshUopBitmap();
            UpdateUopPictureBox();
        }

        private void OnPaint_UopMultiPic(object sender, PaintEventArgs e)
        {
            if (_uopBitmap == null)
            {
                e.Graphics.Clear(UopPictureBox.BackColor);
                return;
            }

            if (_previewFitMode)
            {
                DrawFit(e.Graphics, _uopBitmap, UopPictureBox.Size);
            }
            else
            {
                e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                e.Graphics.DrawImage(_uopBitmap, 0, 0, UopPictureBox.Width, UopPictureBox.Height);
            }
        }

        private void OnToggleFitMode(object sender, EventArgs e)
        {
            _previewFitMode = ((System.Windows.Forms.ToolStripButton)sender).Checked;
            fitModeToolStripMenuItem.CheckedChanged -= OnToggleFitMode;
            uopFitModeToolStripMenuItem.CheckedChanged -= OnToggleFitMode;
            fitModeToolStripMenuItem.Checked = _previewFitMode;
            uopFitModeToolStripMenuItem.Checked = _previewFitMode;
            fitModeToolStripMenuItem.CheckedChanged += OnToggleFitMode;
            uopFitModeToolStripMenuItem.CheckedChanged += OnToggleFitMode;
            UpdateMulPictureBox();
            UpdateUopPictureBox();
            UpdateZoomStatus();
        }

        private static void CenterPictureBox(PictureBox pic, Panel panel, Size bitmapSize)
        {
            // Set size first so the panel can clamp AutoScrollPosition to the new valid range.
            pic.Size = bitmapSize;

            int vx = Math.Max(0, (panel.ClientSize.Width - bitmapSize.Width) / 2);
            int vy = Math.Max(0, (panel.ClientSize.Height - bitmapSize.Height) / 2);

            // AutoScrollPosition getter returns a negative offset (e.g. (0,-100) when scrolled 100 down).
            // Control.Location in a scrolled Panel is relative to the current view, not the virtual origin,
            // so we add the scroll offset to land at the correct virtual position.
            Point scroll = panel.AutoScrollPosition;
            pic.Location = new Point(vx + scroll.X, vy + scroll.Y);
        }

        private void OnPanelMultiScroll_Resize(object sender, EventArgs e)
        {
            if (!_previewFitMode && _mulBitmap != null)
            {
                WithoutPanelRedraw(panelMultiScroll,
                    () => CenterPictureBox(MultiPictureBox, panelMultiScroll, GetZoomedSize(_mulBitmap.Size)));
            }
        }

        private void OnPanelUopScroll_Resize(object sender, EventArgs e)
        {
            if (!_previewFitMode && _uopBitmap != null)
            {
                WithoutPanelRedraw(panelUopScroll,
                    () => CenterPictureBox(UopPictureBox, panelUopScroll, GetZoomedSize(_uopBitmap.Size)));
            }
        }

        private void OnMulPan_MouseDown(object sender, MouseEventArgs e)
        {
            if (_previewFitMode || e.Button != MouseButtons.Left)
            {
                return;
            }

            _isPanning = true;
            _panStartScreen = Cursor.Position;
            MultiPictureBox.Cursor = Cursors.SizeAll;
        }

        private void OnMulPan_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isPanning)
            {
                return;
            }

            PanPanel(panelMultiScroll);
        }

        private void OnUopPan_MouseDown(object sender, MouseEventArgs e)
        {
            if (_previewFitMode || e.Button != MouseButtons.Left)
            {
                return;
            }

            _isPanning = true;
            _panStartScreen = Cursor.Position;
            UopPictureBox.Cursor = Cursors.SizeAll;
        }

        private void OnUopPan_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isPanning)
            {
                return;
            }

            PanPanel(panelUopScroll);
        }

        private void OnPan_MouseUp(object sender, MouseEventArgs e)
        {
            if (!_isPanning)
            {
                return;
            }

            _isPanning = false;
            ((Control)sender).Cursor = _previewFitMode ? Cursors.Default : Cursors.Hand;
        }

        private void PanPanel(Panel panel)
        {
            Point pos = Cursor.Position;
            int dx = pos.X - _panStartScreen.X;
            int dy = pos.Y - _panStartScreen.Y;
            Point scroll = panel.AutoScrollPosition;
            panel.AutoScrollPosition = new Point(
                Math.Max(0, -scroll.X - dx),
                Math.Max(0, -scroll.Y - dy)
            );
            _panStartScreen = pos;
        }

        private Size GetZoomedSize(Size bitmapSize) =>
            new Size(Math.Max(1, (int)(bitmapSize.Width * _zoomLevel)),
                     Math.Max(1, (int)(bitmapSize.Height * _zoomLevel)));

        private void ZoomIn() => SetZoom(_zoomLevel * _zoomFactor);
        private void ZoomOut() => SetZoom(_zoomLevel / _zoomFactor);
        private void ZoomReset() => SetZoom(1.0);

        private void SetZoom(double zoom)
        {
            _zoomLevel = Math.Clamp(zoom, _zoomMin, _zoomMax);
            if (_previewFitMode)
            {
                return;
            }

            UpdateMulPictureBox();
            UpdateUopPictureBox();
            UpdateZoomStatus();
        }

        private void UpdateZoomStatus()
        {
            SetMulStatus(_mulStatusBase);
            SetUopStatus(_uopStatusBase);
        }

        private void SetMulStatus(string baseText)
        {
            _mulStatusBase = baseText;
            StatusMultiText.Text = _previewFitMode
                ? baseText
                : $"{baseText}  Zoom: {_zoomLevel * 100:F0}%";
        }

        private void SetUopStatus(string baseText)
        {
            _uopStatusBase = baseText;
            StatusUopText.Text = _previewFitMode
                ? baseText
                : $"{baseText}  Zoom: {_zoomLevel * 100:F0}%";
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            _mouseWheelFilter = new MouseWheelFilter(this);
            Application.AddMessageFilter(_mouseWheelFilter);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (_mouseWheelFilter != null)
            {
                Application.RemoveMessageFilter(_mouseWheelFilter);
            }

            base.OnHandleDestroyed(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_previewFitMode)
            {
                return base.ProcessCmdKey(ref msg, keyData);
            }

            switch (keyData)
            {
                case Keys.Oemplus | Keys.Shift:
                case Keys.Add:
                    ZoomIn();
                    return true;
                case Keys.OemMinus:
                case Keys.Subtract:
                    ZoomOut();
                    return true;
                case Keys.D0 | Keys.Control:
                case Keys.NumPad0 | Keys.Control:
                    ZoomReset();
                    return true;
                default:
                    return base.ProcessCmdKey(ref msg, keyData);
            }
        }

        private void OnClickHelp(object sender, EventArgs e)
        {
            using var form = new MultisHelpForm(_appSettings);
            form.ShowDialog(this);
        }

        private void UopExtract_Image_ClickBmp(object sender, EventArgs e) =>
            ExtractUopMultiImage(ImageFormat.Bmp, _settings.PreviewBackgroundColor);

        private void UopExtract_Image_ClickTiff(object sender, EventArgs e) =>
            ExtractUopMultiImage(ImageFormat.Tiff, _settings.PreviewBackgroundColor);

        private void UopExtract_Image_ClickJpg(object sender, EventArgs e) =>
            ExtractUopMultiImage(ImageFormat.Jpeg, _settings.PreviewBackgroundColor);

        private void UopExtract_Image_ClickPng(object sender, EventArgs e) =>
            ExtractUopMultiImage(ImageFormat.Png, _useTransparencyForPng ? Color.Transparent : _settings.PreviewBackgroundColor);

        private void ExtractUopMultiImage(ImageFormat imageFormat, Color backgroundColor)
        {
            if (_uopBitmap == null)
            {
                return;
            }

            string fileExtension = Utils.GetFileExtensionFor(imageFormat);
            string floorSuffix = HeightChangeUop.Value > 0 ? $"_Z{HeightChangeUop.Value:000}" : string.Empty;
            int id = GetSelectedUopId();
            string fileName = Path.Combine(_settings.OutputPath, $"UopMulti {Utils.FormatExportId(id, _appSettings)}{floorSuffix}.{fileExtension}");
            SaveImage(_uopBitmap, fileName, imageFormat, backgroundColor);
            FileSavedDialog.Show(FindForm(), fileName, "Multi saved successfully.");
        }

        private void OnUopExportTextFile(object sender, EventArgs e)
        {
            int id = GetSelectedUopId();
            if (id < 0)
            {
                return;
            }
            MultiComponentList multi = Client.Multis.GetUopComponents(id);
            if (multi == MultiComponentList.Empty)
            {
                return;
            }
            string fileName = Path.Combine(_settings.OutputPath, $"UopMulti {Utils.FormatExportId(id, _appSettings)}.txt");
            multi.ExportToTextFile(fileName);
            FileSavedDialog.Show(FindForm(), fileName, "Multi saved successfully.");
        }

        private void OnUopExportUOAFile(object sender, EventArgs e)
        {
            int id = GetSelectedUopId();
            if (id < 0)
            {
                return;
            }
            MultiComponentList multi = Client.Multis.GetUopComponents(id);
            if (multi == MultiComponentList.Empty)
            {
                return;
            }
            string fileName = Path.Combine(_settings.OutputPath, $"UopMulti {Utils.FormatExportId(id, _appSettings)}.uoa");
            multi.ExportToUOAFile(fileName);
            FileSavedDialog.Show(FindForm(), fileName, "Multi saved successfully.");
        }

        private void OnUopExportWscFile(object sender, EventArgs e)
        {
            int id = GetSelectedUopId();
            if (id < 0)
            {
                return;
            }
            MultiComponentList multi = Client.Multis.GetUopComponents(id);
            if (multi == MultiComponentList.Empty)
            {
                return;
            }
            string fileName = Path.Combine(_settings.OutputPath, $"UopMulti {Utils.FormatExportId(id, _appSettings)}.wsc");
            multi.ExportToWscFile(fileName);
            FileSavedDialog.Show(FindForm(), fileName, "Multi saved successfully.");
        }

        private void OnUopExportCsvFile(object sender, EventArgs e)
        {
            int id = GetSelectedUopId();
            if (id < 0)
            {
                return;
            }
            MultiComponentList multi = Client.Multis.GetUopComponents(id);
            if (multi == MultiComponentList.Empty)
            {
                return;
            }
            string fileName = Path.Combine(_settings.OutputPath, $"{id:D4}_uop.csv");
            multi.ExportToCsvFile(fileName);
            FileSavedDialog.Show(FindForm(), fileName, "Multi saved successfully.");
        }

        private void OnUopClick_SaveAllBmp(object sender, EventArgs e) =>
            ExportAllUopMultis(ImageFormat.Bmp, _settings.PreviewBackgroundColor);

        private void OnUopClick_SaveAllTiff(object sender, EventArgs e) =>
            ExportAllUopMultis(ImageFormat.Tiff, _settings.PreviewBackgroundColor);

        private void OnUopClick_SaveAllJpg(object sender, EventArgs e) =>
            ExportAllUopMultis(ImageFormat.Jpeg, _settings.PreviewBackgroundColor);

        private void OnUopClick_SaveAllPng(object sender, EventArgs e) =>
            ExportAllUopMultis(ImageFormat.Png, _useTransparencyForPng ? Color.Transparent : _settings.PreviewBackgroundColor);

        private void ExportAllUopMultis(ImageFormat imageFormat, Color backgroundColor)
        {
            string fileExtension = Utils.GetFileExtensionFor(imageFormat);
            using var dialog = new FolderBrowserDialog { Description = "Select directory", ShowNewFolderButton = true };
            if (dialog.ShowDialog() != DialogResult.OK)
            {
                return;
            }

            const int maxHeight = 127;
            for (int i = 0; i < _uopIds.Length; i++)
            {
                int index = _uopIds[i];
                if (index < 0)
                {
                    continue;
                }

                MultiComponentList multi = Client.Multis.GetUopComponents(index);
                if (multi == MultiComponentList.Empty)
                {
                    continue;
                }

                string fileName = Path.Combine(dialog.SelectedPath, $"UopMulti {Utils.FormatExportId(index, _appSettings)}.{fileExtension}");
                using Bitmap bitmap = multi.GetImage(maxHeight);
                if (bitmap != null)
                {
                    SaveImage(bitmap, fileName, imageFormat, backgroundColor);
                }
            }

            FileSavedDialog.Show(FindForm(), dialog.SelectedPath, "All UOP Multis saved successfully.");
        }

        private void OnUopClick_SaveAllText(object sender, EventArgs e)
        {
            using var dialog = new FolderBrowserDialog { Description = "Select directory", ShowNewFolderButton = true };
            if (dialog.ShowDialog() != DialogResult.OK)
            {
                return;
            }

            for (int i = 0; i < _uopIds.Length; ++i)
            {
                int index = _uopIds[i];
                if (index < 0)
                {
                    continue;
                }

                MultiComponentList multi = Client.Multis.GetUopComponents(index);
                if (multi == MultiComponentList.Empty)
                {
                    continue;
                }

                multi.ExportToTextFile(Path.Combine(dialog.SelectedPath, $"UopMulti {Utils.FormatExportId(index, _appSettings)}.txt"));
            }

            FileSavedDialog.Show(FindForm(), dialog.SelectedPath, "All UOP Multis saved successfully.");
        }

        private void OnUopClick_SaveAllUOA(object sender, EventArgs e)
        {
            using var dialog = new FolderBrowserDialog { Description = "Select directory", ShowNewFolderButton = true };
            if (dialog.ShowDialog() != DialogResult.OK)
            {
                return;
            }

            for (int i = 0; i < _uopIds.Length; ++i)
            {
                int index = _uopIds[i];
                if (index < 0)
                {
                    continue;
                }

                MultiComponentList multi = Client.Multis.GetUopComponents(index);
                if (multi == MultiComponentList.Empty)
                {
                    continue;
                }

                multi.ExportToUOAFile(Path.Combine(dialog.SelectedPath, $"UopMulti {Utils.FormatExportId(index, _appSettings)}.uoa"));
            }

            FileSavedDialog.Show(FindForm(), dialog.SelectedPath, "All UOP Multis saved successfully.");
        }

        private void OnUopClick_SaveAllWSC(object sender, EventArgs e)
        {
            using var dialog = new FolderBrowserDialog { Description = "Select directory", ShowNewFolderButton = true };
            if (dialog.ShowDialog() != DialogResult.OK)
            {
                return;
            }

            for (int i = 0; i < _uopIds.Length; ++i)
            {
                int index = _uopIds[i];
                if (index < 0)
                {
                    continue;
                }

                MultiComponentList multi = Client.Multis.GetUopComponents(index);
                if (multi == MultiComponentList.Empty)
                {
                    continue;
                }

                multi.ExportToWscFile(Path.Combine(dialog.SelectedPath, $"UopMulti {Utils.FormatExportId(index, _appSettings)}.wsc"));
            }

            FileSavedDialog.Show(FindForm(), dialog.SelectedPath, "All UOP Multis saved successfully.");
        }

        private void OnUopClick_SaveAllCSV(object sender, EventArgs e)
        {
            using var dialog = new FolderBrowserDialog { Description = "Select directory", ShowNewFolderButton = true };
            if (dialog.ShowDialog() != DialogResult.OK)
            {
                return;
            }

            for (int i = 0; i < _uopIds.Length; ++i)
            {
                int index = _uopIds[i];
                if (index < 0)
                {
                    continue;
                }

                MultiComponentList multi = Client.Multis.GetUopComponents(index);
                if (multi == MultiComponentList.Empty)
                {
                    continue;
                }

                multi.ExportToCsvFile(Path.Combine(dialog.SelectedPath, $"{index:D4}_uop.csv"));
            }

            FileSavedDialog.Show(FindForm(), dialog.SelectedPath, "All UOP Multis saved successfully.");
        }

        private void OnClick_SaveAllToXML(object sender, EventArgs e)
        {
            string path = _settings.OutputPath;
            string fileName = Path.Combine(path, "TilesEntry.xml");
            string groupFileName = Path.Combine(path, "TilesGroup-Multis.xml");

            using (XmlWriter writer = XmlWriter.Create(fileName, new XmlWriterSettings { Indent = true }))
            using (XmlWriter groupWriter = XmlWriter.Create(groupFileName, new XmlWriterSettings { Indent = true }))
            {
                writer.WriteStartDocument();
                groupWriter.WriteStartDocument();

                writer.WriteStartElement("TilesEntry");
                groupWriter.WriteStartElement("TilesGroup");

                groupWriter.WriteStartElement("Group");
                groupWriter.WriteAttributeString("Name", "Exported Multis");

                for (int i = 0; i < _refMarker._mulIds.Length; ++i)
                {
                    int index = _refMarker._mulIds[i];
                    if (index < 0)
                    {
                        continue;
                    }

                    MultiComponentList multi = Client.Multis.GetComponents(index);
                    if (multi == MultiComponentList.Empty)
                    {
                        continue;
                    }

                    groupWriter.WriteStartElement("Entry");
                    groupWriter.WriteAttributeString("ID", index.ToString());
                    groupWriter.WriteAttributeString("Name", _refMarker.BuildNodeLabel(index).Trim());

                    writer.WriteStartElement("Entry");
                    writer.WriteAttributeString("ID", index.ToString());
                    writer.WriteAttributeString("Name", _refMarker.BuildNodeLabel(index).Trim());

                    for (int x = 0; x < multi.Width; x++)
                    {
                        for (int y = 0; y < multi.Height; y++)
                        {
                            foreach (var tile in multi.Tiles[x][y])
                            {
                                writer.WriteStartElement("Item");
                                writer.WriteAttributeString("X", x.ToString());
                                writer.WriteAttributeString("Y", y.ToString());
                                writer.WriteAttributeString("Z", tile.Z.ToString());
                                writer.WriteAttributeString("ID", $"0x{tile.Id:X4}");
                                writer.WriteEndElement(); // Item
                            }
                        }
                    }

                    writer.WriteEndElement(); // Entry
                    groupWriter.WriteEndElement(); // Entry (group)
                }

                writer.WriteEndElement(); // TilesEntry
                groupWriter.WriteEndElement(); // Group
                groupWriter.WriteEndElement(); // TilesGroup

                writer.WriteEndDocument();
                groupWriter.WriteEndDocument();
            }

            FileSavedDialog.Show(FindForm(), fileName, "All Multis saved successfully.");
        }

        private sealed class MouseWheelFilter : IMessageFilter
        {
            private const int _wmMouseWheel = 0x020A;

            private readonly MultisControl _owner;

            public MouseWheelFilter(MultisControl owner) => _owner = owner;

            public bool PreFilterMessage(ref Message m)
            {
                if (m.Msg != _wmMouseWheel)
                {
                    return false;
                }

                if ((Control.ModifierKeys & Keys.Control) == 0)
                {
                    return false;
                }

                Point cursor = Cursor.Position;
                if (IsOver(_owner.panelMultiScroll, cursor) || IsOver(_owner.panelUopScroll, cursor))
                {
                    int delta = (short)((int)m.WParam >> 16);
                    if (delta > 0)
                    {
                        _owner.ZoomIn();
                    }
                    else
                    {
                        _owner.ZoomOut();
                    }

                    return true;
                }
                return false;
            }

            private static bool IsOver(Control c, Point screenPt)
            {
                if (!c.IsHandleCreated)
                {
                    return false;
                }

                return new Rectangle(c.PointToScreen(Point.Empty), c.Size).Contains(screenPt);
            }
        }
    }
}
