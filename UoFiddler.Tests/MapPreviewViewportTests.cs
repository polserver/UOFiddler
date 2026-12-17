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
using System.Threading.Tasks;
using Ultima.Maps;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Tests
{
    /// <summary>
    /// <see cref="MapPreviewViewport"/>: framing, clamping, pan, zoom, resize, mip choice, hit testing and
    /// the block and tile mapping of the map preview panels. A 7168 x 4096 facet is 896 x 512 blocks.
    /// </summary>
    public class MapPreviewViewportTests
    {
        private const double _epsilon = 1e-6;

        private static readonly MapSize _facet = new MapSize(7168, 4096);

        private static MapPreviewViewport Create(int panelWidth, int panelHeight)
        {
            MapPreviewViewport viewport = new MapPreviewViewport();
            viewport.Resize(new Size(panelWidth, panelHeight));
            viewport.MapSize = _facet;

            return viewport;
        }

        /// <summary>A panel the facet's shape at one pixel per block, zoomed to <paramref name="scale"/> at the origin.</summary>
        private static MapPreviewViewport AtScale(double scale)
        {
            MapPreviewViewport viewport = Create(896, 512);
            viewport.FitMap();
            viewport.ZoomAt(PointF.Empty, scale);

            return viewport;
        }

        [Test]
        public async Task An_empty_viewport_has_no_scale()
        {
            MapPreviewViewport viewport = new MapPreviewViewport();

            await Assert.That(viewport.IsEmpty).IsTrue();
            await Assert.That(viewport.Scale).IsEqualTo(0d);
            await Assert.That(viewport.TileAt(new PointF(5, 5))).IsNull();
            await Assert.That(viewport.HitTest(new PointF(5, 5), new BlockRectangle(0, 0, 3, 3))).IsEqualTo(MapPreviewHit.None);
        }

        [Test]
        public async Task Fitting_the_map_shows_all_of_it_centred()
        {
            MapPreviewViewport viewport = Create(800, 400);
            viewport.FitMap();

            await Assert.That(viewport.Scale).IsEqualTo(400d / 512d).Within(_epsilon);
            await Assert.That(viewport.ViewY).IsEqualTo(0d).Within(_epsilon);
            await Assert.That(viewport.ViewX).IsEqualTo((896d - 1024d) / 2d).Within(_epsilon);

            BlockRectangle visible = viewport.VisibleBlocks;
            await Assert.That(visible.BlockX1).IsEqualTo(0);
            await Assert.That(visible.BlockY1).IsEqualTo(0);
            await Assert.That(visible.BlockX2).IsEqualTo(895);
            await Assert.That(visible.BlockY2).IsEqualTo(511);
        }

        [Test]
        public async Task Framing_centres_the_selection_with_its_margin_in_the_panels_shape()
        {
            MapPreviewViewport viewport = Create(800, 400);
            viewport.Frame(new BlockRectangle(100, 50, 109, 59), 6);

            await Assert.That(viewport.ViewHeight).IsEqualTo(22d).Within(_epsilon);
            await Assert.That(viewport.ViewWidth).IsEqualTo(44d).Within(_epsilon);
            await Assert.That(viewport.ViewX + (viewport.ViewWidth / 2d)).IsEqualTo(105d).Within(_epsilon);
            await Assert.That(viewport.ViewY + (viewport.ViewHeight / 2d)).IsEqualTo(55d).Within(_epsilon);
        }

        [Test]
        public async Task Framing_near_the_corner_stays_on_the_facet()
        {
            MapPreviewViewport viewport = Create(800, 400);
            viewport.Frame(new BlockRectangle(0, 0, 3, 3), 6);

            await Assert.That(viewport.ViewX).IsEqualTo(0d).Within(_epsilon);
            await Assert.That(viewport.ViewY).IsEqualTo(0d).Within(_epsilon);

            viewport.Frame(new BlockRectangle(890, 508, 895, 511), 6);

            await Assert.That(viewport.ViewX + viewport.ViewWidth).IsEqualTo(896d).Within(_epsilon);
            await Assert.That(viewport.ViewY + viewport.ViewHeight).IsEqualTo(512d).Within(_epsilon);
        }

        [Test]
        public async Task Framing_one_block_shows_at_least_the_minimum_view()
        {
            MapPreviewViewport viewport = Create(800, 400);
            viewport.Frame(new BlockRectangle(300, 300, 300, 300), 0);

            await Assert.That(viewport.ViewHeight).IsEqualTo((double)MapPreviewViewport.MinViewBlocks).Within(_epsilon);
            await Assert.That(viewport.Scale).IsEqualTo(viewport.MaxScale).Within(_epsilon);
        }

        [Test]
        public async Task Framing_a_facet_smaller_than_the_minimum_view_shows_all_of_it()
        {
            MapPreviewViewport viewport = new MapPreviewViewport();
            viewport.Resize(new Size(400, 400));
            viewport.MapSize = new MapSize(32, 32);

            viewport.Frame(new BlockRectangle(1, 1, 1, 1), 6);

            await Assert.That(viewport.Scale).IsEqualTo(100d).Within(_epsilon);
            await Assert.That(viewport.ViewX).IsEqualTo(0d).Within(_epsilon);
        }

        [Test]
        public async Task Panning_moves_the_view_by_pixels_over_scale_and_stops_at_the_edge()
        {
            MapPreviewViewport viewport = Create(800, 400);
            viewport.Frame(new BlockRectangle(100, 50, 109, 59), 6);

            double x = viewport.ViewX;
            double y = viewport.ViewY;
            viewport.Pan(10, -5);

            await Assert.That(viewport.ViewX).IsEqualTo(x - (10 / viewport.Scale)).Within(_epsilon);
            await Assert.That(viewport.ViewY).IsEqualTo(y + (5 / viewport.Scale)).Within(_epsilon);

            viewport.Pan(1_000_000, 1_000_000);

            await Assert.That(viewport.ViewX).IsEqualTo(0d).Within(_epsilon);
            await Assert.That(viewport.ViewY).IsEqualTo(0d).Within(_epsilon);

            viewport.Pan(-1_000_000, -1_000_000);

            await Assert.That(viewport.ViewX + viewport.ViewWidth).IsEqualTo(896d).Within(_epsilon);
            await Assert.That(viewport.ViewY + viewport.ViewHeight).IsEqualTo(512d).Within(_epsilon);
        }

        [Test]
        public async Task Panning_is_sub_block()
        {
            MapPreviewViewport viewport = AtScale(16);
            viewport.Pan(-200, 0);
            double before = viewport.ViewX;

            viewport.Pan(-4, 0);

            await Assert.That(viewport.ViewX - before).IsEqualTo(0.25d).Within(_epsilon);
        }

        [Test]
        public async Task Zooming_keeps_the_point_under_the_pointer()
        {
            MapPreviewViewport viewport = Create(800, 400);
            viewport.Frame(new BlockRectangle(400, 200, 439, 239), 6);

            PointF pointer = new PointF(300, 120);
            PointF before = viewport.ToBlock(pointer);

            viewport.ZoomAt(pointer, 1.3);

            PointF after = viewport.ToBlock(pointer);
            await Assert.That((double)after.X).IsEqualTo(before.X).Within(1e-3);
            await Assert.That((double)after.Y).IsEqualTo(before.Y).Within(1e-3);

            viewport.ZoomAt(pointer, 1 / 1.3 / 1.3);

            after = viewport.ToBlock(pointer);
            await Assert.That((double)after.X).IsEqualTo(before.X).Within(1e-3);
            await Assert.That((double)after.Y).IsEqualTo(before.Y).Within(1e-3);
        }

        [Test]
        public async Task Zooming_stops_at_the_whole_facet_and_the_minimum_view()
        {
            MapPreviewViewport viewport = Create(800, 400);
            viewport.FitMap();

            viewport.ZoomAt(new PointF(400, 200), 0.001);
            await Assert.That(viewport.Scale).IsEqualTo(viewport.MinScale).Within(_epsilon);

            viewport.ZoomAt(new PointF(400, 200), 1000);
            await Assert.That(viewport.Scale).IsEqualTo(viewport.MaxScale).Within(_epsilon);
            await Assert.That(viewport.ViewHeight).IsEqualTo((double)MapPreviewViewport.MinViewBlocks).Within(_epsilon);
        }

        [Test]
        public async Task Resizing_keeps_the_centre_and_the_blocks_shown()
        {
            MapPreviewViewport viewport = Create(800, 400);
            viewport.Frame(new BlockRectangle(100, 50, 109, 59), 6);

            double centreX = viewport.ViewX + (viewport.ViewWidth / 2d);
            double centreY = viewport.ViewY + (viewport.ViewHeight / 2d);
            double width = viewport.ViewWidth;
            double height = viewport.ViewHeight;

            viewport.Resize(new Size(400, 400));

            await Assert.That(viewport.ViewX + (viewport.ViewWidth / 2d)).IsEqualTo(centreX).Within(_epsilon);
            await Assert.That(viewport.ViewY + (viewport.ViewHeight / 2d)).IsEqualTo(centreY).Within(_epsilon);
            await Assert.That(viewport.ViewWidth).IsGreaterThanOrEqualTo(width - _epsilon);
            await Assert.That(viewport.ViewHeight).IsGreaterThanOrEqualTo(height - _epsilon);
            await Assert.That(viewport.ViewWidth).IsEqualTo(viewport.ViewHeight).Within(_epsilon);
        }

        [Test]
        public async Task Resizing_to_nothing_keeps_the_view()
        {
            MapPreviewViewport viewport = Create(800, 400);
            viewport.Frame(new BlockRectangle(100, 50, 109, 59), 6);
            double x = viewport.ViewX;
            double scale = viewport.Scale;

            viewport.Resize(Size.Empty);
            viewport.Resize(new Size(800, 400));

            await Assert.That(viewport.ViewX).IsEqualTo(x).Within(_epsilon);
            await Assert.That(viewport.Scale).IsEqualTo(scale).Within(_epsilon);
        }

        [Test]
        public async Task A_panel_sized_before_the_map_shows_the_whole_facet()
        {
            MapPreviewViewport viewport = new MapPreviewViewport();
            viewport.MapSize = _facet;
            viewport.Resize(new Size(896, 512));

            await Assert.That(viewport.Scale).IsEqualTo(1d).Within(_epsilon);
        }

        [Test]
        [Arguments(16d, 3)]
        [Arguments(6d, 3)]
        [Arguments(5.9d, 2)]
        [Arguments(3d, 2)]
        [Arguments(2.9d, 1)]
        [Arguments(1d, 1)]
        public async Task The_mip_follows_the_scale(double scale, int mipShift)
        {
            MapPreviewViewport viewport = AtScale(scale);

            await Assert.That(viewport.Scale).IsEqualTo(scale).Within(_epsilon);
            await Assert.That(viewport.MipShift).IsEqualTo(mipShift);
        }

        [Test]
        public async Task Blocks_and_tiles_map_to_panel_points()
        {
            MapPreviewViewport viewport = AtScale(8);

            await Assert.That(viewport.BlockAt(new PointF(17, 9))).IsEqualTo(new Point(2, 1));
            await Assert.That(viewport.TileAt(new PointF(17, 9))).IsEqualTo(new Point(17, 9));

            viewport.Pan(-12, -4);

            await Assert.That(viewport.TileAt(new PointF(0, 0))).IsEqualTo(new Point(12, 4));
            await Assert.That(viewport.BlockAt(new PointF(0, 0))).IsEqualTo(new Point(1, 0));

            RectangleF block = viewport.ToScreen(new BlockRectangle(2, 1, 3, 1));
            await Assert.That((double)block.X).IsEqualTo(4d).Within(_epsilon);
            await Assert.That((double)block.Y).IsEqualTo(4d).Within(_epsilon);
            await Assert.That((double)block.Width).IsEqualTo(16d).Within(_epsilon);
            await Assert.That((double)block.Height).IsEqualTo(8d).Within(_epsilon);
        }

        [Test]
        public async Task Points_off_the_facet_have_no_tile_and_clamp_to_the_nearest_block()
        {
            MapPreviewViewport viewport = Create(1000, 512);
            viewport.FitMap();

            await Assert.That(viewport.TileAt(new PointF(10, 10))).IsNull();
            await Assert.That(viewport.BlockAt(new PointF(10, 10))).IsEqualTo(new Point(0, 10));
            await Assert.That(viewport.BlockAt(new PointF(999, 600))).IsEqualTo(new Point(895, 511));

            BlockRectangle visible = viewport.VisibleBlocks;
            await Assert.That(visible.BlockX1).IsEqualTo(0);
            await Assert.That(visible.BlockX2).IsEqualTo(895);
        }

        [Test]
        public async Task Visible_blocks_cover_partly_shown_blocks()
        {
            MapPreviewViewport viewport = AtScale(8);
            viewport.Pan(-12, -4);

            BlockRectangle visible = viewport.VisibleBlocks;
            await Assert.That(visible.BlockX1).IsEqualTo(1);
            await Assert.That(visible.BlockY1).IsEqualTo(0);
            await Assert.That(visible.BlockX2).IsEqualTo((int)Math.Ceiling(1.5 + 112) - 1);
            await Assert.That(visible.BlockY2).IsEqualTo((int)Math.Ceiling(0.5 + 64) - 1);
        }

        [Test]
        [Arguments(100f, 100f, MapPreviewHit.Inside)]
        [Arguments(80f, 100f, MapPreviewHit.Left)]
        [Arguments(76f, 100f, MapPreviewHit.Left)]
        [Arguments(85f, 100f, MapPreviewHit.Left)]
        [Arguments(87f, 100f, MapPreviewHit.Inside)]
        [Arguments(160f, 100f, MapPreviewHit.Right)]
        [Arguments(120f, 80f, MapPreviewHit.Top)]
        [Arguments(120f, 160f, MapPreviewHit.Bottom)]
        [Arguments(80f, 80f, MapPreviewHit.TopLeft)]
        [Arguments(162f, 78f, MapPreviewHit.TopRight)]
        [Arguments(79f, 161f, MapPreviewHit.BottomLeft)]
        [Arguments(160f, 160f, MapPreviewHit.BottomRight)]
        [Arguments(70f, 100f, MapPreviewHit.None)]
        [Arguments(120f, 170f, MapPreviewHit.None)]
        public async Task Hit_testing_finds_edges_corners_and_the_inside(float x, float y, MapPreviewHit expected)
        {
            // At 8 px per block, blocks 10-19 are pixels 80-160.
            MapPreviewViewport viewport = AtScale(8);

            await Assert.That(viewport.HitTest(new PointF(x, y), new BlockRectangle(10, 10, 19, 19))).IsEqualTo(expected);
        }

        [Test]
        public async Task A_small_selection_keeps_an_inside()
        {
            // One block at 8 px: the edges reach 2 px in, leaving the middle to move it by.
            MapPreviewViewport viewport = AtScale(8);
            BlockRectangle selection = new BlockRectangle(10, 10, 10, 10);

            await Assert.That(viewport.HitTest(new PointF(84, 84), selection)).IsEqualTo(MapPreviewHit.Inside);
            await Assert.That(viewport.HitTest(new PointF(81, 84), selection)).IsEqualTo(MapPreviewHit.Left);
            await Assert.That(viewport.HitTest(new PointF(87, 84), selection)).IsEqualTo(MapPreviewHit.Right);
        }

        [Test]
        public async Task Dragging_inside_moves_by_whole_blocks_and_stays_on_the_facet()
        {
            MapPreviewViewport viewport = AtScale(8);
            BlockRectangle origin = new BlockRectangle(10, 10, 19, 14);

            BlockRectangle moved = viewport.DragSelection(origin, MapPreviewHit.Inside, new PointF(100, 100), new PointF(123, 92));
            await Assert.That(moved.BlockX1).IsEqualTo(13);
            await Assert.That(moved.BlockY1).IsEqualTo(9);
            await Assert.That(moved.BlockWidth).IsEqualTo(10);
            await Assert.That(moved.BlockHeight).IsEqualTo(5);

            moved = viewport.DragSelection(origin, MapPreviewHit.Inside, new PointF(100, 100), new PointF(-1000, -1000));
            await Assert.That(moved.BlockX1).IsEqualTo(0);
            await Assert.That(moved.BlockY1).IsEqualTo(0);
            await Assert.That(moved.BlockWidth).IsEqualTo(10);
        }

        [Test]
        public async Task Dragging_an_edge_snaps_it_to_the_nearest_block_boundary()
        {
            MapPreviewViewport viewport = AtScale(8);
            BlockRectangle origin = new BlockRectangle(10, 10, 19, 19);

            BlockRectangle resized = viewport.DragSelection(origin, MapPreviewHit.Right, new PointF(160, 100), new PointF(203, 40));
            await Assert.That(resized.BlockX1).IsEqualTo(10);
            await Assert.That(resized.BlockX2).IsEqualTo(24);
            await Assert.That(resized.BlockY1).IsEqualTo(10);
            await Assert.That(resized.BlockY2).IsEqualTo(19);

            resized = viewport.DragSelection(origin, MapPreviewHit.TopLeft, new PointF(80, 80), new PointF(59, 45));
            await Assert.That(resized.BlockX1).IsEqualTo(7);
            await Assert.That(resized.BlockY1).IsEqualTo(6);
            await Assert.That(resized.BlockX2).IsEqualTo(19);
            await Assert.That(resized.BlockY2).IsEqualTo(19);
        }

        [Test]
        public async Task Dragging_an_edge_past_the_other_keeps_one_block()
        {
            MapPreviewViewport viewport = AtScale(8);
            BlockRectangle origin = new BlockRectangle(10, 10, 19, 19);

            BlockRectangle resized = viewport.DragSelection(origin, MapPreviewHit.Left, new PointF(80, 100), new PointF(400, 100));
            await Assert.That(resized.BlockX1).IsEqualTo(19);
            await Assert.That(resized.BlockX2).IsEqualTo(19);

            resized = viewport.DragSelection(origin, MapPreviewHit.Bottom, new PointF(100, 160), new PointF(100, -50));
            await Assert.That(resized.BlockY1).IsEqualTo(10);
            await Assert.That(resized.BlockY2).IsEqualTo(10);
        }

        [Test]
        public async Task Moving_to_a_block_keeps_the_size_on_the_facet()
        {
            MapPreviewViewport viewport = AtScale(8);

            BlockRectangle moved = viewport.MoveTo(new BlockRectangle(0, 0, 9, 9), 890, 3);

            await Assert.That(moved.BlockX1).IsEqualTo(886);
            await Assert.That(moved.BlockX2).IsEqualTo(895);
            await Assert.That(moved.BlockY1).IsEqualTo(3);
        }
    }
}
