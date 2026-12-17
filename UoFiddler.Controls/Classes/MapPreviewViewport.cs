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
using System.Drawing;
using Ultima.Maps;

namespace UoFiddler.Controls.Classes
{
    /// <summary>What a point on a map preview is over, relative to the selection.</summary>
    public enum MapPreviewHit
    {
        None,
        Inside,
        Left,
        Top,
        Right,
        Bottom,
        TopLeft,
        TopRight,
        BottomLeft,
        BottomRight
    }

    /// <summary>
    /// The view maths of a map preview panel: which part of a facet is on screen, at what scale, and
    /// where blocks and the pointer land. The view is kept in fractional blocks, so panning and zooming
    /// are smooth, and always has the panel's shape, so the map fills the panel.
    /// </summary>
    public sealed class MapPreviewViewport
    {
        /// <summary>How far in zooming can go: this many blocks across the panel's short side.</summary>
        public const int MinViewBlocks = 8;

        /// <summary>How close, in pixels, the pointer has to be to an edge of the selection to grab it.</summary>
        public const double HandleTolerance = 6d;

        private MapSize _mapSize;
        private Size _panelSize;

        /// <summary>The facet's size. Setting it keeps the view, pulled back onto the facet.</summary>
        public MapSize MapSize
        {
            get => _mapSize;
            set
            {
                _mapSize = value;

                if (IsEmpty)
                {
                    return;
                }

                if (Scale <= 0)
                {
                    FitMap();

                    return;
                }

                Clamp();
            }
        }

        /// <summary>The panel's client size in pixels.</summary>
        public Size PanelSize => _panelSize;

        /// <summary>Left edge of the view, in blocks. Negative when the facet is narrower than the view.</summary>
        public double ViewX { get; private set; }

        /// <summary>Top edge of the view, in blocks.</summary>
        public double ViewY { get; private set; }

        /// <summary>Pixels per block on screen; 0 while there is no map or no panel.</summary>
        public double Scale { get; private set; }

        public double ViewWidth => Scale > 0 ? _panelSize.Width / Scale : 0d;

        public double ViewHeight => Scale > 0 ? _panelSize.Height / Scale : 0d;

        /// <summary>True while there is no facet or no panel area to show it in.</summary>
        public bool IsEmpty => _mapSize.IsEmpty || _panelSize.Width <= 0 || _panelSize.Height <= 0;

        /// <summary>The smallest scale: the whole facet fits the panel.</summary>
        public double MinScale => IsEmpty
            ? 0d
            : Math.Min((double)_panelSize.Width / _mapSize.BlockWidth, (double)_panelSize.Height / _mapSize.BlockHeight);

        /// <summary>The largest scale: <see cref="MinViewBlocks"/> across the panel's short side.</summary>
        public double MaxScale => IsEmpty
            ? 0d
            : Math.Max(MinScale, Math.Min(_panelSize.Width, _panelSize.Height) / (double)MinViewBlocks);

        /// <summary>The map resolution worth drawing at this scale: 3 full, 2 half, 1 quarter.</summary>
        public int MipShift => Scale >= 6d ? 3 : Scale >= 3d ? 2 : 1;

        /// <summary>The facet blocks the view touches, whole blocks, clipped to the facet.</summary>
        public BlockRectangle VisibleBlocks
        {
            get
            {
                if (IsEmpty || Scale <= 0)
                {
                    return default;
                }

                int x1 = Math.Max(0, (int)Math.Floor(ViewX));
                int y1 = Math.Max(0, (int)Math.Floor(ViewY));
                int x2 = Math.Min(_mapSize.BlockWidth, (int)Math.Ceiling(ViewX + ViewWidth - 1e-9)) - 1;
                int y2 = Math.Min(_mapSize.BlockHeight, (int)Math.Ceiling(ViewY + ViewHeight - 1e-9)) - 1;

                return new BlockRectangle(x1, y1, Math.Max(x1, x2), Math.Max(y1, y2));
            }
        }

        /// <summary>
        /// Frames <paramref name="selection"/> with <paramref name="margin"/> blocks of context on every
        /// side, centred, grown to the panel's shape and clamped to the facet.
        /// </summary>
        public void Frame(BlockRectangle selection, int margin)
        {
            if (IsEmpty)
            {
                return;
            }

            double width = Math.Max(1, selection.BlockWidth) + (margin * 2d);
            double height = Math.Max(1, selection.BlockHeight) + (margin * 2d);

            width = Math.Min(Math.Max(width, MinViewBlocks), _mapSize.BlockWidth);
            height = Math.Min(Math.Max(height, MinViewBlocks), _mapSize.BlockHeight);

            double centreX = selection.BlockX1 + (Math.Max(1, selection.BlockWidth) / 2d);
            double centreY = selection.BlockY1 + (Math.Max(1, selection.BlockHeight) / 2d);

            Scale = ClampScale(Math.Min(_panelSize.Width / width, _panelSize.Height / height));
            ViewX = centreX - (ViewWidth / 2d);
            ViewY = centreY - (ViewHeight / 2d);

            Clamp();
        }

        /// <summary>Shows the whole facet, centred.</summary>
        public void FitMap()
        {
            if (IsEmpty)
            {
                return;
            }

            Scale = MinScale;
            ViewX = 0;
            ViewY = 0;

            Clamp();
        }

        /// <summary>Moves the map with the pointer: <paramref name="dx"/>, <paramref name="dy"/> pixels.</summary>
        public void Pan(double dx, double dy)
        {
            if (IsEmpty || Scale <= 0)
            {
                return;
            }

            ViewX -= dx / Scale;
            ViewY -= dy / Scale;

            Clamp();
        }

        /// <summary>
        /// Multiplies the scale by <paramref name="factor"/> (above 1 zooms in), keeping the map point
        /// under <paramref name="point"/> where it is, as far as the clamping allows.
        /// </summary>
        public void ZoomAt(PointF point, double factor)
        {
            if (IsEmpty || Scale <= 0 || factor <= 0)
            {
                return;
            }

            double anchorX = ViewX + (point.X / Scale);
            double anchorY = ViewY + (point.Y / Scale);

            Scale = ClampScale(Scale * factor);
            ViewX = anchorX - (point.X / Scale);
            ViewY = anchorY - (point.Y / Scale);

            Clamp();
        }

        /// <summary>
        /// Takes the panel's new size, keeping the blocks shown before (grown to the new shape) and the
        /// view's centre. An empty size (a minimised window) is ignored, so the view survives it.
        /// </summary>
        public void Resize(Size panelSize)
        {
            if (panelSize == _panelSize || panelSize.Width <= 0 || panelSize.Height <= 0)
            {
                return;
            }

            double oldWidth = ViewWidth;
            double oldHeight = ViewHeight;
            double centreX = ViewX + (oldWidth / 2d);
            double centreY = ViewY + (oldHeight / 2d);

            _panelSize = panelSize;

            if (IsEmpty)
            {
                return;
            }

            if (Scale <= 0 || oldWidth <= 0 || oldHeight <= 0)
            {
                FitMap();

                return;
            }

            Scale = ClampScale(Math.Min(panelSize.Width / oldWidth, panelSize.Height / oldHeight));
            ViewX = centreX - (ViewWidth / 2d);
            ViewY = centreY - (ViewHeight / 2d);

            Clamp();
        }

        /// <summary>The map position under a panel point, in fractional blocks, not clamped.</summary>
        public PointF ToBlock(PointF point)
        {
            if (Scale <= 0)
            {
                return PointF.Empty;
            }

            return new PointF((float)(ViewX + (point.X / Scale)), (float)(ViewY + (point.Y / Scale)));
        }

        /// <summary>The block under a panel point, clamped to the facet.</summary>
        public Point BlockAt(PointF point)
        {
            if (IsEmpty || Scale <= 0)
            {
                return Point.Empty;
            }

            PointF block = ToBlock(point);

            return new Point(
                Math.Clamp((int)Math.Floor(block.X), 0, _mapSize.BlockWidth - 1),
                Math.Clamp((int)Math.Floor(block.Y), 0, _mapSize.BlockHeight - 1));
        }

        /// <summary>The tile under a panel point, or null off the facet.</summary>
        public Point? TileAt(PointF point)
        {
            if (IsEmpty || Scale <= 0)
            {
                return null;
            }

            PointF block = ToBlock(point);

            int tileX = (int)Math.Floor(block.X * 8d);
            int tileY = (int)Math.Floor(block.Y * 8d);

            if (tileX < 0 || tileY < 0 || tileX >= _mapSize.BlockWidth << 3 || tileY >= _mapSize.BlockHeight << 3)
            {
                return null;
            }

            return new Point(tileX, tileY);
        }

        /// <summary>Where a block rectangle sits on the panel, in pixels.</summary>
        public RectangleF ToScreen(BlockRectangle blocks)
        {
            return new RectangleF(
                (float)((blocks.BlockX1 - ViewX) * Scale),
                (float)((blocks.BlockY1 - ViewY) * Scale),
                (float)(blocks.BlockWidth * Scale),
                (float)(blocks.BlockHeight * Scale));
        }

        /// <summary>
        /// Which part of <paramref name="selection"/> a panel point grabs: a corner, an edge (within
        /// <see cref="HandleTolerance"/> pixels outside it and at most a quarter of the side inside),
        /// the inside, or nothing.
        /// </summary>
        public MapPreviewHit HitTest(PointF point, BlockRectangle selection)
        {
            if (IsEmpty || Scale <= 0)
            {
                return MapPreviewHit.None;
            }

            RectangleF r = ToScreen(selection);

            double insideX = Math.Min(HandleTolerance, r.Width / 4d);
            double insideY = Math.Min(HandleTolerance, r.Height / 4d);

            bool withinX = point.X >= r.Left - HandleTolerance && point.X <= r.Right + HandleTolerance;
            bool withinY = point.Y >= r.Top - HandleTolerance && point.Y <= r.Bottom + HandleTolerance;

            if (!withinX || !withinY)
            {
                return MapPreviewHit.None;
            }

            bool left = point.X <= r.Left + insideX;
            bool right = !left && point.X >= r.Right - insideX;
            bool top = point.Y <= r.Top + insideY;
            bool bottom = !top && point.Y >= r.Bottom - insideY;

            if (top)
            {
                return left ? MapPreviewHit.TopLeft : right ? MapPreviewHit.TopRight : MapPreviewHit.Top;
            }

            if (bottom)
            {
                return left ? MapPreviewHit.BottomLeft : right ? MapPreviewHit.BottomRight : MapPreviewHit.Bottom;
            }

            if (left)
            {
                return MapPreviewHit.Left;
            }

            return right ? MapPreviewHit.Right : MapPreviewHit.Inside;
        }

        /// <summary>
        /// The selection after dragging <paramref name="hit"/> of <paramref name="origin"/> from panel point
        /// <paramref name="start"/> to <paramref name="current"/>: <see cref="MapPreviewHit.Inside"/> moves it
        /// by whole blocks, an edge or corner moves those sides to the nearest block boundary. The result
        /// is at least one block, whole blocks, and on the facet.
        /// </summary>
        public BlockRectangle DragSelection(BlockRectangle origin, MapPreviewHit hit, PointF start, PointF current)
        {
            if (IsEmpty || Scale <= 0 || hit == MapPreviewHit.None)
            {
                return origin;
            }

            int maxX = _mapSize.BlockWidth - 1;
            int maxY = _mapSize.BlockHeight - 1;

            if (hit == MapPreviewHit.Inside)
            {
                int dx = (int)Math.Round((current.X - start.X) / Scale);
                int dy = (int)Math.Round((current.Y - start.Y) / Scale);

                return MoveTo(origin, origin.BlockX1 + dx, origin.BlockY1 + dy);
            }

            PointF at = ToBlock(current);
            int edgeX = (int)Math.Round(at.X);
            int edgeY = (int)Math.Round(at.Y);

            int x1 = origin.BlockX1;
            int y1 = origin.BlockY1;
            int x2 = origin.BlockX2;
            int y2 = origin.BlockY2;

            if (hit is MapPreviewHit.Left or MapPreviewHit.TopLeft or MapPreviewHit.BottomLeft)
            {
                x1 = Math.Clamp(edgeX, 0, x2);
            }
            else if (hit is MapPreviewHit.Right or MapPreviewHit.TopRight or MapPreviewHit.BottomRight)
            {
                x2 = Math.Clamp(edgeX - 1, x1, maxX);
            }

            if (hit is MapPreviewHit.Top or MapPreviewHit.TopLeft or MapPreviewHit.TopRight)
            {
                y1 = Math.Clamp(edgeY, 0, y2);
            }
            else if (hit is MapPreviewHit.Bottom or MapPreviewHit.BottomLeft or MapPreviewHit.BottomRight)
            {
                y2 = Math.Clamp(edgeY - 1, y1, maxY);
            }

            return new BlockRectangle(x1, y1, x2, y2);
        }

        /// <summary>
        /// <paramref name="selection"/> moved so its top left block is (<paramref name="blockX"/>,
        /// <paramref name="blockY"/>), its size kept, pulled back onto the facet.
        /// </summary>
        public BlockRectangle MoveTo(BlockRectangle selection, int blockX, int blockY)
        {
            int width = Math.Max(1, selection.BlockWidth);
            int height = Math.Max(1, selection.BlockHeight);

            int x1 = Math.Clamp(blockX, 0, Math.Max(0, _mapSize.BlockWidth - width));
            int y1 = Math.Clamp(blockY, 0, Math.Max(0, _mapSize.BlockHeight - height));

            return new BlockRectangle(x1, y1, x1 + width - 1, y1 + height - 1);
        }

        private double ClampScale(double scale)
        {
            return Math.Clamp(scale, MinScale, MaxScale);
        }

        /// <summary>Pulls the view onto the facet; an axis the view is wider than the facet on is centred.</summary>
        private void Clamp()
        {
            Scale = ClampScale(Scale);

            ViewX = ClampAxis(ViewX, ViewWidth, _mapSize.BlockWidth);
            ViewY = ClampAxis(ViewY, ViewHeight, _mapSize.BlockHeight);
        }

        private static double ClampAxis(double origin, double view, int facet)
        {
            if (view >= facet)
            {
                return (facet - view) / 2d;
            }

            return Math.Clamp(origin, 0d, facet - view);
        }
    }
}
