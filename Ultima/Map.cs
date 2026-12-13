using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using Ultima.Statics;

namespace Ultima
{
    /// <summary>
    /// One facet: its block grid (<see cref="Tiles"/>) and the radar-colour renderings drawn from it.
    /// Facets are made by a <see cref="MapStore"/> and read that store's client.
    /// </summary>
    /// <remarks>
    /// The rendered block caches can be filled by one thread (<see cref="EnsureBlock"/>) while another
    /// draws from them (<see cref="DrawCached"/>). Resets replace the whole cache set rather than clear
    /// it, so a block rendered from data read before a reset lands in the discarded set.
    /// </remarks>
    public sealed class Map : IDisposable
    {
        /// <summary>
        /// The Rgb555 colour <see cref="DrawCached"/> paints a block with that is not rendered yet: dark grey.
        /// </summary>
        public const ushort PlaceholderColor = 0x2108;

        /// <summary>
        /// The 8bpp palette index <see cref="DrawCached"/> paints an altitude block with that is not
        /// rendered yet: mid grey, the index of altitude 0.
        /// </summary>
        public const byte PlaceholderAltitudeIndex = 128;

        private TileMatrix _tiles;
        private readonly int _mapId;
        private readonly string _path;
        private readonly MapStore _store;
        private bool _disposed;

        // Every rendered block cache, replaced as a whole by resets.
        private RenderCaches _caches = new RenderCaches();

        // Out-of-range blocks draw black.
        private readonly ushort[] _black = new ushort[64];
        private readonly ushort[] _blackHalf = new ushort[16];
        private readonly ushort[] _blackQuarter = new ushort[4];
        private readonly sbyte[] _blackAltitude = new sbyte[64];

        // Blocks DrawCached finds missing draw these.
        private readonly ushort[] _placeholder = Filled(64, PlaceholderColor);
        private readonly ushort[] _placeholderHalf = Filled(16, PlaceholderColor);
        private readonly ushort[] _placeholderQuarter = Filled(4, PlaceholderColor);
        private readonly sbyte[] _placeholderAltitude = new sbyte[64]; // altitude 0 = index 128

        private volatile bool _isCachedDefault;
        private volatile bool _isCachedNoStatics;
        private volatile bool _isCachedNoPatch;
        private volatile bool _isCachedNoStaticsNoPatch;

        /// <summary>
        /// The rendered block caches. Each array holds one cache per <see cref="Variant"/>, created on
        /// first use, indexed [blockY][blockX]. The lit (NormalWithAltitude) caches belong to the
        /// shading options and generation they were made under; a change gets a set with fresh lit caches
        /// that shares the others.
        /// </summary>
        private sealed class RenderCaches
        {
            public RenderCaches()
            {
                Color = new ushort[4][][][];
                Half = new ushort[4][][][];
                Quarter = new ushort[4][][][];
                Altitude = new sbyte[4][][][];
                Lit = new ushort[4][][][];
            }

            private RenderCaches(RenderCaches source, MapShadingOptions shading, int generation)
            {
                Color = source.Color;
                Half = source.Half;
                Quarter = source.Quarter;
                Altitude = source.Altitude;
                Lit = new ushort[4][][][];
                LitShading = shading;
                LitGeneration = generation;
            }

            // Full resolution, 8x8 px per block (64 ushorts).
            public ushort[][][][] Color { get; }

            // Half resolution, 4x4 px per block (16 ushorts).
            public ushort[][][][] Half { get; }

            // Quarter resolution, 2x2 px per block (4 ushorts).
            public ushort[][][][] Quarter { get; }

            // Per-block altitude data (sbyte[64]).
            public sbyte[][][][] Altitude { get; }

            // Pre-shaded colour blocks of the NormalWithAltitude mode (ushort[64]).
            public ushort[][][][] Lit { get; }

            public MapShadingOptions LitShading { get; }

            public int LitGeneration { get; }

            public RenderCaches WithFreshLit(MapShadingOptions shading, int generation)
            {
                return new RenderCaches(this, shading, generation);
            }
        }

        /// <summary>
        /// A facet of <paramref name="store"/>'s own files.
        /// </summary>
        internal Map(MapStore store, int fileIndex, int mapId, int width, int height)
            : this(store, null, fileIndex, mapId, width, height)
        {
        }

        /// <summary>
        /// A facet whose art, tile data, hues, radar colors and diff setting come from
        /// <paramref name="store"/>, and
        /// whose files come from <paramref name="path"/> or, when that is null, from the store's client files.
        /// </summary>
        internal Map(MapStore store, string path, int fileIndex, int mapId, int width, int height)
        {
            _store = store;
            FileIndex = fileIndex;
            _mapId = mapId;
            Width = width;
            Height = height;
            _path = path;
        }

        /// <summary>
        /// The store this facet belongs to: its files, art, tile data, hues and radar colors.
        /// </summary>
        internal MapStore Store => _store;

        /// <summary>
        /// The Use Map Diff setting of <see cref="Store"/>.
        /// </summary>
        private bool DiffOn => Store.UseDiff;

        private static ushort[] Filled(int length, ushort value)
        {
            ushort[] block = new ushort[length];
            Array.Fill(block, value);
            return block;
        }

        /// <summary>
        /// Closes the map and statics files if they were opened, without creating the tile matrix.
        /// </summary>
        public void CloseStreams()
        {
            Volatile.Read(ref _tiles)?.CloseStreams();
        }

        /// <summary>
        /// Closes the files and drops the blocks and rendered caches; the next read opens the files
        /// again. The cached-flags of <see cref="IsCached"/> are kept, as they always were.
        /// </summary>
        internal void Unload()
        {
            // The matrix goes before the caches: a renderer that sees the new caches then reads the new
            // matrix (EnsureBlock captures the caches first).
            Interlocked.Exchange(ref _tiles, null)?.CloseStreams();
            ResetCache();
        }

        /// <summary>
        /// Closes the map and statics files for good: <see cref="Tiles"/> throws
        /// <see cref="ObjectDisposedException"/> afterwards.
        /// </summary>
        public void Dispose()
        {
            _disposed = true;
            Volatile.Read(ref _tiles)?.Dispose();

            // Freed even if something still holds the closed client.
            ResetCache();
        }

        /// <summary>
        /// Drops every rendered block. Call after editing the blocks (for example
        /// <see cref="TileMatrix.SetLandBlock"/>), not before: a renderer still running writes into the
        /// dropped caches.
        /// </summary>
        public void ResetCache()
        {
            Volatile.Write(ref _caches, new RenderCaches());

            _isCachedDefault = false;
            _isCachedNoStatics = false;
            _isCachedNoPatch = false;
            _isCachedNoStaticsNoPatch = false;
        }

        public TileMatrix Tiles
        {
            get
            {
                ObjectDisposedException.ThrowIf(_disposed, this);

                TileMatrix tiles = Volatile.Read(ref _tiles);
                if (tiles != null)
                {
                    return tiles;
                }

                TileMatrix created = new TileMatrix(_store, FileIndex, _mapId, Width, Height, _path);
                TileMatrix existing = Interlocked.CompareExchange(ref _tiles, created, null);
                if (existing == null)
                {
                    return created;
                }

                created.Dispose();
                return existing;
            }
        }

        public int Width { get; set; }

        public int Height { get; }

        public int FileIndex { get; }

        /// <summary>
        /// Returns Bitmap
        /// </summary>
        /// <param name="x">8x8 Block</param>
        /// <param name="y">8x8 Block</param>
        /// <param name="width">8x8 Block</param>
        /// <param name="height">8x8 Block</param>
        /// <param name="statics">8x8 Block</param>
        /// <returns></returns>
        public Bitmap GetImage(int x, int y, int width, int height, bool statics)
        {
            var bmp = new Bitmap(width << 3, height << 3, PixelFormat.Format16bppRgb555);

            GetImage(x, y, width, height, bmp, statics);

            return bmp;
        }

        public bool IsCached(bool statics)
        {
            if (DiffOn)
            {
                return !statics ? _isCachedNoStatics : _isCachedDefault;
            }

            return !statics ? _isCachedNoStaticsNoPatch : _isCachedNoPatch;
        }

        public void PreloadRenderedBlock(int x, int y, bool statics)
        {
            EnsureBlock(x, y, statics, MapAltitudeMode.Normal, 3);
        }

        /// <summary>
        /// Marks the chosen color cache as fully preloaded. Call once after a full
        /// PreloadRenderedBlock sweep so IsCached(statics) reports true.
        /// </summary>
        public void MarkPreloaded(bool statics)
        {
            if (DiffOn)
            {
                if (statics) _isCachedDefault = true;
                else _isCachedNoStatics = true;
            }
            else
            {
                if (statics) _isCachedNoPatch = true;
                else _isCachedNoStaticsNoPatch = true;
            }
        }

        /// <summary>
        /// Renders into the caches whatever <see cref="DrawCached"/> needs for block
        /// (<paramref name="x"/>, <paramref name="y"/>) in <paramref name="mode"/> at
        /// <paramref name="mipShift"/>: the colour block and its half or quarter mip, the altitude block,
        /// or the colour, altitude and lit blocks. Blocks already cached are kept; a block outside the
        /// facet does nothing. Safe to call from a background thread while another thread draws.
        /// </summary>
        /// <param name="x">Block X</param>
        /// <param name="y">Block Y</param>
        /// <param name="statics">Include statics</param>
        /// <param name="mode">Rendering mode</param>
        /// <param name="mipShift">3 full (8 px per block), 2 half, 1 quarter; Altitude takes 3 only</param>
        public void EnsureBlock(int x, int y, bool statics, MapAltitudeMode mode, int mipShift)
        {
            ValidateMip(mode, mipShift);

            bool lit = mode == MapAltitudeMode.NormalWithAltitude && mipShift == 3;

            // The caches before the matrix and the diff flag: after a reset or an unload, either this
            // renders into the old caches (dropped) or it reads the new matrix.
            RenderCaches caches = CurrentCaches(lit);
            TileMatrix matrix = Tiles;

            if (!InRange(matrix, x, y))
            {
                return;
            }

            bool diff = DiffOn;

            if (mode == MapAltitudeMode.Altitude)
            {
                AltitudeBlock(caches, matrix, x, y, statics, diff);
                return;
            }

            switch (mipShift)
            {
                case 3 when lit:
                    LitBlock(caches, matrix, x, y, statics, diff);
                    break;
                case 3:
                    ColorBlock(caches, matrix, x, y, statics, diff);
                    break;
                case 2:
                    HalfBlock(caches, matrix, x, y, statics, diff);
                    break;
                default:
                    QuarterBlock(caches, matrix, x, y, statics, diff);
                    break;
            }
        }

        /// <summary>
        /// Draws the cached blocks of a region into <paramref name="bmp"/> without reading any file.
        /// A half or quarter block whose full block is cached is derived on the spot. A block that is not
        /// cached is painted <see cref="PlaceholderColor"/> (<see cref="PlaceholderAltitudeIndex"/> in the
        /// Altitude mode) and its block coordinate added to <paramref name="missing"/>; render it with
        /// <see cref="EnsureBlock"/> and draw again. Blocks outside the facet draw black and are not missing.
        /// </summary>
        /// <remarks>
        /// The bitmap is what the matching synchronous call takes: mip 3 Normal as <see cref="GetImage(int, int, int, int, Bitmap, bool)"/>,
        /// mip 3 Altitude or NormalWithAltitude as <see cref="GetImageWithAltitude(int, int, int, int, Bitmap, bool, MapAltitudeMode)"/>
        /// (Altitude is 8bpp indexed), mip 2 as <see cref="GetImageHalf"/> and mip 1 as <see cref="GetImageQuarter"/>.
        /// NormalWithAltitude has no shaded mips: at mip 2 and 1 it draws the unshaded colour mips, as
        /// the Map tab always has. Altitude takes mip 3 only.
        /// </remarks>
        /// <param name="x">Block X</param>
        /// <param name="y">Block Y</param>
        /// <param name="width">Width in blocks</param>
        /// <param name="height">Height in blocks</param>
        /// <param name="bmp">Target bitmap, (width, height) &lt;&lt; mipShift pixels</param>
        /// <param name="statics">Include statics</param>
        /// <param name="mode">Rendering mode</param>
        /// <param name="mipShift">3 full (8 px per block), 2 half, 1 quarter</param>
        /// <param name="missing">Receives the absolute block coordinates not cached yet; may be null</param>
        public void DrawCached(int x, int y, int width, int height, Bitmap bmp, bool statics, MapAltitudeMode mode,
            int mipShift, List<Point> missing)
        {
            ArgumentNullException.ThrowIfNull(bmp);
            ValidateMip(mode, mipShift);
            ObjectDisposedException.ThrowIf(_disposed, this);

            bool lit = mode == MapAltitudeMode.NormalWithAltitude && mipShift == 3;
            RenderCaches caches = CurrentCaches(lit);

            // Never creates the matrix: that reads the diff files.
            TileMatrix matrix = Volatile.Read(ref _tiles);
            int blockWidth = matrix?.BlockWidth ?? Width >> 3;
            int blockHeight = matrix?.BlockHeight ?? Height >> 3;
            int variant = Variant(statics, DiffOn);

            bool InFacet(int bx, int by) => bx >= 0 && by >= 0 && bx < blockWidth && by < blockHeight;

            T Missing<T>(int bx, int by, T placeholder)
            {
                missing?.Add(new Point(bx, by));
                return placeholder;
            }

            if (mode == MapAltitudeMode.Altitude)
            {
                CopyFull8(bmp, x, y, width, height, (bx, by) => !InFacet(bx, by)
                    ? _blackAltitude
                    : Peek(caches.Altitude, variant, bx, by) ?? Missing(bx, by, _placeholderAltitude));
                return;
            }

            switch (mipShift)
            {
                case 3:
                    ushort[][][][] source = lit ? caches.Lit : caches.Color;
                    CopyFull16(bmp, x, y, width, height, (bx, by) => !InFacet(bx, by)
                        ? _black
                        : Peek(source, variant, bx, by) ?? Missing(bx, by, _placeholder));
                    break;
                case 2:
                    CopyHalf16(bmp, x, y, width, height, (bx, by) => !InFacet(bx, by)
                        ? _blackHalf
                        : CachedMip(caches.Half, caches.Color, variant, bx, by, blockWidth, blockHeight, HalfOf)
                          ?? Missing(bx, by, _placeholderHalf));
                    break;
                default:
                    CopyQuarter16(bmp, x, y, width, height, (bx, by) => !InFacet(bx, by)
                        ? _blackQuarter
                        : CachedMip(caches.Quarter, caches.Color, variant, bx, by, blockWidth, blockHeight, QuarterOf)
                          ?? Missing(bx, by, _placeholderQuarter));
                    break;
            }
        }

        private static void ValidateMip(MapAltitudeMode mode, int mipShift)
        {
            if (mipShift < 1 || mipShift > 3)
            {
                throw new ArgumentOutOfRangeException(nameof(mipShift), mipShift, "The mip shift is 3 (full), 2 (half) or 1 (quarter).");
            }

            if (mode == MapAltitudeMode.Altitude && mipShift != 3)
            {
                throw new ArgumentException("The Altitude mode is drawn at full resolution only.", nameof(mipShift));
            }
        }

        private static bool InRange(TileMatrix matrix, int x, int y)
        {
            return x >= 0 && y >= 0 && x < matrix.BlockWidth && y < matrix.BlockHeight;
        }

        /// <summary>
        /// Cache index of a statics/diff combination.
        /// </summary>
        private static int Variant(bool statics, bool diff)
        {
            return (diff ? 0 : 2) + (statics ? 0 : 1);
        }

        /// <summary>
        /// The current caches; for <paramref name="lit"/> use, first replaces them with a set of fresh lit
        /// caches if the shading changed since the lit caches were made. Generation is bumped after a
        /// shading value changes, so a block shaded with new values under an old generation lands in a set
        /// the next call replaces.
        /// </summary>
        private RenderCaches CurrentCaches(bool lit)
        {
            RenderCaches caches = Volatile.Read(ref _caches);
            if (!lit)
            {
                return caches;
            }

            MapShadingOptions shading = Store.Shading;
            int generation = shading.Generation;
            while (caches.LitShading != shading || caches.LitGeneration != generation)
            {
                RenderCaches fresh = caches.WithFreshLit(shading, generation);
                RenderCaches seen = Interlocked.CompareExchange(ref _caches, fresh, caches);
                caches = seen == caches ? fresh : seen;
            }

            return caches;
        }

        /// <summary>
        /// The row <paramref name="y"/> of one cache, creating the cache and the row if needed.
        /// </summary>
        private static TBlock[] Row<TBlock>(TBlock[][][] slots, int variant, int y, int rows, int columns)
            where TBlock : class
        {
            TBlock[][] cache = Volatile.Read(ref slots[variant]);
            if (cache == null)
            {
                TBlock[][] created = new TBlock[rows][];
                cache = Interlocked.CompareExchange(ref slots[variant], created, null) ?? created;
            }

            TBlock[] row = Volatile.Read(ref cache[y]);
            if (row == null)
            {
                TBlock[] createdRow = new TBlock[columns];
                row = Interlocked.CompareExchange(ref cache[y], createdRow, null) ?? createdRow;
            }

            return row;
        }

        /// <summary>
        /// The cached block, or null; never creates anything.
        /// </summary>
        private static TBlock Peek<TBlock>(TBlock[][][] slots, int variant, int x, int y)
            where TBlock : class
        {
            TBlock[][] cache = Volatile.Read(ref slots[variant]);
            if (cache == null || y >= cache.Length)
            {
                return null;
            }

            TBlock[] row = Volatile.Read(ref cache[y]);
            if (row == null || x >= row.Length)
            {
                return null;
            }

            return Volatile.Read(ref row[x]);
        }

        /// <summary>
        /// The cached mip block, or one derived from the cached full block and stored; null when neither
        /// is cached.
        /// </summary>
        private static ushort[] CachedMip(ushort[][][][] mips, ushort[][][][] full, int variant, int x, int y,
            int columns, int rows, Func<ushort[], ushort[]> derive)
        {
            ushort[] mip = Peek(mips, variant, x, y);
            if (mip != null)
            {
                return mip;
            }

            ushort[] source = Peek(full, variant, x, y);
            if (source == null)
            {
                return null;
            }

            mip = derive(source);
            Volatile.Write(ref Row(mips, variant, y, rows, columns)[x], mip);
            return mip;
        }

        private ushort[] ColorBlock(RenderCaches caches, TileMatrix matrix, int x, int y, bool statics, bool diff)
        {
            ushort[][] row = Row(caches.Color, Variant(statics, diff), y, matrix.BlockHeight, matrix.BlockWidth);
            ushort[] data = Volatile.Read(ref row[x]);

            if (data == null)
            {
                data = RenderBlock(matrix, x, y, statics, diff);
                Volatile.Write(ref row[x], data);
            }

            return data;
        }

        private ushort[] HalfBlock(RenderCaches caches, TileMatrix matrix, int x, int y, bool statics, bool diff)
        {
            ushort[][] row = Row(caches.Half, Variant(statics, diff), y, matrix.BlockHeight, matrix.BlockWidth);
            ushort[] data = Volatile.Read(ref row[x]);

            if (data == null)
            {
                data = HalfOf(ColorBlock(caches, matrix, x, y, statics, diff));
                Volatile.Write(ref row[x], data);
            }

            return data;
        }

        private ushort[] QuarterBlock(RenderCaches caches, TileMatrix matrix, int x, int y, bool statics, bool diff)
        {
            ushort[][] row = Row(caches.Quarter, Variant(statics, diff), y, matrix.BlockHeight, matrix.BlockWidth);
            ushort[] data = Volatile.Read(ref row[x]);

            if (data == null)
            {
                data = QuarterOf(ColorBlock(caches, matrix, x, y, statics, diff));
                Volatile.Write(ref row[x], data);
            }

            return data;
        }

        private sbyte[] AltitudeBlock(RenderCaches caches, TileMatrix matrix, int x, int y, bool statics, bool diff)
        {
            sbyte[][] row = Row(caches.Altitude, Variant(statics, diff), y, matrix.BlockHeight, matrix.BlockWidth);
            sbyte[] data = Volatile.Read(ref row[x]);

            if (data == null)
            {
                data = GetAltitudeBlock(matrix, x, y, statics, diff);
                Volatile.Write(ref row[x], data);
            }

            return data;
        }

        private ushort[] LitBlock(RenderCaches caches, TileMatrix matrix, int x, int y, bool statics, bool diff)
        {
            ushort[][] row = Row(caches.Lit, Variant(statics, diff), y, matrix.BlockHeight, matrix.BlockWidth);
            ushort[] data = Volatile.Read(ref row[x]);

            if (data == null)
            {
                ushort[] colors = ColorBlock(caches, matrix, x, y, statics, diff);
                sbyte[] altitudes = AltitudeBlock(caches, matrix, x, y, statics, diff);
                data = ProcessBlockWithAltitude(colors, altitudes, caches.LitShading);
                Volatile.Write(ref row[x], data);
            }

            return data;
        }

        /// <summary>
        /// Subsamples 8x8 to 4x4 (nearest neighbour, same as GDI NearestNeighbor).
        /// </summary>
        private static ushort[] HalfOf(ushort[] full)
        {
            ushort[] half = new ushort[16];
            for (int j = 0; j < 4; ++j)
            {
                int srcRow = (j * 2) * 8;
                int dstRow = j * 4;
                half[dstRow + 0] = full[srcRow + 0];
                half[dstRow + 1] = full[srcRow + 2];
                half[dstRow + 2] = full[srcRow + 4];
                half[dstRow + 3] = full[srcRow + 6];
            }

            return half;
        }

        /// <summary>
        /// Subsamples 8x8 to 2x2.
        /// </summary>
        private static ushort[] QuarterOf(ushort[] full)
        {
            return new ushort[]
            {
                full[0],  full[4],
                full[32], full[36]
            };
        }

        private unsafe ushort[] RenderBlock(TileMatrix matrix, int x, int y, bool drawStatics, bool diff)
        {
            var data = new ushort[64];

            // Not kept in the matrix: the rendered block is cached, and the raw tiles of a whole
            // facet would hold several times its memory.
            Tile[] tiles = matrix.GetLandBlock(x, y, diff, false);

            MapStore store = Store;
            IHueStore hues = store.Hues;

            fixed (ushort* pColors = store.RadarColors.Colors)
            {
                fixed (int* pHeight = store.TileData.HeightTable)
                {
                    fixed (Tile* ptTiles = tiles)
                    {
                        Tile* pTiles = ptTiles;

                        fixed (ushort* pData = data)
                        {
                            ushort* pvData = pData;

                            if (drawStatics)
                            {
                                HuedTile[][][] statics = matrix.GetStaticBlock(x, y, diff, false);

                                for (int k = 0; k < 8; ++k)
                                {
                                    for (int p = 0; p < 8; ++p)
                                    {
                                        int highTop = -255;
                                        int highZ = -255;
                                        int highId = 0;
                                        int highHue = 0;
                                        int z, top;
                                        bool highStatic = false;

                                        HuedTile[] curStatics = statics[p][k];

                                        if (curStatics.Length > 0)
                                        {
                                            fixed (HuedTile* phtStatics = curStatics)
                                            {
                                                HuedTile* pStatics = phtStatics;
                                                HuedTile* pStaticsEnd = pStatics + curStatics.Length;

                                                while (pStatics < pStaticsEnd)
                                                {
                                                    z = pStatics->Z;
                                                    top = z + pHeight[pStatics->Id];

                                                    if (top > highTop || (z > highZ && top >= highTop))
                                                    {
                                                        highTop = top;
                                                        highZ = z;
                                                        highId = pStatics->Id;
                                                        highHue = pStatics->Hue;
                                                        highStatic = true;
                                                    }

                                                    ++pStatics;
                                                }
                                            }
                                        }

                                        StaticTile[] pending = matrix.GetPendingStatics(x, y);
                                        if (pending != null)
                                        {
                                            foreach (StaticTile penS in pending)
                                            {
                                                if (penS.X != p || penS.Y != k)
                                                {
                                                    continue;
                                                }

                                                z = penS.Z;
                                                top = z + pHeight[penS.Id];

                                                if (top <= highTop && (z <= highZ || top < highTop))
                                                {
                                                    continue;
                                                }

                                                highTop = top;
                                                highZ = z;
                                                highId = penS.Id;
                                                highHue = penS.Hue;
                                                highStatic = true;
                                            }
                                        }

                                        top = pTiles->Z;

                                        if (top > highTop)
                                        {
                                            highId = pTiles->Id;
                                            highHue = 0;
                                            highStatic = false;
                                        }

                                        if (highHue == 0)
                                        {
                                            try
                                            {
                                                if (highStatic)
                                                {
                                                    *pvData++ = pColors[highId + 0x4000];
                                                }
                                                else
                                                {
                                                    *pvData++ = pColors[highId];
                                                }
                                            }
                                            catch
                                            {
                                                // TODO: ignored?
                                                // ignored
                                            }
                                        }
                                        else
                                        {
                                            *pvData++ = hues.GetHue(highHue - 1).Colors[(pColors[highId + 0x4000] >> 10) & 0x1F];
                                        }

                                        ++pTiles;
                                    }
                                }
                            }
                            else
                            {
                                Tile* pEnd = pTiles + 64;

                                while (pTiles < pEnd)
                                {
                                    *pvData++ = pColors[(pTiles++)->Id];
                                }
                            }
                        }
                    }
                }
            }

            return data;
        }

        /// <summary>
        /// Draws in given Bitmap with Statics
        /// </summary>
        /// <param name="x">8x8 Block</param>
        /// <param name="y">8x8 Block</param>
        /// <param name="width">8x8 Block</param>
        /// <param name="height">8x8 Block</param>
        /// <param name="bmp">8x8 Block</param>
        public void GetImage(int x, int y, int width, int height, Bitmap bmp)
        {
            GetImage(x, y, width, height, bmp, true);
        }

        /// <summary>
        /// Draws in given Bitmap
        /// </summary>
        /// <param name="x">8x8 Block</param>
        /// <param name="y">8x8 Block</param>
        /// <param name="width">8x8 Block</param>
        /// <param name="height">8x8 Block</param>
        /// <param name="bmp"></param>
        /// <param name="statics"></param>
        public void GetImage(int x, int y, int width, int height, Bitmap bmp, bool statics)
        {
            RenderCaches caches = CurrentCaches(false);
            TileMatrix matrix = Tiles;
            bool diff = DiffOn;

            CopyFull16(bmp, x, y, width, height, (bx, by) => InRange(matrix, bx, by)
                ? ColorBlock(caches, matrix, bx, by, statics, diff)
                : _black);
        }

        /// <summary>
        /// Renders the requested block region into a half-resolution bitmap (4x4 px per block).
        /// Bitmap must be Format16bppRgb555 sized (width*4, height*4).
        /// </summary>
        public void GetImageHalf(int x, int y, int width, int height, Bitmap bmp, bool statics)
        {
            RenderCaches caches = CurrentCaches(false);
            TileMatrix matrix = Tiles;
            bool diff = DiffOn;

            CopyHalf16(bmp, x, y, width, height, (bx, by) => InRange(matrix, bx, by)
                ? HalfBlock(caches, matrix, bx, by, statics, diff)
                : _blackHalf);
        }

        /// <summary>
        /// Renders the requested block region into a quarter-resolution bitmap (2x2 px per block).
        /// Bitmap must be Format16bppRgb555 sized (width*2, height*2).
        /// </summary>
        public void GetImageQuarter(int x, int y, int width, int height, Bitmap bmp, bool statics)
        {
            RenderCaches caches = CurrentCaches(false);
            TileMatrix matrix = Tiles;
            bool diff = DiffOn;

            CopyQuarter16(bmp, x, y, width, height, (bx, by) => InRange(matrix, bx, by)
                ? QuarterBlock(caches, matrix, bx, by, statics, diff)
                : _blackQuarter);
        }

        /// <summary>
        /// Copies full-resolution Rgb555 blocks (8x8 px) into <paramref name="bmp"/>.
        /// </summary>
        private static unsafe void CopyFull16(Bitmap bmp, int x, int y, int width, int height, Func<int, int, ushort[]> blocks)
        {
            BitmapData bd = bmp.LockBits(
                new Rectangle(0, 0, width << 3, height << 3), ImageLockMode.WriteOnly, PixelFormat.Format16bppRgb555);
            int stride = bd.Stride;
            int blockStride = stride << 3;

            var pStart = (byte*)bd.Scan0;

            try
            {
                for (int oy = 0, by = y; oy < height; ++oy, ++by, pStart += blockStride)
                {
                    var pRow0 = (int*)(pStart + (0 * stride));
                    var pRow1 = (int*)(pStart + (1 * stride));
                    var pRow2 = (int*)(pStart + (2 * stride));
                    var pRow3 = (int*)(pStart + (3 * stride));
                    var pRow4 = (int*)(pStart + (4 * stride));
                    var pRow5 = (int*)(pStart + (5 * stride));
                    var pRow6 = (int*)(pStart + (6 * stride));
                    var pRow7 = (int*)(pStart + (7 * stride));

                    for (int ox = 0, bx = x; ox < width; ++ox, ++bx)
                    {
                        ushort[] data = blocks(bx, by);

                        fixed (ushort* pData = data)
                        {
                            var pvData = (int*)pData;

                            *pRow0++ = *pvData++;
                            *pRow0++ = *pvData++;
                            *pRow0++ = *pvData++;
                            *pRow0++ = *pvData++;

                            *pRow1++ = *pvData++;
                            *pRow1++ = *pvData++;
                            *pRow1++ = *pvData++;
                            *pRow1++ = *pvData++;

                            *pRow2++ = *pvData++;
                            *pRow2++ = *pvData++;
                            *pRow2++ = *pvData++;
                            *pRow2++ = *pvData++;

                            *pRow3++ = *pvData++;
                            *pRow3++ = *pvData++;
                            *pRow3++ = *pvData++;
                            *pRow3++ = *pvData++;

                            *pRow4++ = *pvData++;
                            *pRow4++ = *pvData++;
                            *pRow4++ = *pvData++;
                            *pRow4++ = *pvData++;

                            *pRow5++ = *pvData++;
                            *pRow5++ = *pvData++;
                            *pRow5++ = *pvData++;
                            *pRow5++ = *pvData++;

                            *pRow6++ = *pvData++;
                            *pRow6++ = *pvData++;
                            *pRow6++ = *pvData++;
                            *pRow6++ = *pvData++;

                            *pRow7++ = *pvData++;
                            *pRow7++ = *pvData++;
                            *pRow7++ = *pvData++;
                            *pRow7++ = *pvData;
                        }
                    }
                }
            }
            finally
            {
                bmp.UnlockBits(bd);
            }
        }

        /// <summary>
        /// Copies half-resolution Rgb555 blocks (4x4 px) into <paramref name="bmp"/>.
        /// </summary>
        private static unsafe void CopyHalf16(Bitmap bmp, int x, int y, int width, int height, Func<int, int, ushort[]> blocks)
        {
            BitmapData bd = bmp.LockBits(
                new Rectangle(0, 0, width << 2, height << 2), ImageLockMode.WriteOnly, PixelFormat.Format16bppRgb555);
            int stride = bd.Stride;
            int blockStride = stride << 2; // 4 rows per block

            var pStart = (byte*)bd.Scan0;

            try
            {
                for (int oy = 0, by = y; oy < height; ++oy, ++by, pStart += blockStride)
                {
                    var pRow0 = (int*)(pStart + (0 * stride));
                    var pRow1 = (int*)(pStart + (1 * stride));
                    var pRow2 = (int*)(pStart + (2 * stride));
                    var pRow3 = (int*)(pStart + (3 * stride));

                    for (int ox = 0, bx = x; ox < width; ++ox, ++bx)
                    {
                        ushort[] data = blocks(bx, by);

                        fixed (ushort* pData = data)
                        {
                            var pvData = (int*)pData;

                            *pRow0++ = *pvData++;
                            *pRow0++ = *pvData++;
                            *pRow1++ = *pvData++;
                            *pRow1++ = *pvData++;
                            *pRow2++ = *pvData++;
                            *pRow2++ = *pvData++;
                            *pRow3++ = *pvData++;
                            *pRow3++ = *pvData;
                        }
                    }
                }
            }
            finally
            {
                bmp.UnlockBits(bd);
            }
        }

        /// <summary>
        /// Copies quarter-resolution Rgb555 blocks (2x2 px) into <paramref name="bmp"/>.
        /// </summary>
        private static unsafe void CopyQuarter16(Bitmap bmp, int x, int y, int width, int height, Func<int, int, ushort[]> blocks)
        {
            BitmapData bd = bmp.LockBits(
                new Rectangle(0, 0, width << 1, height << 1), ImageLockMode.WriteOnly, PixelFormat.Format16bppRgb555);
            int stride = bd.Stride;
            int blockStride = stride << 1; // 2 rows per block

            var pStart = (byte*)bd.Scan0;

            try
            {
                for (int oy = 0, by = y; oy < height; ++oy, ++by, pStart += blockStride)
                {
                    var pRow0 = (int*)(pStart + (0 * stride));
                    var pRow1 = (int*)(pStart + (1 * stride));

                    for (int ox = 0, bx = x; ox < width; ++ox, ++bx)
                    {
                        ushort[] data = blocks(bx, by);

                        fixed (ushort* pData = data)
                        {
                            var pvData = (int*)pData;
                            *pRow0++ = *pvData++;
                            *pRow1++ = *pvData;
                        }
                    }
                }
            }
            finally
            {
                bmp.UnlockBits(bd);
            }
        }

        /// <summary>
        /// Copies full-resolution altitude blocks (8x8 px) into an 8bpp indexed <paramref name="bmp"/>,
        /// altitude z as index z + 128.
        /// </summary>
        private static unsafe void CopyFull8(Bitmap bmp, int x, int y, int width, int height, Func<int, int, sbyte[]> blocks)
        {
            BitmapData bd = bmp.LockBits(
                new Rectangle(0, 0, width << 3, height << 3), ImageLockMode.WriteOnly, PixelFormat.Format8bppIndexed);
            int stride = bd.Stride;
            int blockStride = stride << 3;

            var pStart = (byte*)bd.Scan0;

            try
            {
                for (int oy = 0, by = y; oy < height; ++oy, ++by, pStart += blockStride)
                {
                    var pRow0 = pStart + (0 * stride);
                    var pRow1 = pStart + (1 * stride);
                    var pRow2 = pStart + (2 * stride);
                    var pRow3 = pStart + (3 * stride);
                    var pRow4 = pStart + (4 * stride);
                    var pRow5 = pStart + (5 * stride);
                    var pRow6 = pStart + (6 * stride);
                    var pRow7 = pStart + (7 * stride);

                    for (int ox = 0, bx = x; ox < width; ++ox, ++bx)
                    {
                        sbyte[] altitudeData = blocks(bx, by);

                        fixed (sbyte* pAlt = altitudeData)
                        {
                            sbyte* pa = pAlt;

                            for (int col = 0; col < 8; ++col) *pRow0++ = (byte)(*pa++ + 128);
                            for (int col = 0; col < 8; ++col) *pRow1++ = (byte)(*pa++ + 128);
                            for (int col = 0; col < 8; ++col) *pRow2++ = (byte)(*pa++ + 128);
                            for (int col = 0; col < 8; ++col) *pRow3++ = (byte)(*pa++ + 128);
                            for (int col = 0; col < 8; ++col) *pRow4++ = (byte)(*pa++ + 128);
                            for (int col = 0; col < 8; ++col) *pRow5++ = (byte)(*pa++ + 128);
                            for (int col = 0; col < 8; ++col) *pRow6++ = (byte)(*pa++ + 128);
                            for (int col = 0; col < 8; ++col) *pRow7++ = (byte)(*pa++ + 128);
                        }
                    }
                }
            }
            finally
            {
                bmp.UnlockBits(bd);
            }
        }

        public void ReportInvisibleStatics(string reportFile)
        {
            reportFile = Path.Combine(reportFile, $"staticReport-{_mapId}.csv");
            ItemData[] items = Store.TileData.ItemTable;

            // The encoding first: when code page 1252 is not registered the file is not created.
            Encoding encoding = Encoding.GetEncoding(1252);
            using (var tex = new StreamWriter(new FileStream(reportFile, FileMode.Create, FileAccess.ReadWrite), encoding))
            {
                tex.WriteLine("x;y;z;Static");

                for (int x = 0; x < Width; ++x)
                {
                    for (int y = 0; y < Height; ++y)
                    {
                        Tile currentTile = Tiles.GetLandTile(x, y);

                        foreach (HuedTile currentStatic in Tiles.GetStaticTiles(x, y))
                        {
                            if (currentStatic.Z < currentTile.Z &&
                                items[currentStatic.Id].Height + currentStatic.Z < currentTile.Z)
                            {
                                tex.WriteLine("{0};{1};{2};0x{3:X}", x, y, currentStatic.Z, currentStatic.Id);
                            }
                        }
                    }
                }
            }
        }

        public void ReportInvalidMapIDs(string reportFile)
        {
            reportFile = Path.Combine(reportFile, $"ReportInvalidMapIDs-{_mapId}.csv");
            IArtStore art = Store.Art;

            Encoding encoding = Encoding.GetEncoding(1252);
            using (var tex = new StreamWriter(new FileStream(reportFile, FileMode.Create, FileAccess.ReadWrite), encoding))
            {
                tex.WriteLine("x;y;z;Static;LandTile");

                for (int x = 0; x < Width; ++x)
                {
                    for (int y = 0; y < Height; ++y)
                    {
                        Tile currentTile = Tiles.GetLandTile(x, y);

                        if (!art.IsValidLand(currentTile.Id))
                        {
                            tex.WriteLine("{0};{1};{2};0;0x{3:X}", x, y, currentTile.Z, currentTile.Id);
                        }

                        foreach (HuedTile currentStatics in Tiles.GetStaticTiles(x, y))
                        {
                            if (!art.IsValidStatic(currentStatics.Id))
                            {
                                tex.WriteLine("{0};{1};{2};0x{3:X};0", x, y, currentStatics.Z, currentStatics.Id);
                            }
                        }
                    }
                }
            }
        }

        #region Altitude Map Rendering

        /// <summary>
        /// Returns Bitmap with altitude rendering mode support
        /// </summary>
        /// <param name="x">8x8 Block X</param>
        /// <param name="y">8x8 Block Y</param>
        /// <param name="width">Width in 8x8 Blocks</param>
        /// <param name="height">Height in 8x8 Blocks</param>
        /// <param name="statics">Include statics in rendering</param>
        /// <param name="altitudeMode">Altitude rendering mode</param>
        /// <returns>Rendered bitmap</returns>
        public Bitmap GetImageWithAltitude(int x, int y, int width, int height, bool statics, MapAltitudeMode altitudeMode)
        {
            PixelFormat format = altitudeMode == MapAltitudeMode.Altitude 
                ? PixelFormat.Format8bppIndexed 
                : PixelFormat.Format16bppRgb555;

            var bmp = new Bitmap(width << 3, height << 3, format);

            if (altitudeMode == MapAltitudeMode.Altitude)
            {
                // Create grayscale palette for altitude map
                ColorPalette palette = bmp.Palette;
                for (int i = 0; i < 256; i++)
                {
                    palette.Entries[i] = Color.FromArgb(i, i, i);
                }
                bmp.Palette = palette;
            }

            GetImageWithAltitude(x, y, width, height, bmp, statics, altitudeMode);

            return bmp;
        }

        /// <summary>
        /// Draws in given Bitmap with altitude rendering mode support
        /// </summary>
        /// <param name="x">8x8 Block X</param>
        /// <param name="y">8x8 Block Y</param>
        /// <param name="width">Width in 8x8 Blocks</param>
        /// <param name="height">Height in 8x8 Blocks</param>
        /// <param name="bmp">Target bitmap</param>
        /// <param name="statics">Include statics in rendering</param>
        /// <param name="altitudeMode">Altitude rendering mode</param>
        public void GetImageWithAltitude(int x, int y, int width, int height, Bitmap bmp, bool statics, MapAltitudeMode altitudeMode)
        {
            bool lit = altitudeMode == MapAltitudeMode.NormalWithAltitude;
            RenderCaches caches = CurrentCaches(lit);
            TileMatrix matrix = Tiles;
            bool diff = DiffOn;

            if (altitudeMode == MapAltitudeMode.Altitude)
            {
                // 8-bit altitude mode
                CopyFull8(bmp, x, y, width, height, (bx, by) => InRange(matrix, bx, by)
                    ? AltitudeBlock(caches, matrix, bx, by, statics, diff)
                    : _blackAltitude);
            }
            else
            {
                // 16-bit color modes (Normal and NormalWithAltitude)
                CopyFull16(bmp, x, y, width, height, (bx, by) => !InRange(matrix, bx, by)
                    ? _black
                    : lit
                        ? LitBlock(caches, matrix, bx, by, statics, diff)
                        : ColorBlock(caches, matrix, bx, by, statics, diff));
            }
        }

        /// <summary>
        /// Gets altitude data for an 8x8 block
        /// </summary>
        private sbyte[] GetAltitudeBlock(TileMatrix matrix, int x, int y, bool drawStatics, bool diff)
        {
            var altitudeData = new sbyte[64];

            if (!InRange(matrix, x, y))
            {
                return altitudeData;
            }

            // Not kept in the matrix: the rendered block is cached, and the raw tiles of a whole
            // facet would hold several times its memory.
            Tile[] tiles = matrix.GetLandBlock(x, y, diff, false);
            HuedTile[][][] staticBlock = drawStatics ? matrix.GetStaticBlock(x, y, diff, false) : null;

            unsafe
            {
                fixed (int* pHeight = Store.TileData.HeightTable)
                {
                    fixed (Tile* ptTiles = tiles)
                    {
                        Tile* pTiles = ptTiles;

                        for (int k = 0; k < 8; ++k)
                        {
                            for (int p = 0; p < 8; ++p)
                            {
                                int idx = k * 8 + p;
                                int highTop = -255;
                                int highZ = -255;
                                int highId = 0;

                                if (drawStatics)
                                {
                                    HuedTile[] curStatics = staticBlock[p][k];

                                    if (curStatics.Length > 0)
                                    {
                                        fixed (HuedTile* phtStatics = curStatics)
                                        {
                                            HuedTile* pStatics = phtStatics;
                                            HuedTile* pStaticsEnd = pStatics + curStatics.Length;

                                            while (pStatics < pStaticsEnd)
                                            {
                                                int z = pStatics->Z;
                                                int top = z + pHeight[pStatics->Id];

                                                if (top > highTop || (z > highZ && top >= highTop))
                                                {
                                                    highTop = top;
                                                    highZ = z;
                                                    highId = pStatics->Id;
                                                }

                                                ++pStatics;
                                            }
                                        }
                                    }

                                    StaticTile[] pending = matrix.GetPendingStatics(x, y);
                                    if (pending != null)
                                    {
                                        foreach (StaticTile penS in pending)
                                        {
                                            if (penS.X != p || penS.Y != k)
                                            {
                                                continue;
                                            }

                                            int z = penS.Z;
                                            int top = z + pHeight[penS.Id];

                                            if (top > highTop || (z > highZ && top >= highTop))
                                            {
                                                highTop = top;
                                                highZ = z;
                                                highId = penS.Id;
                                            }
                                        }
                                    }
                                }

                                int landTop = pTiles->Z;
                                if (landTop > highTop || !drawStatics)
                                {
                                    highZ = landTop;
                                }

                                altitudeData[idx] = (sbyte)Math.Clamp(highZ, -128, 127);
                                ++pTiles;
                            }
                        }
                    }
                }
            }

            return altitudeData;
        }

        /// <summary>
        /// Process colors with altitude-based shading (translates Pascal ProcessBlock/ProcessQuad/ProcessColor)
        /// </summary>
        private static ushort[] ProcessBlockWithAltitude(ushort[] colors, sbyte[] altitudes, MapShadingOptions shading)
        {
            // Get current shading settings based on preset
            AltitudeShadingSettings settings = shading.Current;

            // Use configurable intensity (lower = more contrast, higher = softer)
            int maxSlope = Math.Clamp(shading.AltitudeIntensity, 1, 20);

            ushort[] processed = new ushort[64];
            Array.Copy(colors, processed, 64);

            // Light source comes from northwest (negative X, negative Y direction)
            const float lightX = -0.577f; // Northwest direction (normalized)
            const float lightY = -0.577f;
            const float lightZ = 0.577f;  // Equal components for 45-degree angle

            // Calculate lighting for each pixel using its surrounding pixels
            for (int y = 0; y < 8; y++)
            {
                for (int x = 0; x < 8; x++)
                {
                    int idx = y * 8 + x;

                    // Get altitude differences using configurable smoothing
                    float dx = GetAltitudeDifference(altitudes, x, y, 1, 0, settings.GradientSmoothing);
                    float dy = GetAltitudeDifference(altitudes, x, y, 0, 1, settings.GradientSmoothing);

                    // Calculate surface normal with configurable nz
                    float nx = -dx;
                    float ny = -dy;
                    float nz = settings.NormalZ + (maxSlope - 10) * 0.5f; // Adjust based on intensity

                    // Normalize the normal vector
                    float length = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
                    if (length > 0)
                    {
                        nx /= length;
                        ny /= length;
                        nz /= length;
                    }

                    // Calculate dot product with light direction (lambertian lighting)
                    float dotProduct = nx * lightX + ny * lightY + nz * lightZ;
                    dotProduct = Math.Clamp(dotProduct, 0.0f, 1.0f);

                    // Apply configurable brightness range
                    float baseIntensity = 20.0f / maxSlope; // Higher maxSlope = less intense
                    float range = settings.BrightnessRange * baseIntensity;
                    float multiplier = 1.0f + (dotProduct - 0.5f) * 2.0f * range;

                    // Clamp to safe range based on brightness range
                    float minMult = 1.0f - range;
                    float maxMult = 1.0f + range;
                    multiplier = Math.Clamp(multiplier, minMult, maxMult);

                    // Apply lighting to the color
                    processed[idx] = ApplyLighting(processed[idx], multiplier);
                }
            }

            return processed;
        }

        /// <summary>
        /// Get altitude difference in a specific direction, with bounds checking and averaging
        /// </summary>
        private static float GetAltitudeDifference(sbyte[] altitudes, int x, int y, int dx, int dy, float smoothing)
        {
            int x1 = Math.Max(0, Math.Min(7, x - dx));
            int y1 = Math.Max(0, Math.Min(7, y - dy));
            int x2 = Math.Max(0, Math.Min(7, x + dx));
            int y2 = Math.Max(0, Math.Min(7, y + dy));

            int idx1 = y1 * 8 + x1;
            int idx2 = y2 * 8 + x2;

            return (altitudes[idx2] - altitudes[idx1]) * smoothing;
        }

        /// <summary>
        /// Apply lighting multiplier to a color
        /// </summary>
        private static ushort ApplyLighting(ushort color, float multiplier)
        {
            // Extract RGB components from 15-bit color (RGB555)
            int red = (color >> 10) & 0x1F;
            int green = (color >> 5) & 0x1F;
            int blue = color & 0x1F;

            // Apply multiplier
            red = (int)(red * multiplier);
            green = (int)(green * multiplier);
            blue = (int)(blue * multiplier);

            // Clamp to 5-bit range
            red = Math.Clamp(red, 0, 31);
            green = Math.Clamp(green, 0, 31);
            blue = Math.Clamp(blue, 0, 31);

            // Recombine into RGB555 format
            return (ushort)((red << 10) | (green << 5) | blue);
        }

        #endregion
    }
}