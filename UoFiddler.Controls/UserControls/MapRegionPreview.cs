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
using System.Threading;
using System.Windows.Forms;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Ultima;
using Ultima.Gdi;
using Ultima.Imaging;
using Ultima.Maps;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Controls.UserControls
{
    public enum MapPreviewMode
    {
        /// <summary>Shows the selection but does not let it be changed.</summary>
        ReadOnly,

        /// <summary>Dragging with the left button draws a new selection rectangle.</summary>
        Rectangle,

        /// <summary>Dragging with the left button moves the selection without changing its size.</summary>
        MoveFixedSize
    }

    /// <summary>
    /// Draws a window of a map facet with a block-aligned selection rectangle over it, so a region
    /// can be seen and placed rather than only typed. The left button sets the region (and, with
    /// <see cref="AllowAdjustSelection"/>, moves or resizes it), the right or middle button pans, the
    /// wheel zooms towards the pointer and a double click re-fits.
    /// </summary>
    /// <remarks>
    /// Paints like the Map tab: <see cref="Map.DrawCached"/> fills a buffer from the block caches, the
    /// blocks it misses go to a <see cref="MapBlockLoader"/>, and the buffer is refilled as they land.
    /// The buffer is refilled only when the blocks on screen, the resolution or the map change, so a
    /// pan within a block or a selection drag only redraws it, scaled, at the view's fractional offset.
    /// </remarks>
    public sealed partial class MapRegionPreview : UserControl
    {
        /// <summary>Blocks of context left around the selection when the view is framed on it.</summary>
        private const int DefaultMarginBlocks = 6;

        /// <summary>How far one wheel notch zooms.</summary>
        private const double WheelZoomFactor = 1.3d;

        /// <summary>The longest side, in pixels, the overlay buffer is allowed before it drops a resolution.</summary>
        private const int MaxOverlayPixels = 4096;

        private readonly MapPreviewViewport _viewport = new MapPreviewViewport();

        // The blocks the last refill found missing, reused across refills.
        private readonly List<Point> _missing = new List<Point>();
        private readonly List<Point> _overlayMissing = new List<Point>();

        // Paint resources, created on first use and kept for the life of the control.
        private SolidBrush _highlightBrush;
        private SolidBrush _noteBrush;
        private Pen _shadowPen;
        private Pen _selectionPen;

        // Render the blocks the buffers miss off the UI thread; created on first use.
        private MapBlockLoader _loader;
        private MapBlockLoader _overlayLoader;

        // Each buffer is a bitmap and the image DrawCached fills, copied into it; the same size, UI thread only.
        private Bitmap _buffer;
        private UoImage _bufferImage;
        private BufferKey _bufferKey;
        private bool _bufferDirty = true;

        private Bitmap _overlayBuffer;
        private UoImage _overlayImage;
        private BufferKey _overlayKey;
        private bool _overlayDirty = true;

        private Map _map;
        private MapSize _mapSize;
        private bool _showStatics = true;
        private BlockRectangle _selection;
        private Map _overlayMap;
        private BlockRectangle _overlaySelection;
        private string _message;

        /// <summary>
        /// False until the view has been framed on the selection. Deliberately not re-framed on every
        /// selection change: drawing a region must not move the map out from under the hand drawing it.
        /// </summary>
        private bool _viewFramed;

        private bool _dragging;
        private BlockRectangle _dragOrigin;
        private Point _dragStartBlock;

        // What the drag grabbed: None draws a new rectangle (or centres a fixed-size one on the pointer),
        // anything else moves or resizes the selection from where the drag started.
        private MapPreviewHit _dragHit;
        private Point _dragStartPoint;

        private bool _panning;
        private MouseButtons _panButton;
        private Point _panLast;

        public MapRegionPreview()
        {
            InitializeComponent();

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            _viewport.Resize(ClientSize);
        }

        /// <summary>Raised when a drag changed <see cref="Selection"/>.</summary>
        public event EventHandler SelectionChanged;

        /// <summary>Raised when <see cref="HoverTile"/> changed.</summary>
        public event EventHandler HoverTileChanged;

        /// <summary>The tile under the pointer, or null when the pointer is off the map or the panel.</summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Point? HoverTile { get; private set; }

        /// <summary>
        /// In <see cref="MapPreviewMode.Rectangle"/>, lets a drag inside the selection move it and a drag
        /// on an edge or corner resize it; a drag elsewhere still draws a new one. Off by default.
        /// </summary>
        [DefaultValue(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool AllowAdjustSelection { get; set; }

        /// <summary>The logger the block loaders write to. Set by the owner; logs nothing by default.</summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ILogger<MapBlockLoader> LoaderLogger { get; set; } = NullLogger<MapBlockLoader>.Instance;

        /// <summary>
        /// The facet to draw. May be built on a directory other than the loaded client. Replacing it
        /// stops the loader first, so nothing reads the old map afterwards.
        /// </summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Map Map
        {
            get => _map;
            set
            {
                if (ReferenceEquals(_map, value))
                {
                    return;
                }

                _loader?.Cancel();
                _map = value;
                _bufferDirty = true;

                ResetView();
            }
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public MapSize MapSize
        {
            get => _mapSize;
            set
            {
                if (_mapSize == value)
                {
                    return;
                }

                _mapSize = value;
                _viewport.MapSize = value;

                ResetView();
            }
        }

        [DefaultValue(true)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool ShowStatics
        {
            get => _showStatics;
            set
            {
                if (_showStatics == value)
                {
                    return;
                }

                _showStatics = value;
                Invalidate();
            }
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public MapPreviewMode Mode { get; set; } = MapPreviewMode.ReadOnly;

        /// <summary>
        /// Draws the selection in the colour meant for a dark background. Off by default; the owner sets it
        /// from the app's dark mode setting, and <see cref="Control.BackColor"/> from the profile's preview
        /// background colour, right after creating the control.
        /// </summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool DarkMode { get; set; }

        /// <summary>
        /// The block rectangle outlined on top of the map. Setting one that is off screen brings the
        /// view to it; one still on screen leaves the view where the user put it.
        /// </summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public BlockRectangle Selection
        {
            get => _selection;
            set
            {
                if (Same(_selection, value))
                {
                    return;
                }

                bool wasVisible = _viewFramed && !_viewport.IsEmpty && Intersects(_viewport.VisibleBlocks, value);

                _selection = value;

                if (!wasVisible)
                {
                    _viewFramed = false;
                }

                Invalidate();
            }
        }

        /// <summary>
        /// Optional second map whose <see cref="OverlaySelection"/> is drawn inside
        /// <see cref="Selection"/>, so a destination panel can show the piece that will land there
        /// rather than an empty outline.
        /// </summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Map OverlayMap
        {
            get => _overlayMap;
            set
            {
                if (ReferenceEquals(_overlayMap, value))
                {
                    return;
                }

                _overlayLoader?.Cancel();
                _overlayMap = value;
                _overlayDirty = true;

                Invalidate();
            }
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public BlockRectangle OverlaySelection
        {
            get => _overlaySelection;
            set
            {
                if (Same(_overlaySelection, value))
                {
                    return;
                }

                _overlaySelection = value;
                Invalidate();
            }
        }

        /// <summary>Tints the blocks it returns true for. Used to mark blocks a diff covers.</summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Func<int, int, bool> BlockHighlight { get; set; }

        /// <summary>Shown instead of a render, for "choose a folder first" and the like.</summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string Message
        {
            get => _message;
            set
            {
                if (string.Equals(_message, value, StringComparison.Ordinal))
                {
                    return;
                }

                _message = value;
                Invalidate();
            }
        }

        /// <summary>True when part of the selection lies outside the panel.</summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool SelectionTruncated
        {
            get
            {
                if (!EnsureView())
                {
                    return false;
                }

                RectangleF rectangle = _viewport.ToScreen(_selection);

                return rectangle.Left < -0.5f || rectangle.Top < -0.5f ||
                       rectangle.Right > ClientSize.Width + 0.5f || rectangle.Bottom > ClientSize.Height + 0.5f;
            }
        }

        /// <summary>The facet blocks the panel is showing, whole blocks.</summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public BlockRectangle Window => EnsureView() ? _viewport.VisibleBlocks : default;

        /// <summary>Redraws the map and the overlay from the block caches.</summary>
        public void Rebuild()
        {
            _bufferDirty = true;
            _overlayDirty = true;

            Invalidate();
        }

        /// <summary>Drops the pan and zoom back to framing the selection.</summary>
        public void ResetView()
        {
            _viewFramed = false;

            Invalidate();
        }

        /// <summary>Frames the selection with a margin of context around it.</summary>
        public void FitSelection()
        {
            ResetView();
        }

        /// <summary>Zooms out to the whole facet.</summary>
        public void FitMap()
        {
            if (_viewport.IsEmpty)
            {
                return;
            }

            _viewport.FitMap();
            _viewFramed = true;

            Invalidate();
        }

        private MapBlockLoader Loader =>
            _loader ??= new MapBlockLoader(UiContext(), OnBlocksLoaded, LoaderLogger ?? NullLogger<MapBlockLoader>.Instance);

        private MapBlockLoader OverlayLoader =>
            _overlayLoader ??= new MapBlockLoader(UiContext(), OnOverlayBlocksLoaded,
                LoaderLogger ?? NullLogger<MapBlockLoader>.Instance);

        private static SynchronizationContext UiContext()
        {
            return SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        }

        private void OnBlocksLoaded()
        {
            if (IsDisposed)
            {
                return;
            }

            _bufferDirty = true;
            Invalidate();
        }

        private void OnOverlayBlocksLoaded()
        {
            if (IsDisposed)
            {
                return;
            }

            _overlayDirty = true;
            Invalidate();
        }

        /// <summary>Frames the selection the first time there is a map and a panel to frame it in.</summary>
        private bool EnsureView()
        {
            if (_viewport.IsEmpty)
            {
                return false;
            }

            if (!_viewFramed)
            {
                _viewport.Frame(_selection, DefaultMarginBlocks);
                _viewFramed = true;
            }

            return _viewport.Scale > 0;
        }

        private static bool Intersects(BlockRectangle window, BlockRectangle selection)
        {
            return selection.BlockX2 >= window.BlockX1 && selection.BlockX1 <= window.BlockX2 &&
                   selection.BlockY2 >= window.BlockY1 && selection.BlockY1 <= window.BlockY2;
        }

        private static bool Same(BlockRectangle a, BlockRectangle b)
        {
            return a.BlockX1 == b.BlockX1 && a.BlockY1 == b.BlockY1 &&
                   a.BlockX2 == b.BlockX2 && a.BlockY2 == b.BlockY2;
        }

        /// <summary>
        /// Makes sure <paramref name="bitmap"/> and <paramref name="image"/> hold at least <paramref name="width"/> x
        /// <paramref name="height"/> pixels, replacing both when too small or far too large.
        /// </summary>
        private static void EnsureBitmap(ref Bitmap bitmap, ref UoImage image, int width, int height)
        {
            if (bitmap != null && bitmap.Width >= width && bitmap.Height >= height &&
                (long)bitmap.Width * bitmap.Height <= 4L * width * height)
            {
                return;
            }

            bitmap?.Dispose();
            image = Map.CreateTarget(width, height, MapAltitudeMode.Normal);
            bitmap = new Bitmap(width, height, PixelFormat.Format16bppRgb555);
        }

        /// <summary>Refills the map buffer from the caches when what it shows has changed.</summary>
        private bool RefillBuffer(BlockRectangle blocks, int mipShift)
        {
            BufferKey key = new BufferKey(_map, blocks.BlockX1, blocks.BlockY1, blocks.BlockWidth, blocks.BlockHeight,
                mipShift, _showStatics);

            if (!_bufferDirty && _buffer != null && key == _bufferKey)
            {
                return true;
            }

            EnsureBitmap(ref _buffer, ref _bufferImage, blocks.BlockWidth << mipShift, blocks.BlockHeight << mipShift);

            _missing.Clear();

            try
            {
                _map.DrawCached(blocks.BlockX1, blocks.BlockY1, blocks.BlockWidth, blocks.BlockHeight, _bufferImage,
                    _showStatics, MapAltitudeMode.Normal, mipShift, _missing);
            }
            catch (ObjectDisposedException)
            {
                // The map was closed under the panel; its owner is going away.
                return false;
            }

            _bufferImage.CopyTo(_buffer);
            _bufferKey = key;
            _bufferDirty = false;

            Loader.Request(_map, _showStatics, MapAltitudeMode.Normal, mipShift, _missing,
                new Rectangle(blocks.BlockX1, blocks.BlockY1, blocks.BlockWidth, blocks.BlockHeight));

            return true;
        }

        /// <summary>
        /// Refills the overlay buffer when its region, resolution or map changed. A pan does not touch it.
        /// </summary>
        private bool RefillOverlay(int mipShift)
        {
            BlockRectangle blocks = _overlaySelection;

            if (blocks.BlockWidth <= 0 || blocks.BlockHeight <= 0)
            {
                return false;
            }

            // A large piece does not need more pixels than fit a big screen.
            while (mipShift > 1 &&
                   ((blocks.BlockWidth << mipShift) > MaxOverlayPixels || (blocks.BlockHeight << mipShift) > MaxOverlayPixels))
            {
                mipShift--;
            }

            BufferKey key = new BufferKey(_overlayMap, blocks.BlockX1, blocks.BlockY1, blocks.BlockWidth,
                blocks.BlockHeight, mipShift, _showStatics);

            if (!_overlayDirty && _overlayBuffer != null && key == _overlayKey)
            {
                return true;
            }

            EnsureBitmap(ref _overlayBuffer, ref _overlayImage, blocks.BlockWidth << mipShift, blocks.BlockHeight << mipShift);

            _overlayMissing.Clear();

            try
            {
                _overlayMap.DrawCached(blocks.BlockX1, blocks.BlockY1, blocks.BlockWidth, blocks.BlockHeight,
                    _overlayImage, _showStatics, MapAltitudeMode.Normal, mipShift, _overlayMissing);
            }
            catch (ObjectDisposedException)
            {
                return false;
            }

            _overlayImage.CopyTo(_overlayBuffer);
            _overlayKey = key;
            _overlayDirty = false;

            OverlayLoader.Request(_overlayMap, _showStatics, MapAltitudeMode.Normal, mipShift, _overlayMissing,
                new Rectangle(blocks.BlockX1, blocks.BlockY1, blocks.BlockWidth, blocks.BlockHeight), prefetch: false);

            return true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);

            if (!string.IsNullOrEmpty(_message))
            {
                DrawCentredText(g, _message);

                return;
            }

            if (_map == null || !EnsureView())
            {
                DrawCentredText(g, "Rendering...");

                return;
            }

            BlockRectangle visible = _viewport.VisibleBlocks;
            int mipShift = _viewport.MipShift;

            if (!RefillBuffer(visible, mipShift))
            {
                return;
            }

            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;

            DrawBuffer(g, _buffer, _bufferKey, _viewport.ToScreen(visible));
            DrawHighlights(g, visible);
            DrawOverlay(g, mipShift);
            DrawSelection(g);

            if (SelectionTruncated)
            {
                DrawNote(g, "the region runs past the view - zoom out with the wheel to see all of it");
            }
            else if (_loader?.HasPendingVisible == true || (_overlayMap != null && _overlayLoader?.HasPendingVisible == true))
            {
                DrawNote(g, "rendering...");
            }
        }

        /// <summary>Draws the part of a buffer its key covers into <paramref name="target"/>.</summary>
        private static void DrawBuffer(Graphics g, Bitmap buffer, BufferKey key, RectangleF target)
        {
            RectangleF source = new RectangleF(0, 0, key.Width << key.MipShift, key.Height << key.MipShift);

            g.DrawImage(buffer, target, source, GraphicsUnit.Pixel);
        }

        private void DrawHighlights(Graphics g, BlockRectangle visible)
        {
            if (BlockHighlight == null)
            {
                return;
            }

            _highlightBrush ??= new SolidBrush(Color.FromArgb(90, Color.Gold));

            float scale = (float)_viewport.Scale;

            for (int x = visible.BlockX1; x <= visible.BlockX2; ++x)
            {
                for (int y = visible.BlockY1; y <= visible.BlockY2; ++y)
                {
                    if (!BlockHighlight(x, y))
                    {
                        continue;
                    }

                    RectangleF block = _viewport.ToScreen(new BlockRectangle(x, y, x, y));

                    g.FillRectangle(_highlightBrush, block.X, block.Y, Math.Max(1f, scale), Math.Max(1f, scale));
                }
            }
        }

        private void DrawOverlay(Graphics g, int mipShift)
        {
            if (_overlayMap == null || !RefillOverlay(mipShift))
            {
                return;
            }

            DrawBuffer(g, _overlayBuffer, _overlayKey, _viewport.ToScreen(_selection));
        }

        private void DrawSelection(Graphics g)
        {
            RectangleF rectangle = _viewport.ToScreen(_selection);
            rectangle.Width = Math.Max(1f, rectangle.Width);
            rectangle.Height = Math.Max(1f, rectangle.Height);

            _shadowPen ??= new Pen(Color.FromArgb(160, Color.Black), 3f);
            _selectionPen ??= new Pen(DarkMode ? Color.OrangeRed : Color.Red, 1.5f);
            _selectionPen.Color = DarkMode ? Color.OrangeRed : Color.Red;

            g.DrawRectangle(_shadowPen, rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height);
            g.DrawRectangle(_selectionPen, rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height);
        }

        private void DrawCentredText(Graphics g, string text)
        {
            SizeF size = g.MeasureString(text, Font);

            g.DrawString(text, Font, SystemBrushes.ControlText,
                (ClientSize.Width - size.Width) / 2f, (ClientSize.Height - size.Height) / 2f);
        }

        private void DrawNote(Graphics g, string text)
        {
            SizeF size = g.MeasureString(text, Font);

            _noteBrush ??= new SolidBrush(Color.FromArgb(170, Color.Black));
            g.FillRectangle(_noteBrush, 0, ClientSize.Height - size.Height, ClientSize.Width, size.Height);

            g.DrawString(text, Font, Brushes.White, 2, ClientSize.Height - size.Height);
        }

        private bool TryBlockAt(Point location, out Point block)
        {
            if (!EnsureView())
            {
                block = Point.Empty;

                return false;
            }

            block = _viewport.BlockAt(location);

            return true;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);

            if (e.Button is MouseButtons.Right or MouseButtons.Middle)
            {
                if (!_panning && !_dragging)
                {
                    _panning = true;
                    _panButton = e.Button;
                    _panLast = e.Location;
                    Cursor = Cursors.SizeAll;
                }

                return;
            }

            if (e.Button != MouseButtons.Left || _panning || Mode == MapPreviewMode.ReadOnly ||
                !TryBlockAt(e.Location, out Point block))
            {
                return;
            }

            _dragging = true;
            _dragStartBlock = block;
            _dragStartPoint = e.Location;
            _dragOrigin = _selection;
            _dragHit = GrabAt(e.Location);

            if (_dragHit != MapPreviewHit.None)
            {
                // Moves or resizes from here on; a click without a drag changes nothing.
                return;
            }

            if (Mode == MapPreviewMode.Rectangle)
            {
                SetSelection(new BlockRectangle(block.X, block.Y, block.X, block.Y));
            }
            else
            {
                MoveSelectionTo(block);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            UpdateHover(e.Location);

            if (_panning)
            {
                _viewport.Pan(e.X - _panLast.X, e.Y - _panLast.Y);
                _panLast = e.Location;

                Invalidate();

                return;
            }

            if (!_dragging)
            {
                UpdateCursor(e.Location);

                return;
            }

            if (_dragHit != MapPreviewHit.None)
            {
                SetSelection(_viewport.DragSelection(_dragOrigin, _dragHit, _dragStartPoint, e.Location));

                return;
            }

            if (!TryBlockAt(e.Location, out Point block))
            {
                return;
            }

            if (Mode == MapPreviewMode.Rectangle)
            {
                SetSelection(new BlockRectangle(
                    Math.Min(_dragStartBlock.X, block.X), Math.Min(_dragStartBlock.Y, block.Y),
                    Math.Max(_dragStartBlock.X, block.X), Math.Max(_dragStartBlock.Y, block.Y)));
            }
            else
            {
                MoveSelectionTo(block);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);

            if (_panning && e.Button == _panButton)
            {
                _panning = false;
                UpdateCursor(e.Location);
            }

            if (e.Button == MouseButtons.Left)
            {
                _dragging = false;
                _dragHit = MapPreviewHit.None;
                UpdateCursor(e.Location);
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);

            if (Capture)
            {
                return;
            }

            // Capture taken away mid-gesture (a dialog, Alt+Tab): the button-up will not come.
            _panning = false;
            _dragging = false;
            _dragHit = MapPreviewHit.None;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);

            UpdateHover(null);
        }

        /// <summary>
        /// What a left press at <paramref name="location"/> grabs: with <see cref="AllowAdjustSelection"/> in
        /// Rectangle mode the selection's inside, edges and corners; in MoveFixedSize mode its inside, so
        /// the piece keeps the grab offset. None draws a new rectangle or centres the piece on the pointer.
        /// </summary>
        private MapPreviewHit GrabAt(Point location)
        {
            switch (Mode)
            {
                case MapPreviewMode.Rectangle when AllowAdjustSelection:
                    return _viewport.HitTest(location, _selection);

                case MapPreviewMode.MoveFixedSize:
                    return _viewport.ToScreen(_selection).Contains(location) ? MapPreviewHit.Inside : MapPreviewHit.None;

                default:
                    return MapPreviewHit.None;
            }
        }

        /// <summary>Shows what a left press would do at <paramref name="location"/>.</summary>
        private void UpdateCursor(Point location)
        {
            Cursor cursor = Cursors.Default;

            if (_map != null && string.IsNullOrEmpty(_message) && Mode != MapPreviewMode.ReadOnly && EnsureView())
            {
                cursor = GrabAt(location) switch
                {
                    MapPreviewHit.Inside => Cursors.SizeAll,
                    MapPreviewHit.Left or MapPreviewHit.Right => Cursors.SizeWE,
                    MapPreviewHit.Top or MapPreviewHit.Bottom => Cursors.SizeNS,
                    MapPreviewHit.TopLeft or MapPreviewHit.BottomRight => Cursors.SizeNWSE,
                    MapPreviewHit.TopRight or MapPreviewHit.BottomLeft => Cursors.SizeNESW,
                    _ => Cursors.Default
                };
            }

            if (Cursor != cursor)
            {
                Cursor = cursor;
            }
        }

        /// <summary>Tracks the tile under the pointer; null clears it.</summary>
        private void UpdateHover(Point? location)
        {
            Point? tile = null;

            if (location.HasValue && _map != null && string.IsNullOrEmpty(_message) && EnsureView())
            {
                tile = _viewport.TileAt(location.Value);
            }

            if (tile == HoverTile)
            {
                return;
            }

            HoverTile = tile;
            HoverTileChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Centres the fixed-size selection on a block, clamped so it stays on the map.</summary>
        private void MoveSelectionTo(Point block)
        {
            SetSelection(_viewport.MoveTo(_dragOrigin,
                block.X - (_dragOrigin.BlockWidth / 2), block.Y - (_dragOrigin.BlockHeight / 2)));
        }

        /// <summary>
        /// Sets the selection from a drag. Unlike the property, this leaves the pan alone - the user
        /// is working inside the view they arranged.
        /// </summary>
        private void SetSelection(BlockRectangle selection)
        {
            if (Same(_selection, selection))
            {
                return;
            }

            _selection = selection;

            Invalidate();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);

            if (!EnsureView() || e.Delta == 0)
            {
                return;
            }

            _viewport.ZoomAt(e.Location, e.Delta > 0 ? WheelZoomFactor : 1d / WheelZoomFactor);

            UpdateHover(e.Location);
            Invalidate();
        }

        protected override void OnDoubleClick(EventArgs e)
        {
            base.OnDoubleClick(e);

            ResetView();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);

            _viewport.Resize(ClientSize);

            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _loader?.Dispose();
                _loader = null;
                _overlayLoader?.Dispose();
                _overlayLoader = null;

                _buffer?.Dispose();
                _buffer = null;
                _bufferImage = null;
                _overlayBuffer?.Dispose();
                _overlayBuffer = null;
                _overlayImage = null;

                _highlightBrush?.Dispose();
                _noteBrush?.Dispose();
                _shadowPen?.Dispose();
                _selectionPen?.Dispose();

                components?.Dispose();
            }

            base.Dispose(disposing);
        }

        /// <summary>What a buffer holds: the map, the blocks, the resolution and the statics switch.</summary>
        private readonly record struct BufferKey(Map Map, int X, int Y, int Width, int Height, int MipShift, bool Statics);
    }
}
