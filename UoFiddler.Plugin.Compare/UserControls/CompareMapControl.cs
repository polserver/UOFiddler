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
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Numerics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Ultima;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Plugin.Compare.Classes;

namespace UoFiddler.Plugin.Compare.UserControls
{
    public partial class CompareMapControl : UserControl
    {
        private readonly UltimaClient _primary;
        private readonly ProfileSettings _settings;
        private readonly FileChangeTracker _changes;
        private readonly AppEvents _events;

        /// <summary>
        /// The client whose data this tab edits: the app's loaded client. The second client lives in
        /// the tab's <c>_session</c> and is never written.
        /// </summary>
        public UltimaClient Primary => _primary;

        /// <param name="primary">The app's loaded client.</param>
        public CompareMapControl(UltimaClient primary, ProfileSettings settings, FileChangeTracker changes, AppEvents events)
        {
            ArgumentNullException.ThrowIfNull(primary);
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(changes);
            ArgumentNullException.ThrowIfNull(events);

            _primary = primary;
            _settings = settings;
            _changes = changes;
            _events = events;
            InitializeComponent();
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            pictureBox.MouseWheel += OnMouseWheel;

            _diffStatusLabel = new ToolStripLabel { Visible = false };
            toolStrip1.Items.Add(_diffStatusLabel);
            _resizeDebouncer = new InputDebouncer(this, OnResizeSettled, ResizeSettleDelayMs);
            Disposed += OnDisposed;
        }

        // While the box is being resized, paints show the last frame; the map is drawn again once
        // the size settles.
        private const int ResizeSettleDelayMs = 120;
        private readonly InputDebouncer _resizeDebouncer;

        // The last frame drawn and what it was drawn for: reused only while resizing, and only when
        // nothing else changed since.
        private Bitmap _lastFrame;
        private Point _lastFrameOffset;
        private Map _lastFrameMap;
        private int _lastFrameScrollX;
        private int _lastFrameScrollY;
        private double _lastFrameZoom;
        private bool _lastFrameShowDiff;
        private bool _lastFrameMarkDiff;
        private ulong[] _lastFrameDiffMasks;

        // The difference masks are calculated on a worker; the newest request alone may publish its masks.
        private readonly ToolStripLabel _diffStatusLabel;
        private CancellationTokenSource _diffCancel;
        private Task _diffTask;
        private CoalescedProgress _diffProgress;
        private int _diffVersion;

        private bool _loaded;
        private bool _moving;
        private Point _movingPoint;
        private Point _currentPoint;
        private Map _currentMap;
        // Looked up each time: Maps.Trammel is replaced on a client path change.
        private Map OriginalMap => _currentMapId switch
        {
            1 => Primary.Maps.Trammel,
            2 => Primary.Maps.Ilshenar,
            3 => Primary.Maps.Malas,
            4 => Primary.Maps.Tokuno,
            5 => Primary.Maps.TerMur,
            _ => Primary.Maps.Felucca,
        };

        private int _currentMapId;
        private Bitmap _map;
        private Bitmap _renderBuffer;
        private Bitmap _zoomBuffer;
        private Graphics _zoomBufferGraphics;
        private double _zoom = 1;
        // One ulong per 8x8 block: bit (xb<<3 | yb) is set when that tile differs.
        // Flat 1D, indexed as blockX * _diffHeightBlocks + blockY.
        private ulong[] _diffMasks;
        private int _diffWidthBlocks;
        private int _diffHeightBlocks;
        private readonly System.Diagnostics.Stopwatch _dragRepaintTimer = new System.Diagnostics.Stopwatch();
        private System.Windows.Forms.Timer _dragTrailTimer;
        private bool _dragInvalidatePending;
        private double _dragAccumX;
        private double _dragAccumY;
        private const int DragRepaintIntervalMs = 16;

        private void OnLoad(object sender, EventArgs e)
        {
            _currentMap = Primary.Maps.Custom;
            feluccaToolStripMenuItem.Checked = true;
            trammelToolStripMenuItem.Checked = false;
            ilshenarToolStripMenuItem.Checked = false;
            malasToolStripMenuItem.Checked = false;
            tokunoToolStripMenuItem.Checked = false;
            terMurToolStripMenuItem.Checked = false;
            showDifferencesToolStripMenuItem.Checked = true;
            showMap1ToolStripMenuItem.Checked = true;
            showMap2ToolStripMenuItem.Checked = false;
            SetScrollBarValues();
            ChangeMapNames();
            ZoomLabel.Text = $"Zoom: {_zoom}";

            _changes.SetLoaded(FileChangeTracker.Map, true);
            _changes.SetLoaded(FileChangeTracker.RadarColor, true);

            if (!_loaded)
            {
                _events.MapDiffChanged += OnMapDiffChangeEvent;
                _events.MapNameChanged += OnMapNameChangeEvent;
                _events.MapSizeChanged += OnMapSizeChangeEvent;
                _events.FilePathChanged += OnFilePathChangeEvent;
                _events.MapsReloading += OnMapsReloadingEvent;
            }
            _loaded = true;
        }

        private void OnMapsReloadingEvent()
        {
            // The facets' files are about to close: stop reading them. The reload's own event recalculates.
            CancelDiffs();
        }

        private void OnDisposed(object sender, EventArgs e)
        {
            CancelDiffs();
        }

        private void OnMapDiffChangeEvent()
        {
            CalculateDiffs();
            pictureBox.Invalidate();
        }

        private void OnMapNameChangeEvent()
        {
            ChangeMapNames();
        }

        private void OnMapSizeChangeEvent()
        {
            InternalUpdate();
        }

        private void OnFilePathChangeEvent()
        {
            InternalUpdate();
        }

        private void InternalUpdate()
        {
            SetScrollBarValues();
            if (_currentMap != null)
            {
                ChangeMap();
            }

            pictureBox.Invalidate();
        }

        private void ChangeMapNames()
        {
            if (!_loaded)
            {
                return;
            }

            feluccaToolStripMenuItem.Text = _settings.MapNames[0];
            trammelToolStripMenuItem.Text = _settings.MapNames[1];
            ilshenarToolStripMenuItem.Text = _settings.MapNames[2];
            malasToolStripMenuItem.Text = _settings.MapNames[3];
            tokunoToolStripMenuItem.Text = _settings.MapNames[4];
            terMurToolStripMenuItem.Text = _settings.MapNames[5];
        }

        private static int Round(int x)
        {
            return (x >> 3) << 3;
        }

        private void OnMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _moving = true;
                _movingPoint.X = e.X;
                _movingPoint.Y = e.Y;
                _dragAccumX = 0;
                _dragAccumY = 0;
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
            // OnPaint draws from the exact scroll position, so don't round to a block.
            int xDelta = Math.Min(OriginalMap.Width, (int)(e.X / _zoom) + hScrollBar.Value);
            int yDelta = Math.Min(OriginalMap.Height, (int)(e.Y / _zoom) + vScrollBar.Value);

            if (!_moving && _zoom >= 2 && xDelta == _tipX && yDelta == _tipY)
            {
                // Same tile as the last move: the coordinates and the tooltip already show it.
                return;
            }

            CoordsLabel.Text = $"Coords: {xDelta},{yDelta}";

            if (_moving)
            {
                ForgetTipTile();
                toolTip1.RemoveAll();

                // Accumulate the fractional part of the drag so high-zoom drags (where 1 mouse pixel
                // is less than 1 tile) don't lose precision.
                _dragAccumX += -(e.X - _movingPoint.X) / _zoom;
                _dragAccumY += -(e.Y - _movingPoint.Y) / _zoom;

                int deltaX = (int)_dragAccumX;
                int deltaY = (int)_dragAccumY;
                _dragAccumX -= deltaX;
                _dragAccumY -= deltaY;

                _movingPoint.X = e.X;
                _movingPoint.Y = e.Y;

                if (deltaX != 0 || deltaY != 0)
                {
                    hScrollBar.Value = Math.Max(0, Math.Min(hScrollBar.Maximum, hScrollBar.Value + deltaX));
                    vScrollBar.Value = Math.Max(0, Math.Min(vScrollBar.Maximum, vScrollBar.Value + deltaY));
                    RequestDragRepaint();
                }

                if (_zoom >= 2 && markDiffToolStripMenuItem.Checked)
                {
                    toolTip1.SetToolTip(pictureBox, PatchTip(xDelta, yDelta));
                }

                return;
            }

            if (_zoom < 2)
            {
                return;
            }

            _tipX = xDelta;
            _tipY = yDelta;

            // The differences between the two maps first; without any, what the diff files patch.
            string tip = _currentMap != null ? DiffTip(xDelta, yDelta) : string.Empty;
            if (tip.Length == 0 && markDiffToolStripMenuItem.Checked)
            {
                tip = PatchTip(xDelta, yDelta);
            }
            else if (_currentMap == null)
            {
                return;
            }

            toolTip1.SetToolTip(pictureBox, tip);
        }

        /// <summary>
        /// Map coordinates of the tile the tooltip was last built for; -1 when it must be built again.
        /// </summary>
        private int _tipX = -1;
        private int _tipY = -1;

        private void ForgetTipTile()
        {
            _tipX = -1;
            _tipY = -1;
        }

        private static void AppendStatics(StringBuilder sb, HuedTile[] statics)
        {
            foreach (HuedTile tile in statics)
            {
                sb.Append($"0x{tile.Id:X} {tile.Z} {tile.Hue}\n\r");
            }
        }

        /// <summary>
        /// How tile (x, y) differs between the two maps, or empty when its block does not.
        /// </summary>
        private string DiffTip(int x, int y)
        {
            if (!BlockDiff(x >> 3, y >> 3))
            {
                return string.Empty;
            }

            StringBuilder sb = new StringBuilder();
            Tile customTile = _currentMap.Tiles.GetLandTile(x, y);
            Tile origTile = OriginalMap.Tiles.GetLandTile(x, y);

            if (customTile.Id != origTile.Id || customTile.Z != origTile.Z)
            {
                sb.Append($"Tile:\n\r0x{origTile.Id:X} {origTile.Z} -> 0x{customTile.Id:X} {customTile.Z}\n\r");
            }

            HuedTile[] customStatics = _currentMap.Tiles.GetStaticTiles(x, y);
            HuedTile[] origStatics = OriginalMap.Tiles.GetStaticTiles(x, y);

            if (customStatics.Length != origStatics.Length)
            {
                sb.Append("Statics:\n\rorig:\n\r");
                AppendStatics(sb, origStatics);
                sb.Append("new:\n\r");
                AppendStatics(sb, customStatics);
            }
            else
            {
                bool changed = false;
                for (int i = 0; i < customStatics.Length; i++)
                {
                    if (customStatics[i].Id != origStatics[i].Id
                        || customStatics[i].Z != origStatics[i].Z
                        || customStatics[i].Hue != origStatics[i].Hue)
                    {
                        if (!changed)
                        {
                            sb.Append("Statics diff:\n\r");
                            changed = true;
                        }

                        sb.Append($"0x{origStatics[i].Id:X} {origStatics[i].Z} {origStatics[i].Hue} -> 0x{customStatics[i].Id:X} {customStatics[i].Z} {customStatics[i].Hue}\n\r");
                    }
                }
            }

            return sb.ToString();
        }

        /// <summary>
        /// What the diff files of the shown map change at tile (x, y), or empty.
        /// </summary>
        private string PatchTip(int x, int y)
        {
            Map drawMap = showMap1ToolStripMenuItem.Checked
                ? OriginalMap
                : _currentMap;

            StringBuilder sb = new StringBuilder();

            if (drawMap?.Tiles.Patch.LandBlocksCount > 0 && drawMap.Tiles.Patch.IsLandBlockPatched(x >> 3, y >> 3))
            {
                Tile patchTile = drawMap.Tiles.Patch.GetLandTile(x, y);
                Tile origTile = drawMap.Tiles.GetLandTile(x, y, false);
                sb.Append($"Tile:\n\r0x{origTile.Id:X} {origTile.Z} -> 0x{patchTile.Id:X} {patchTile.Z}\n\r");
            }

            if (drawMap?.Tiles.Patch.StaticBlocksCount > 0 && drawMap.Tiles.Patch.IsStaticBlockPatched(x >> 3, y >> 3))
            {
                HuedTile[] patchStatics = drawMap.Tiles.Patch.GetStaticTiles(x, y);
                HuedTile[] origStatics = drawMap.Tiles.GetStaticTiles(x, y, false);

                sb.Append("Statics:\n\rorig:\n\r");
                AppendStatics(sb, origStatics);
                sb.Append("patch:\n\r");
                AppendStatics(sb, patchStatics);
            }

            return sb.ToString();
        }

        private void OnMouseUp(object sender, MouseEventArgs e)
        {
            _moving = false;
            Cursor = Cursors.Default;
        }

        private void OnPaint(object sender, PaintEventArgs e)
        {
            if (!_loaded)
            {
                return;
            }

            Map drawMap = showMap1ToolStripMenuItem.Checked ? OriginalMap : _currentMap;
            if (drawMap == null)
            {
                return;
            }

            if (_resizeDebouncer.IsPending && IsLastFrameCurrent(drawMap))
            {
                e.Graphics.DrawImageUnscaled(_lastFrame, _lastFrameOffset.X, _lastFrameOffset.Y);
                return;
            }

            // The buffers are about to be redrawn (or replaced): the old frame is gone either way.
            _lastFrame = null;

            int blockX = hScrollBar.Value >> 3;
            int blockY = vScrollBar.Value >> 3;
            // +16 (2 blocks of padding) so the sub-block scroll offset never reveals empty space
            // along the right/bottom edge of the viewport.
            int widthBlocks = ((int)Math.Ceiling(e.ClipRectangle.Width / _zoom) + 16) >> 3;
            int heightBlocks = ((int)Math.Ceiling(e.ClipRectangle.Height / _zoom) + 16) >> 3;

            int bufferPixelW = widthBlocks << 3;
            int bufferPixelH = heightBlocks << 3;
            _map = EnsureRenderBuffer(bufferPixelW, bufferPixelH);

            drawMap.GetImage(blockX, blockY, widthBlocks, heightBlocks, _map, true);

            if (_currentMap != null && showDifferencesToolStripMenuItem.Checked && _diffMasks != null)
            {
                DrawDiffOverlay(blockX, blockY, widthBlocks, heightBlocks);
            }

            if (markDiffToolStripMenuItem.Checked)
            {
                int count = drawMap.Tiles.Patch.LandBlocksCount + drawMap.Tiles.Patch.StaticBlocksCount;
                if (count > 0)
                {
                    using (Graphics graphics = Graphics.FromImage(_map))
                    {
                        int maxX = Math.Min(blockX + widthBlocks, drawMap.Width >> 3);
                        int maxY = Math.Min(blockY + heightBlocks, drawMap.Height >> 3);

                        int gx = 0;
                        for (int x = blockX; x < maxX; x++, gx += 8)
                        {
                            int gy = 0;
                            for (int y = blockY; y < maxY; y++, gy += 8)
                            {
                                if (drawMap.Tiles.Patch.IsLandBlockPatched(x, y))
                                {
                                    graphics.FillRectangle(Brushes.Azure, gx, gy, 8, 8);
                                    graphics.FillRectangle(Brushes.Azure, gx, 0, 8, 2);
                                    graphics.FillRectangle(Brushes.Azure, 0, gy, 2, 8);
                                }

                                if (drawMap.Tiles.Patch.IsStaticBlockPatched(x, y))
                                {
                                    graphics.FillRectangle(Brushes.Azure, gx, gy, 8, 8);
                                    graphics.FillRectangle(Brushes.Azure, gx, 0, 8, 2);
                                    graphics.FillRectangle(Brushes.Azure, 0, gy, 2, 8);
                                }
                            }
                        }
                    }
                }
            }

            Bitmap toDraw = Math.Abs(_zoom - 1.0) < 1e-6 ? _map : ZoomMap(_map, _zoom);

            // The render buffer starts at the block boundary (blockX * 8). Shift the draw position
            // by the sub-block portion of the scroll so viewport pixel 0 maps to the exact tile
            // the scrollbar points at.
            int subTileX = hScrollBar.Value - (blockX << 3);
            int subTileY = vScrollBar.Value - (blockY << 3);
            int drawOffsetX = (int)Math.Round(subTileX * _zoom);
            int drawOffsetY = (int)Math.Round(subTileY * _zoom);

            e.Graphics.DrawImageUnscaled(toDraw, -drawOffsetX, -drawOffsetY);

            _lastFrame = toDraw;
            _lastFrameOffset = new Point(-drawOffsetX, -drawOffsetY);
            _lastFrameMap = drawMap;
            _lastFrameScrollX = hScrollBar.Value;
            _lastFrameScrollY = vScrollBar.Value;
            _lastFrameZoom = _zoom;
            _lastFrameShowDiff = showDifferencesToolStripMenuItem.Checked;
            _lastFrameMarkDiff = markDiffToolStripMenuItem.Checked;
            _lastFrameDiffMasks = _diffMasks;
        }

        /// <summary>
        /// Whether the last frame still shows <paramref name="drawMap"/> as it would be drawn now, apart
        /// from the box's size.
        /// </summary>
        private bool IsLastFrameCurrent(Map drawMap)
        {
            return _lastFrame != null
                && ReferenceEquals(_lastFrameMap, drawMap)
                && _lastFrameScrollX == hScrollBar.Value
                && _lastFrameScrollY == vScrollBar.Value
                && _lastFrameZoom == _zoom
                && _lastFrameShowDiff == showDifferencesToolStripMenuItem.Checked
                && _lastFrameMarkDiff == markDiffToolStripMenuItem.Checked
                && ReferenceEquals(_lastFrameDiffMasks, _diffMasks);
        }

        /// <summary>
        /// Writes the red "diff" markers onto <see cref="_map"/> by locking its
        /// pixel buffer once and writing 16bpp pixels directly. Replaces the
        /// per-tile Graphics.DrawRectangle path that dominated drag/scroll cost
        /// when "Show Differences" was enabled.
        /// </summary>
        private unsafe void DrawDiffOverlay(int blockX, int blockY, int widthBlocks, int heightBlocks)
        {
            int maxX = Math.Min(blockX + widthBlocks, _diffWidthBlocks);
            int maxY = Math.Min(blockY + heightBlocks, _diffHeightBlocks);
            if (maxX <= blockX || maxY <= blockY)
            {
                return;
            }

            BitmapData bd = _map.LockBits(
                new Rectangle(0, 0, _map.Width, _map.Height),
                ImageLockMode.ReadWrite,
                PixelFormat.Format16bppRgb555);
            try
            {
                ushort* basePtr = (ushort*)bd.Scan0;
                int stride = bd.Stride >> 1; // pixels per row
                const ushort red = 0x7C00;   // R=31, G=0, B=0 in 5-5-5
                int mapHeightBlocks = _diffHeightBlocks;

                int gx = 0;
                for (int x = blockX; x < maxX; x++, gx += 8)
                {
                    int colBase = x * mapHeightBlocks;
                    int gy = 0;
                    for (int y = blockY; y < maxY; y++, gy += 8)
                    {
                        ulong mask = _diffMasks[colBase + y];
                        if (mask == 0)
                        {
                            continue;
                        }

                        while (mask != 0)
                        {
                            int bit = BitOperations.TrailingZeroCount(mask);
                            mask &= mask - 1; // clear lowest set bit
                            int xb = bit >> 3;
                            int yb = bit & 7;

                            int px = gx + xb;
                            int py = gy + yb;

                            // 1x1 tile pixel
                            basePtr[py * stride + px] = red;
                            // Top-edge column marker (1 col wide, 2 rows tall)
                            basePtr[px] = red;
                            basePtr[stride + px] = red;
                            // Left-edge row marker (2 cols wide, 1 row tall)
                            basePtr[py * stride + 0] = red;
                            basePtr[py * stride + 1] = red;
                        }
                    }
                }
            }
            finally
            {
                _map.UnlockBits(bd);
            }
        }

        private Bitmap EnsureRenderBuffer(int pixelWidth, int pixelHeight)
        {
            if (_renderBuffer != null
                && _renderBuffer.Width == pixelWidth
                && _renderBuffer.Height == pixelHeight)
            {
                return _renderBuffer;
            }

            _renderBuffer?.Dispose();
            _renderBuffer = new Bitmap(pixelWidth, pixelHeight, PixelFormat.Format16bppRgb555);
            return _renderBuffer;
        }

        private Bitmap ZoomMap(Bitmap source, double effectiveZoom)
        {
            int targetWidth = (int)(source.Width * effectiveZoom);
            int targetHeight = (int)(source.Height * effectiveZoom);

            if (targetWidth <= 0 || targetHeight <= 0)
            {
                return source;
            }

            if (_zoomBuffer == null || _zoomBuffer.Width != targetWidth || _zoomBuffer.Height != targetHeight)
            {
                _zoomBufferGraphics?.Dispose();
                _zoomBuffer?.Dispose();
                _zoomBuffer = new Bitmap(targetWidth, targetHeight, PixelFormat.Format32bppArgb);
                _zoomBufferGraphics = Graphics.FromImage(_zoomBuffer);
                _zoomBufferGraphics.InterpolationMode = InterpolationMode.NearestNeighbor;
                _zoomBufferGraphics.PixelOffsetMode = PixelOffsetMode.Half;
            }

            _zoomBufferGraphics.DrawImage(source, new Rectangle(0, 0, targetWidth, targetHeight));
            return _zoomBuffer;
        }

        private void OnResize(object sender, EventArgs e)
        {
            if (!_loaded)
            {
                return;
            }

            ChangeScrollBar();
            _resizeDebouncer.Restart();
            pictureBox.Invalidate();
        }

        private void OnResizeSettled()
        {
            pictureBox.Invalidate();
        }

        private void ChangeScrollBar()
        {
            hScrollBar.Maximum = OriginalMap.Width;
            hScrollBar.Maximum -= Round((int)(pictureBox.ClientSize.Width / _zoom) - 8);

            if (_zoom >= 1)
            {
                hScrollBar.Maximum += (int)(40 * _zoom);
            }
            else if (_zoom < 1)
            {
                hScrollBar.Maximum += (int)(40 / _zoom);
            }

            hScrollBar.Maximum = Math.Max(0, Round(hScrollBar.Maximum));
            vScrollBar.Maximum = OriginalMap.Height;
            vScrollBar.Maximum -= Round((int)(pictureBox.ClientSize.Height / _zoom) - 8);

            if (_zoom >= 1)
            {
                vScrollBar.Maximum += (int)(40 * _zoom);
            }
            else if (_zoom < 1)
            {
                vScrollBar.Maximum += (int)(40 / _zoom);
            }

            vScrollBar.Maximum = Math.Max(0, Round(vScrollBar.Maximum));
        }

        private void SetScrollBarValues()
        {
            hScrollBar.Minimum = 0;
            vScrollBar.Minimum = 0;

            ChangeScrollBar();

            hScrollBar.LargeChange = 40;
            hScrollBar.SmallChange = 8;
            hScrollBar.Value = 0;

            vScrollBar.LargeChange = 40;
            vScrollBar.SmallChange = 8;
            vScrollBar.Value = 0;
        }

        private const double MinZoom = 0.25;
        private const double MaxZoom = 4;

        private void OnMouseWheel(object sender, MouseEventArgs e)
        {
            // Position-from-cursor for DoZoom's recenter math; mirrors what the
            // context-menu opening handler does so wheel and right-click+zoom
            // land at the same place.
            UpdateCurrentPointFromMouse();

            if (e.Delta > 0)
            {
                OnZoomPlus(sender, EventArgs.Empty);
            }
            else if (e.Delta < 0)
            {
                OnZoomMinus(sender, EventArgs.Empty);
            }
        }

        private void UpdateCurrentPointFromMouse()
        {
            _currentPoint = pictureBox.PointToClient(MousePosition);
            _currentPoint.X = (int)(_currentPoint.X / _zoom);
            _currentPoint.Y = (int)(_currentPoint.Y / _zoom);
            _currentPoint.X += hScrollBar.Value;
            _currentPoint.Y += vScrollBar.Value;
        }

        private void OnZoomPlus(object sender, EventArgs e)
        {
            if (_zoom * 2 > MaxZoom)
            {
                return;
            }

            _zoom *= 2;

            DoZoom();
        }

        private void OnZoomMinus(object sender, EventArgs e)
        {
            if (_zoom / 2 < MinZoom)
            {
                return;
            }

            _zoom /= 2;

            DoZoom();
        }

        private void DoZoom()
        {
            ForgetTipTile();
            ChangeScrollBar();

            ZoomLabel.Text = $"Zoom: {_zoom}";

            int x = Math.Max(0, _currentPoint.X - ((int)(pictureBox.ClientSize.Width / _zoom) / 2));
            int y = Math.Max(0, _currentPoint.Y - ((int)(pictureBox.ClientSize.Height / _zoom) / 2));

            x = Math.Min(x, hScrollBar.Maximum);
            y = Math.Min(y, vScrollBar.Maximum);

            hScrollBar.Value = Round(x);
            vScrollBar.Value = Round(y);

            pictureBox.Invalidate();
        }

        private void OnOpeningContext(object sender, CancelEventArgs e)
        {
            UpdateCurrentPointFromMouse();
        }

        private void OnClickBrowseLoc(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Select directory containing the map files";
                dialog.ShowNewFolderButton = false;
                if (dialog.ShowDialog() == DialogResult.OK)
                {
                    toolStripTextBox1.Text = dialog.SelectedPath;
                }
            }
        }

        private void OnClickLoad(object sender, EventArgs e)
        {
            string path = toolStripTextBox1.Text;
            if (Directory.Exists(path) && IsLoadedMapFile(path))
            {
                MessageBox.Show(
                    "The selected directory contains the same map file that is currently loaded.\n\n" +
                    "Choose a different directory to compare against.",
                    "Same File",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            ChangeMap();
        }

        /// <summary>
        /// True if the map file the second map would read from <paramref name="path"/> is the loaded
        /// one. Checks the file TileMatrix opens: map{FileIndex}.mul, then the UOP.
        /// </summary>
        private bool IsLoadedMapFile(string path)
        {
            int fileIndex = OriginalMap.FileIndex;
            foreach (string name in new[] { $"map{fileIndex}.mul", $"map{fileIndex}LegacyMUL.uop" })
            {
                string candidate = Path.Combine(path, name);
                if (File.Exists(candidate))
                {
                    return CompareFiles.IsLoadedClientFile(Primary, candidate, name);
                }
            }

            return false;
        }

        private void ChangeMap()
        {
            ForgetTipTile();
            SetScrollBarValues();

            string path = toolStripTextBox1.Text;

            // A running calculation would reopen the files closed below.
            CancelDiffs();

            try
            {
                if (Directory.Exists(path))
                {
                    // Release the replaced map's files.
                    Map previous = _currentMap;
                    _currentMap = Primary.Maps.Custom = Primary.Maps.CreateMap(path, OriginalMap.FileIndex, _currentMapId, OriginalMap.Width, OriginalMap.Height);
                    previous?.CloseStreams();
                }

                // The map files are not touched by the Map ctor - TileMatrix is built lazily and only
                // parses the .uop on the first block read, which happens here. A compressed map UOP
                // throws NotSupportedException from that parse, and every later access rethrows.
                if (_currentMap != null)
                {
                    Span<Tile> probe = stackalloc Tile[64];
                    _currentMap.Tiles.ReadLandBlock(0, 0, true, probe);
                }

                CalculateDiffs();
            }
            catch (Exception ex) when (IsMapLoadError(ex))
            {
                DropSecondMap(ex.Message);
            }

            pictureBox.Invalidate();
        }

        private static bool IsMapLoadError(Exception ex)
        {
            return ex is NotSupportedException or IOException or ArgumentException or IndexOutOfRangeException;
        }

        /// <summary>
        /// Closes the second map after it failed to load, so that OnPaint and OnMouseMove do not re-enter its
        /// TileMatrix and throw again on the UI thread.
        /// </summary>
        private void DropSecondMap(string message)
        {
            CancelDiffs();

            _currentMap?.CloseStreams();
            _currentMap = Primary.Maps.Custom = null;
            _diffMasks = null;
            _diffWidthBlocks = 0;
            _diffHeightBlocks = 0;

            showMap1ToolStripMenuItem.Checked = true;
            showMap2ToolStripMenuItem.Checked = false;

            MessageBox.Show(message, "Map could not be loaded", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void ResetCheckedMap()
        {
            feluccaToolStripMenuItem.Checked = false;
            trammelToolStripMenuItem.Checked = false;
            malasToolStripMenuItem.Checked = false;
            ilshenarToolStripMenuItem.Checked = false;
            tokunoToolStripMenuItem.Checked = false;
            terMurToolStripMenuItem.Checked = false;
        }

        private void OnClickChangeFelucca(object sender, EventArgs e)
        {
            if (feluccaToolStripMenuItem.Checked)
            {
                return;
            }

            ResetCheckedMap();

            feluccaToolStripMenuItem.Checked = true;

            _currentMapId = 0;

            ChangeMap();
        }

        private void OnClickChangeTrammel(object sender, EventArgs e)
        {
            if (trammelToolStripMenuItem.Checked)
            {
                return;
            }

            ResetCheckedMap();

            trammelToolStripMenuItem.Checked = true;

            _currentMapId = 1;

            ChangeMap();
        }

        private void OnClickChangeIlshenar(object sender, EventArgs e)
        {
            if (ilshenarToolStripMenuItem.Checked)
            {
                return;
            }

            ResetCheckedMap();

            ilshenarToolStripMenuItem.Checked = true;

            _currentMapId = 2;

            ChangeMap();
        }

        private void OnClickChangeMalas(object sender, EventArgs e)
        {
            if (malasToolStripMenuItem.Checked)
            {
                return;
            }

            ResetCheckedMap();

            malasToolStripMenuItem.Checked = true;

            _currentMapId = 3;

            ChangeMap();
        }

        private void OnClickChangeTokuno(object sender, EventArgs e)
        {
            if (tokunoToolStripMenuItem.Checked)
            {
                return;
            }

            ResetCheckedMap();

            tokunoToolStripMenuItem.Checked = true;

            _currentMapId = 4;

            ChangeMap();
        }

        private void OnClickChangeTerMur(object sender, EventArgs e)
        {
            if (terMurToolStripMenuItem.Checked)
            {
                return;
            }

            ResetCheckedMap();

            terMurToolStripMenuItem.Checked = true;

            _currentMapId = 5;

            ChangeMap();
        }

        private void OnClickShowDiff(object sender, EventArgs e)
        {
            pictureBox.Invalidate();
        }

        private void OnClickShowMap2(object sender, EventArgs e)
        {
            if (showMap2ToolStripMenuItem.Checked || _currentMap == null)
            {
                return;
            }

            showMap1ToolStripMenuItem.Checked = false;
            showMap2ToolStripMenuItem.Checked = true;
            ForgetTipTile();

            pictureBox.Invalidate();
        }

        private void OnClickShowMap1(object sender, EventArgs e)
        {
            if (showMap1ToolStripMenuItem.Checked)
            {
                return;
            }

            showMap2ToolStripMenuItem.Checked = false;
            showMap1ToolStripMenuItem.Checked = true;
            ForgetTipTile();

            pictureBox.Invalidate();
        }

        private void OnClickMarkDiff(object sender, EventArgs e)
        {
            ForgetTipTile();
            pictureBox.Invalidate();
        }

        private bool BlockDiff(int x, int y)
        {
            if (_diffMasks == null)
            {
                return false;
            }

            if (x < 0 || y < 0 || x >= _diffWidthBlocks || y >= _diffHeightBlocks)
            {
                return false;
            }

            return _diffMasks[x * _diffHeightBlocks + y] != 0;
        }

        /// <summary>
        /// Starts calculating the difference masks of the shown maps on a worker. Until they arrive nothing
        /// is marked as different; a newer request, a reload or disposal drops them.
        /// </summary>
        private void CalculateDiffs()
        {
            ForgetTipTile();
            CancelDiffs();

            _diffMasks = null;
            _diffWidthBlocks = 0;
            _diffHeightBlocks = 0;

            if (_currentMap == null || OriginalMap == null)
            {
                return;
            }

            Map custom = _currentMap;
            TileMatrix customTiles = custom.Tiles;
            TileMatrix originalTiles = OriginalMap.Tiles;
            int width = custom.Width >> 3;
            int height = custom.Height >> 3;

            int version = ++_diffVersion;
            CancellationTokenSource cancel = new CancellationTokenSource();
            CancellationToken token = cancel.Token;
            CoalescedProgress progress = new CoalescedProgress(done => ShowDiffProgress(done, width), false, 100);

            _diffCancel = cancel;
            _diffProgress = progress;
            ShowDiffProgress(0, width);

            Task<ulong[]> task = Task.Run(() => CalculateDiffMasks(customTiles, originalTiles, width, height, progress, token), token);
            _diffTask = task;

            _ = PublishDiffsAsync(task, version, custom, width, height);
        }

        /// <summary>
        /// Waits for <paramref name="task"/> and, on the UI thread, publishes its masks unless a newer request
        /// or a cancellation superseded it. Observes every exception of the worker.
        /// </summary>
        private async Task PublishDiffsAsync(Task<ulong[]> task, int version, Map custom, int width, int height)
        {
            ulong[] masks = null;
            Exception error = null;

            try
            {
                masks = await task;
            }
            catch (OperationCanceledException)
            {
                // Superseded.
            }
            catch (ObjectDisposedException)
            {
                // The map or the client was closed under the worker.
            }
            catch (Exception ex)
            {
                error = ex;
            }

            if (version != _diffVersion || IsDisposed || !ReferenceEquals(custom, _currentMap))
            {
                return;
            }

            EndDiffRun();

            if (error != null)
            {
                DropSecondMap(error.Message);
                pictureBox.Invalidate();
                return;
            }

            if (masks == null)
            {
                return;
            }

            _diffMasks = masks;
            _diffWidthBlocks = width;
            _diffHeightBlocks = height;
            ForgetTipTile();
            pictureBox.Invalidate();
        }

        /// <summary>
        /// Drops the result of a running calculation and waits for its worker to stop, so that it no longer
        /// reads the maps' files. The worker stops at the next block.
        /// </summary>
        private void CancelDiffs()
        {
            ++_diffVersion;

            Task task = _diffTask;
            if (task != null)
            {
                _diffCancel.Cancel();
                try
                {
                    task.Wait();
                }
                catch (AggregateException)
                {
                    // Cancelled or failed: the result is dropped either way.
                }
            }

            EndDiffRun();
        }

        private void EndDiffRun()
        {
            _diffTask = null;
            _diffCancel?.Dispose();
            _diffCancel = null;
            _diffProgress?.Dispose();
            _diffProgress = null;

            if (!_diffStatusLabel.IsDisposed)
            {
                _diffStatusLabel.Visible = false;
            }
        }

        private void ShowDiffProgress(int columnsDone, int columns)
        {
            int percent = columns > 0 ? (int)(Math.Max(0, columnsDone) * 100L / columns) : 0;
            _diffStatusLabel.Text = $"Comparing maps: {percent}%";
            _diffStatusLabel.Visible = true;
        }

        /// <summary>
        /// One mask per block of <paramref name="custom"/> (index x * height + y), bit (x &lt;&lt; 3 | y)
        /// set for each cell whose land tile or statics differ from <paramref name="original"/>'s.
        /// Reads the blocks without caching them, so the two facets are not left in memory. Safe on a worker:
        /// the matrices lock their own reads.
        /// </summary>
        /// <param name="progress">Receives the number of block columns done; may be null.</param>
        /// <param name="cancellationToken">Checked before each block.</param>
        internal static ulong[] CalculateDiffMasks(TileMatrix custom, TileMatrix original, int width, int height,
            IProgress<int> progress, CancellationToken cancellationToken)
        {
            ulong[] masks = new ulong[width * height];
            Span<Tile> customTiles = stackalloc Tile[64];
            Span<Tile> origTiles = stackalloc Tile[64];

            for (int x = 0; x < width; ++x)
            {
                for (int y = 0; y < height; ++y)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    custom.ReadLandBlock(x, y, true, customTiles);
                    original.ReadLandBlock(x, y, true, origTiles);

                    // Same bit layout as the land mask below: (cell x << 3) | cell y.
                    ulong mask = custom.CompareStaticBlock(x, y, true, original, true);
                    for (int xb = 0; xb < 8; xb++)
                    {
                        for (int yb = 0; yb < 8; yb++)
                        {
                            int tileIdx = (yb << 3) + xb;
                            if (customTiles[tileIdx].Id != origTiles[tileIdx].Id
                             || customTiles[tileIdx].Z != origTiles[tileIdx].Z)
                            {
                                mask |= 1UL << ((xb << 3) | yb);
                            }
                        }
                    }

                    masks[x * height + y] = mask;
                }

                progress?.Report(x + 1);
            }

            return masks;
        }

        private void HandleScroll(object sender, ScrollEventArgs e)
        {
            pictureBox.Invalidate();
        }

        private void RequestDragRepaint()
        {
            if (!_dragRepaintTimer.IsRunning || _dragRepaintTimer.ElapsedMilliseconds >= DragRepaintIntervalMs)
            {
                _dragInvalidatePending = false;
                _dragRepaintTimer.Restart();
                pictureBox.Invalidate();
                return;
            }

            // Coalesce into a trailing-edge repaint so the final position always lands on screen.
            if (_dragInvalidatePending)
            {
                return;
            }

            _dragInvalidatePending = true;
            if (_dragTrailTimer == null)
            {
                _dragTrailTimer = new System.Windows.Forms.Timer { Interval = DragRepaintIntervalMs };
                _dragTrailTimer.Tick += OnDragTrailTick;
            }
            _dragTrailTimer.Stop();
            _dragTrailTimer.Interval = Math.Max(1, DragRepaintIntervalMs - (int)_dragRepaintTimer.ElapsedMilliseconds);
            _dragTrailTimer.Start();
        }

        private void OnDragTrailTick(object sender, EventArgs e)
        {
            _dragTrailTimer.Stop();
            if (!_dragInvalidatePending)
            {
                return;
            }
            _dragInvalidatePending = false;
            _dragRepaintTimer.Restart();
            pictureBox.Invalidate();
        }
    }
}
