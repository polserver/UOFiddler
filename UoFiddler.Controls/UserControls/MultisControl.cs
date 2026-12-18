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
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml;
using Ultima;
using Ultima.Gdi;
using Ultima.Multis;
using Ultima.Uop;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Controls.Forms;
using UoFiddler.Controls.Helpers;

namespace UoFiddler.Controls.UserControls
{
    public partial class MultisControl : UserControl, ITabCommands
    {
        private readonly UltimaClient _client;
        private readonly AppSettings _appSettings;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly ClientFileSaveCommand _saveCommand;
        private readonly BulkExportRunner _exportRunner = new BulkExportRunner();
        private readonly UiMemory _uiMemory;
        private readonly TabStatusLine _status;
        private readonly SaveButtonState.Binding _saveButtonState;
        private const string _exportFormatKey = "Multis";

        /// <summary>
        /// The client this control reads from.
        /// </summary>
        public UltimaClient Client => _client;

        public TabCommandTable Commands { get; }

        public bool SavesFiles => true;

        private readonly string _multiXmlFileName;
        private readonly XmlDocument _xmlDocument;
        private readonly XmlElement _xmlElementMultis;
        private readonly AppEvents _events;

        public MultisControl(UltimaClient client, AppPaths paths, AppSettings appSettings, ProfileSettings settings,
            FileChangeTracker changes, AppEvents events, ClientFileSaveCommand saveCommand, UiMemory uiMemory)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(paths);
            ArgumentNullException.ThrowIfNull(appSettings);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);
            ArgumentNullException.ThrowIfNull(saveCommand);
            ArgumentNullException.ThrowIfNull(uiMemory);

            _client = client;
            _appSettings = appSettings;
            _settings = settings;
            _changes = changes;
            _events = events;
            _multiXmlFileName = Path.Combine(paths.AppDataPath, "Multilist.xml");
            _saveCommand = saveCommand;
            _uiMemory = uiMemory;
            InitializeComponent();
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

            _reload = new DeferredReload(this, Reload);

            _status = new TabStatusLine(statusStrip, statusMessageLabel);
            _saveButtonState = SaveButtonState.Bind(saveToolStripButton, _changes, FileChangeTracker.Multis);
            Disposed += (_, _) => _saveButtonState.Dispose();

            Commands = new TabCommandTable(() => listViewMulti.Focused || listViewUop.Focused);
            Commands.Add(StandardCommands.Save, () => OnClickSave(this, EventArgs.Empty), () => _loaded, saveToolStripButton);
            Commands.Add(StandardCommands.Export, ExportSelectedImage, CanExportSelectedImage,
                extractImageToolStripMenuItem, uopExtractImageToolStripMenuItem);
            Commands.Add(StandardCommands.Remove, () => OnClickRemove(this, EventArgs.Empty), CanRemoveSelected, removeToolStripMenuItem);

            // The preview zoom keys, one command per key; they only work in the 100% mode.
            (string Id, string Text, Keys Key, Action Run)[] zoomKeys =
            {
                ("ZoomIn", "Zoom in", Keys.Oemplus | Keys.Shift, ZoomIn),
                ("ZoomInNumpad", "Zoom in", Keys.Add, ZoomIn),
                ("ZoomOut", "Zoom out", Keys.OemMinus, ZoomOut),
                ("ZoomOutNumpad", "Zoom out", Keys.Subtract, ZoomOut),
                ("ZoomReset", "Reset zoom", Keys.D0 | Keys.Control, ZoomReset),
                ("ZoomResetNumpad", "Reset zoom", Keys.NumPad0 | Keys.Control, ZoomReset)
            };
            foreach ((string id, string text, Keys key, Action run) in zoomKeys)
            {
                Commands.AddCustom(id, text, key, TabCommandScope.Tab, run, () => !_previewFitMode);
            }

            ApplyDarkModeIfNeeded();

            if (!File.Exists(_multiXmlFileName))
            {
                return;
            }

            _xmlDocument = new XmlDocument();
            _xmlDocument.Load(_multiXmlFileName);
            _xmlElementMultis = _xmlDocument["Multis"];

            if (_xmlElementMultis != null)
            {
                ReadMultiListTexts("/Multis/Multi", "name", _multiNames);
                ReadMultiListTexts("/Multis/ToolTip", "text", _multiToolTips);
            }
        }

        // Multilist.xml by id, read once: the last element with an id wins, as the per-row lookups did.
        private readonly Dictionary<int, string> _multiNames = new Dictionary<int, string>();
        private readonly Dictionary<int, string> _multiToolTips = new Dictionary<int, string>();

        private void ReadMultiListTexts(string xpath, string attribute, Dictionary<int, string> texts)
        {
            foreach (XmlNode node in _xmlDocument.SelectNodes(xpath))
            {
                // The lookups matched the attribute text exactly against the id written in decimal.
                string idText = node.Attributes?["id"]?.Value;
                if (idText == null
                    || !int.TryParse(idText, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int id)
                    || id.ToString(CultureInfo.InvariantCulture) != idText)
                {
                    continue;
                }

                texts[id] = node.Attributes[attribute]?.Value;
            }
        }

        private bool _loaded;
        private bool _showFreeSlots;

        // A reload after the client files changed, held while the tab is hidden.
        private readonly DeferredReload _reload;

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
            if (_showFreeSlots && !Client.Multis.HasComponents(id))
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
            string name = _multiNames.GetValueOrDefault(id, "");
            string tooltipText = _multiToolTips.GetValueOrDefault(id);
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

            string name = _multiNames.GetValueOrDefault(i, "");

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
                _status.ClearMessage();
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
            // The store at once, for every reader; the lists when the tab is next shown.
            Client.Multis.ReloadUop();
            _reload.Request();
        }

        private void OnPreviewBackgroundColorChanged()
        {
            MultiPictureBox.BackColor = _settings.PreviewBackgroundColor;
            UopPictureBox.BackColor = _settings.PreviewBackgroundColor;
        }

        private void OnMultiChangeEvent(object sender, int id)
        {
            // A pending reload rebuilds the list from the files anyway.
            if (!_loaded || _reload.IsPending)
            {
                return;
            }

            // This control updated itself before raising the event; a null sender (ChangeMulti) is not this control.
            if (ReferenceEquals(sender, this))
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

            _reload.Flush();

            int pos = Array.IndexOf(_mulIds, id);
            if (pos < 0)
            {
                // Not yet in the list — insert sorted.
                OnMultiChangeEvent(null, id);
                pos = Array.IndexOf(_mulIds, id);
                if (pos < 0)
                {
                    return;
                }
            }

            SelectMulRow(pos);
            AfterSelect_Multi(this, EventArgs.Empty);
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
            _status.ClearMessage();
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
            RefreshMulBitmap(multi);
            UpdateMulPictureBox();
        }

        private void RefreshMulBitmap()
        {
            int id = GetSelectedMulId();
            RefreshMulBitmap(id >= 0 ? Client.Multis.GetComponents(id) : MultiComponentList.Empty);
        }

        /// <summary>
        /// Draws <paramref name="multi"/>, the selected multi's components, up to the chosen height.
        /// </summary>
        private void RefreshMulBitmap(MultiComponentList multi)
        {
            _mulBitmap?.Dispose();
            _mulBitmap = null;
            if (multi != MultiComponentList.Empty)
            {
                int h = HeightChangeMulti.Maximum - HeightChangeMulti.Value;
                _mulBitmap = multi.GetImage(h).ToBitmap();
            }
        }

        private void RebuildMulIds(bool includeEmpty)
        {
            var ids = new List<int>(MultiStore.MaximumMultiIndex);
            for (int i = 0; i < MultiStore.MaximumMultiIndex; ++i)
            {
                if (includeEmpty || Client.Multis.HasComponents(i))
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
            ShowComponentList(MultiComponentBox, multi);
        }

        // One append of the whole text leaves the box (text, caret, scroll) as one append per tile did.
        private void ShowComponentList(RichTextBox box, MultiComponentList multi)
        {
            box.Clear();
            if (multi == MultiComponentList.Empty)
            {
                return;
            }

            bool isUohsa = Client.Art.IsUOAHS();
            StringBuilder text = new StringBuilder();
            for (int x = 0; x < multi.Width; ++x)
            {
                for (int y = 0; y < multi.Height; ++y)
                {
                    foreach (MTile mTile in multi.Tiles[x][y])
                    {
                        if (isUohsa)
                        {
                            text.Append(CultureInfo.CurrentCulture, $"0x{mTile.Id:X4} {x,3} {y,3} {mTile.Z,2} {mTile.Flag,2} {mTile.Unk1,2}\n");
                        }
                        else
                        {
                            text.Append(CultureInfo.CurrentCulture, $"0x{mTile.Id:X4} {x,3} {y,3} {mTile.Z,2} {mTile.Flag,2}\n");
                        }
                    }
                }
            }

            box.AppendText(text.ToString());
        }

        private bool IsUopActive => tabControlSource.SelectedTab == tabPageUop;

        private Color GetImageBackground(ImageFormat imageFormat)
        {
            return Equals(imageFormat, ImageFormat.Png) && _useTransparencyForPng
                ? Color.Transparent
                : _settings.PreviewBackgroundColor;
        }

        private bool CanExportSelectedImage()
        {
            return IsUopActive ? _uopBitmap != null : _mulBitmap != null;
        }

        private void ExportSelectedImage()
        {
            ImageFormat imageFormat = Utils.GetImageFormatFor(_uiMemory.GetExportFormat(_exportFormatKey));
            if (IsUopActive)
            {
                ExportUopImageAs(imageFormat);
            }
            else
            {
                ExportMulImageAs(imageFormat);
            }
        }

        private void Extract_Image_ClickBmp(object sender, EventArgs e)
        {
            ExportMulImageAs(ImageFormat.Bmp);
        }

        private void Extract_Image_ClickTiff(object sender, EventArgs e)
        {
            ExportMulImageAs(ImageFormat.Tiff);
        }

        private void Extract_Image_ClickJpg(object sender, EventArgs e)
        {
            ExportMulImageAs(ImageFormat.Jpeg);
        }

        private void Extract_Image_ClickPng(object sender, EventArgs e)
        {
            ExportMulImageAs(ImageFormat.Png);
        }

        private void ExportMulImageAs(ImageFormat imageFormat)
        {
            if (ExtractMultiImage(imageFormat))
            {
                _uiMemory.SetExportFormat(_exportFormatKey, Utils.GetFileExtensionFor(imageFormat));
            }
        }

        private bool ExtractMultiImage(ImageFormat imageFormat)
        {
            if (_mulBitmap == null)
            {
                return false;
            }

            string fileExtension = Utils.GetFileExtensionFor(imageFormat);
            string floorSuffix = HeightChangeMulti.Value > 0 ? $"_Z{HeightChangeMulti.Value:000}" : string.Empty;
            string fileName = Path.Combine(_settings.OutputPath, $"Multi {Utils.FormatExportId(GetSelectedMulId(), _appSettings)}{floorSuffix}.{fileExtension}");
            SaveImage(_mulBitmap, fileName, imageFormat, GetImageBackground(imageFormat));
            SaveFeedback.Exported(_status, fileName);
            return true;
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

            SaveFeedback.Exported(_status, fileName);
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

            SaveFeedback.Exported(_status, fileName);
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

            SaveFeedback.Exported(_status, fileName);
        }

        private async void OnClickSave(object sender, EventArgs e)
        {
            // Nothing unsaved: nothing is written.
            if (_saveButtonState.SkipUnchanged(_status))
            {
                return;
            }

            await _saveCommand.RunAsync(this, FileType.MultiCollection, Client.Multis.Save, FileChangeTracker.Multis);
        }

        private bool CanRemoveSelected()
        {
            int id = GetSelectedMulId();
            return !IsUopActive && id >= 0 && Client.Multis.HasComponents(id);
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

        private async void OnClick_SaveAllBmp(object sender, EventArgs e)
        {
            await ExportAllImagesAs(ImageFormat.Bmp);
        }

        private async void OnClick_SaveAllTiff(object sender, EventArgs e)
        {
            await ExportAllImagesAs(ImageFormat.Tiff);
        }

        private async void OnClick_SaveAllJpg(object sender, EventArgs e)
        {
            await ExportAllImagesAs(ImageFormat.Jpeg);
        }

        private async void OnClick_SaveAllPng(object sender, EventArgs e)
        {
            await ExportAllImagesAs(ImageFormat.Png);
        }

        // One Misc menu serves both lists: it exports the one of the shown source.
        private Task ExportAllImagesAs(ImageFormat imageFormat)
        {
            Color backgroundColor = GetImageBackground(imageFormat);
            return IsUopActive ? ExportAllUopMultis(imageFormat, backgroundColor) : ExportAllMultis(imageFormat, backgroundColor);
        }

        /// <summary>
        /// Asks for a folder, then exports every id of <paramref name="ids"/> (skipping the placeholder -1)
        /// there on a worker thread through <see cref="_exportRunner"/>. <paramref name="exportOne"/> returns
        /// whether it wrote a file.
        /// </summary>
        private async Task ExportAllAsync(int[] ids, string caption, Func<int, string, bool> exportOne)
        {
            string folder;
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Select directory";
                dialog.ShowNewFolderButton = true;
                if (dialog.ShowDialog() != DialogResult.OK)
                {
                    return;
                }

                folder = dialog.SelectedPath;
            }

            int written = 0;
            bool done = await _exportRunner.RunAsync(this, caption, ids.Length, i =>
            {
                int index = ids[i];
                if (index >= 0 && exportOne(index, folder))
                {
                    Interlocked.Increment(ref written);
                }
            });

            if (done)
            {
                SaveFeedback.Saved(FindForm(), folder, written);
            }
        }

        private Task ExportAllMultis(ImageFormat imageFormat, Color backgroundColor)
        {
            string fileExtension = Utils.GetFileExtensionFor(imageFormat);

            return ExportAllAsync(_mulIds, $"Export to {fileExtension}", (index, folder) =>
            {
                const int maximumMultiHeight = 127;
                string fileName = Path.Combine(folder, $"Multi {Utils.FormatExportId(index, _appSettings)}.{fileExtension}");

                using (Bitmap multiBitmap = Client.Multis.GetComponents(index)?.GetImage(maximumMultiHeight).ToBitmap())
                {
                    if (multiBitmap == null)
                    {
                        return false;
                    }

                    SaveImage(multiBitmap, fileName, imageFormat, backgroundColor);
                    return true;
                }
            });
        }

        /// <summary>
        /// Exports every multi of the multi.mul list that is not empty, one file each.
        /// </summary>
        private Task ExportAllMulMultis(string extension, Func<int, string> fileName, Action<MultiComponentList, string> export)
        {
            return ExportAllAsync(_mulIds, $"Export to {extension}", (index, folder) =>
            {
                MultiComponentList multi = Client.Multis.GetComponents(index);
                if (multi == MultiComponentList.Empty)
                {
                    return false;
                }

                export(multi, Path.Combine(folder, fileName(index)));
                return true;
            });
        }

        // The parts menu of Misc also serves both lists; the multi.mul list has two more formats.
        private async void OnClick_SaveAllText(object sender, EventArgs e)
        {
            if (IsUopActive)
            {
                await ExportAllUopMultis("txt", index => $"UopMulti {Utils.FormatExportId(index, _appSettings)}.txt",
                    (multi, fileName) => multi.ExportToTextFile(fileName));
                return;
            }

            await ExportAllMulMultis("txt", index => $"Multi {Utils.FormatExportId(index, _appSettings)}.txt",
                (multi, fileName) => multi.ExportToTextFile(fileName));
        }

        private async void OnClick_SaveAllUOA(object sender, EventArgs e)
        {
            if (IsUopActive)
            {
                await ExportAllUopMultis("uoa", index => $"UopMulti {Utils.FormatExportId(index, _appSettings)}.uoa",
                    (multi, fileName) => multi.ExportToUOAFile(fileName));
                return;
            }

            await ExportAllMulMultis("uoa", index => $"Multi {Utils.FormatExportId(index, _appSettings)}.uoa",
                (multi, fileName) => multi.ExportToUOAFile(fileName));
        }

        private async void OnClick_SaveAllWSC(object sender, EventArgs e)
        {
            if (IsUopActive)
            {
                await ExportAllUopMultis("wsc", index => $"UopMulti {Utils.FormatExportId(index, _appSettings)}.wsc",
                    (multi, fileName) => multi.ExportToWscFile(fileName));
                return;
            }

            await ExportAllMulMultis("wsc", index => $"Multi {Utils.FormatExportId(index, _appSettings)}.wsc",
                (multi, fileName) => multi.ExportToWscFile(fileName));
        }

        private async void OnClick_SaveAllCSV(object sender, EventArgs e)
        {
            if (IsUopActive)
            {
                await ExportAllUopMultis("csv", index => $"{index:D4}_uop.csv",
                    (multi, fileName) => multi.ExportToCsvFile(fileName));
                return;
            }

            await ExportAllMulMultis("csv", index => $"{index:D4}.csv",
                (multi, fileName) => multi.ExportToCsvFile(fileName));
        }

        // Only offered for the multi.mul list.
        private async void OnClick_SaveAllUox3(object sender, EventArgs e)
        {
            await ExportAllMulMultis("uox3", index => $"Multi {Utils.FormatExportId(index, _appSettings)}.uox3",
                (multi, fileName) => multi.ExportToUox3File(fileName));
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
            SaveFeedback.Exported(_status, fileName);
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
            SaveFeedback.Exported(_status, fileName);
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
            _status.ClearMessage();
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
                    _uopBitmap = multi.GetImage(h).ToBitmap();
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
            ShowComponentList(UopComponentBox, multi);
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
            _previewFitMode = fitModeToolStripMenuItem.Checked;
            UpdateMulPictureBox();
            UpdateUopPictureBox();
            UpdateFactLabel();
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
            UpdateFactLabel();
        }

        private void SetMulStatus(string baseText)
        {
            _mulStatusBase = baseText;
            UpdateFactLabel();
        }

        private void SetUopStatus(string baseText)
        {
            _uopStatusBase = baseText;
            UpdateFactLabel();
        }

        // The fact label shows the selection of the shown source.
        private void UpdateFactLabel()
        {
            string baseText = IsUopActive ? _uopStatusBase : _mulStatusBase;
            statusFactLabel.Text = _previewFitMode
                ? baseText
                : $"{baseText}  Zoom: {_zoomLevel * 100:F0}%";
        }

        private void OnSourceTabChanged(object sender, EventArgs e)
        {
            _status.ClearMessage();

            // UOX3 and CentrED+ exports exist for the multi.mul list only.
            bool uop = IsUopActive;
            toUOX3FileToolStripMenuItem.Visible = !uop;
            toXMLFileToolStripMenuItem.Visible = !uop;
            UpdateFactLabel();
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
            return Commands.TryRun(keyData) || base.ProcessCmdKey(ref msg, keyData);
        }

        private void OnClickHelp(object sender, EventArgs e)
        {
            using var form = new MultisHelpForm(_appSettings);
            form.ShowDialog(this);
        }

        private void UopExtract_Image_ClickBmp(object sender, EventArgs e) =>
            ExportUopImageAs(ImageFormat.Bmp);

        private void UopExtract_Image_ClickTiff(object sender, EventArgs e) =>
            ExportUopImageAs(ImageFormat.Tiff);

        private void UopExtract_Image_ClickJpg(object sender, EventArgs e) =>
            ExportUopImageAs(ImageFormat.Jpeg);

        private void UopExtract_Image_ClickPng(object sender, EventArgs e) =>
            ExportUopImageAs(ImageFormat.Png);

        private void ExportUopImageAs(ImageFormat imageFormat)
        {
            if (ExtractUopMultiImage(imageFormat))
            {
                _uiMemory.SetExportFormat(_exportFormatKey, Utils.GetFileExtensionFor(imageFormat));
            }
        }

        private bool ExtractUopMultiImage(ImageFormat imageFormat)
        {
            if (_uopBitmap == null)
            {
                return false;
            }

            string fileExtension = Utils.GetFileExtensionFor(imageFormat);
            string floorSuffix = HeightChangeUop.Value > 0 ? $"_Z{HeightChangeUop.Value:000}" : string.Empty;
            int id = GetSelectedUopId();
            string fileName = Path.Combine(_settings.OutputPath, $"UopMulti {Utils.FormatExportId(id, _appSettings)}{floorSuffix}.{fileExtension}");
            SaveImage(_uopBitmap, fileName, imageFormat, GetImageBackground(imageFormat));
            SaveFeedback.Exported(_status, fileName);
            return true;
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
            SaveFeedback.Exported(_status, fileName);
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
            SaveFeedback.Exported(_status, fileName);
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
            SaveFeedback.Exported(_status, fileName);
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
            SaveFeedback.Exported(_status, fileName);
        }

        /// <summary>
        /// Exports every multi of the MultiCollection.uop list that is not empty, one file each.
        /// </summary>
        private Task ExportAllUopMultis(string extension, Func<int, string> fileName, Action<MultiComponentList, string> export)
        {
            return ExportAllAsync(_uopIds, $"Export to {extension}", (index, folder) =>
            {
                MultiComponentList multi = Client.Multis.GetUopComponents(index);
                if (multi == MultiComponentList.Empty)
                {
                    return false;
                }

                export(multi, Path.Combine(folder, fileName(index)));
                return true;
            });
        }

        private Task ExportAllUopMultis(ImageFormat imageFormat, Color backgroundColor)
        {
            string fileExtension = Utils.GetFileExtensionFor(imageFormat);

            return ExportAllAsync(_uopIds, $"Export to {fileExtension}", (index, folder) =>
            {
                const int maxHeight = 127;
                MultiComponentList multi = Client.Multis.GetUopComponents(index);
                if (multi == MultiComponentList.Empty)
                {
                    return false;
                }

                using Bitmap bitmap = multi.GetImage(maxHeight).ToBitmap();
                if (bitmap == null)
                {
                    return false;
                }

                string fileName = Path.Combine(folder, $"UopMulti {Utils.FormatExportId(index, _appSettings)}.{fileExtension}");
                SaveImage(bitmap, fileName, imageFormat, backgroundColor);
                return true;
            });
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

                for (int i = 0; i < _mulIds.Length; ++i)
                {
                    int index = _mulIds[i];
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
                    groupWriter.WriteAttributeString("Name", BuildNodeLabel(index).Trim());

                    writer.WriteStartElement("Entry");
                    writer.WriteAttributeString("ID", index.ToString());
                    writer.WriteAttributeString("Name", BuildNodeLabel(index).Trim());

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

            SaveFeedback.Saved(FindForm(), fileName, 2);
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
