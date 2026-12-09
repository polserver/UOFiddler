using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using Ultima.Statics;

namespace Ultima
{
    /// <summary>
    /// Altitude rendering mode for map preview generation
    /// </summary>
    public enum MapAltitudeMode
    {
        /// <summary>
        /// Normal flat rendering without altitude effects
        /// </summary>
        Normal,
        /// <summary>
        /// Normal rendering with altitude-based shading
        /// </summary>
        NormalWithAltitude,
        /// <summary>
        /// Pure altitude map (grayscale based on height)
        /// </summary>
        Altitude
    }

    /// <summary>
    /// Altitude shading preset configuration
    /// </summary>
    public enum AltitudeShadingPreset
    {
        /// <summary>
        /// Dramatic, high-contrast shading with sharp edges
        /// </summary>
        Sharp,
        /// <summary>
        /// More pronounced shading with higher contrast
        /// </summary>
        Normal,
        /// <summary>
        /// Very subtle, smooth shading (matches UO client closely)
        /// </summary>
        Soft,
        /// <summary>
        /// Custom settings (uses manual configuration)
        /// </summary>
        Custom
    }

    /// <summary>
    /// Configuration for altitude-based shading effects
    /// </summary>
    public class AltitudeShadingSettings
    {
        /// <summary>
        /// Surface normal Z-component (higher = softer shading)
        /// Sharp: 2.0, Normal: 4.0, Soft: 8.0+
        /// </summary>
        public float NormalZ { get; set; } = 8.0f;

        /// <summary>
        /// Brightness variation range (0.0 to 0.5)
        /// Sharp: 0.40 (±40%), Normal: 0.30 (±30%), Soft: 0.15 (±15%)
        /// </summary>
        public float BrightnessRange { get; set; } = 0.15f;

        /// <summary>
        /// Altitude gradient smoothing factor
        /// Sharp: 0.75, Normal: 0.50, Soft: 0.25
        /// </summary>
        public float GradientSmoothing { get; set; } = 0.25f;

        /// <summary>
        /// Gets preset configuration
        /// </summary>
        public static AltitudeShadingSettings GetPreset(AltitudeShadingPreset preset)
        {
            return preset switch
            {
                AltitudeShadingPreset.Sharp => new AltitudeShadingSettings
                {
                    NormalZ = 2.0f,
                    BrightnessRange = 0.40f,
                    GradientSmoothing = 0.75f
                },
                AltitudeShadingPreset.Normal => new AltitudeShadingSettings
                {
                    NormalZ = 4.0f,
                    BrightnessRange = 0.30f,
                    GradientSmoothing = 0.50f
                },
                AltitudeShadingPreset.Soft => new AltitudeShadingSettings
                {
                    NormalZ = 8.0f,
                    BrightnessRange = 0.15f,
                    GradientSmoothing = 0.25f
                },
                _ => new AltitudeShadingSettings() // Default to Soft
            };
        }
    }

    /// <summary>
    /// One facet: its block grid (<see cref="Tiles"/>) and the radar-colour renderings drawn from it.
    /// A facet made by a <see cref="MapStore"/> reads that store's client; one made with a public
    /// constructor follows <see cref="UltimaClient.Default"/> at the time of use. The static members
    /// forward to <see cref="UltimaClient.Default"/>'s <see cref="UltimaClient.Maps"/>, except the
    /// altitude-shading settings, which are drawing preferences shared by every facet of every client.
    /// </summary>
    public sealed class Map : IDisposable
    {
        private TileMatrix _tiles;
        private readonly int _mapId;
        private readonly string _path;
        private readonly UltimaClient _client;
        private bool _disposed;

        // The shading options and generation the lit cache was built under; either changing drops it.
        private MapShadingOptions _litShading;
        private int _litGeneration;

        /// <summary>
        /// The default client's <see cref="MapShadingOptions.AltitudeIntensity"/>.
        /// </summary>
        [Obsolete("Use UltimaClient.Maps.Shading (MapShadingOptions) of the client you work with.")]
        public static int AltitudeIntensity
        {
            get => UltimaClient.Default.Maps.Shading.AltitudeIntensity;
            set => UltimaClient.Default.Maps.Shading.AltitudeIntensity = value;
        }

        /// <summary>
        /// The default client's <see cref="MapShadingOptions.ShadingPreset"/>.
        /// </summary>
        [Obsolete("Use UltimaClient.Maps.Shading (MapShadingOptions) of the client you work with.")]
        public static AltitudeShadingPreset ShadingPreset
        {
            get => UltimaClient.Default.Maps.Shading.ShadingPreset;
            set => UltimaClient.Default.Maps.Shading.ShadingPreset = value;
        }

        /// <summary>
        /// The default client's <see cref="MapShadingOptions.CustomShadingSettings"/>.
        /// </summary>
        [Obsolete("Use UltimaClient.Maps.Shading (MapShadingOptions) of the client you work with.")]
        public static AltitudeShadingSettings CustomShadingSettings
        {
            get => UltimaClient.Default.Maps.Shading.CustomShadingSettings;
            set => UltimaClient.Default.Maps.Shading.CustomShadingSettings = value;
        }

        /// <summary>
        /// Clears the cached altitude-shaded color blocks of the default client's facets
        /// (<see cref="MapShadingOptions.InvalidateAltitudeShadingCache"/>).
        /// </summary>
        [Obsolete("Use UltimaClient.Maps.Shading (MapShadingOptions) of the client you work with.")]
        public static void InvalidateAltitudeShadingCache()
        {
            UltimaClient.Default.Maps.Shading.InvalidateAltitudeShadingCache();
        }

        private void ClearLitCache()
        {
            _litCache = null;
            _litCacheNoStatics = null;
            _litCacheNoPatch = null;
            _litCacheNoStaticsNoPatch = null;
        }

        /// <summary>
        /// The default client's Use Map Diff setting (<see cref="MapStore.UseDiff"/>). Setting it
        /// reloads the default client's facets.
        /// </summary>
        [Obsolete("Use UltimaClient.Maps.UseDiff (IMapStore) of the client you work with.")]
        public static bool UseDiff
        {
            get => UltimaClient.Default.Maps.UseDiff;
            set => UltimaClient.Default.Maps.UseDiff = value;
        }

        [Obsolete("Use UltimaClient.Maps.Felucca (IMapStore) of the client you work with.")]
        public static Map Felucca
        {
            get => UltimaClient.Default.Maps.Felucca;
            set => UltimaClient.Default.Maps.Felucca = value;
        }

        [Obsolete("Use UltimaClient.Maps.Trammel (IMapStore) of the client you work with.")]
        public static Map Trammel
        {
            get => UltimaClient.Default.Maps.Trammel;
            set => UltimaClient.Default.Maps.Trammel = value;
        }

        [Obsolete("Use UltimaClient.Maps.Ilshenar (IMapStore) of the client you work with.")]
        public static Map Ilshenar => UltimaClient.Default.Maps.Ilshenar;

        [Obsolete("Use UltimaClient.Maps.Malas (IMapStore) of the client you work with.")]
        public static Map Malas => UltimaClient.Default.Maps.Malas;

        [Obsolete("Use UltimaClient.Maps.Tokuno (IMapStore) of the client you work with.")]
        public static Map Tokuno => UltimaClient.Default.Maps.Tokuno;

        [Obsolete("Use UltimaClient.Maps.TerMur (IMapStore) of the client you work with.")]
        public static Map TerMur => UltimaClient.Default.Maps.TerMur;

        [Obsolete("Use UltimaClient.Maps.Custom (IMapStore) of the client you work with.")]
        public static Map Custom
        {
            get => UltimaClient.Default.Maps.Custom;
            set => UltimaClient.Default.Maps.Custom = value;
        }

        [Obsolete("Use UltimaClient.Maps.StartUpSetDiff (IMapStore) of the client you work with.")]
        public static void StartUpSetDiff(bool value)
        {
            UltimaClient.Default.Maps.StartUpSetDiff(value);
        }

        [Obsolete("Use UltimaClient.Maps.CreateMap (IMapStore) of the client you work with.")]
        public Map(int fileIndex, int mapId, int width, int height)
            : this(null, null, fileIndex, mapId, width, height)
        {
        }

        [Obsolete("Use UltimaClient.Maps.CreateMap (IMapStore) of the client you work with.")]
        public Map(string path, int fileIndex, int mapId, int width, int height)
            : this(null, path, fileIndex, mapId, width, height)
        {
        }

        /// <summary>
        /// A facet of <paramref name="client"/>'s own files.
        /// </summary>
        internal Map(UltimaClient client, int fileIndex, int mapId, int width, int height)
            : this(client, null, fileIndex, mapId, width, height)
        {
        }

        /// <summary>
        /// A facet whose art, tile data, hues, radar colors and diff setting come from
        /// <paramref name="client"/> (null: <see cref="UltimaClient.Default"/> at the time of use), and
        /// whose files come from <paramref name="path"/> or, when that is null, from the client.
        /// </summary>
        internal Map(UltimaClient client, string path, int fileIndex, int mapId, int width, int height)
        {
            _client = client;
            FileIndex = fileIndex;
            _mapId = mapId;
            Width = width;
            Height = height;
            _path = path;
        }

        /// <summary>
        /// The client this facet reads.
        /// </summary>
        internal UltimaClient Client => _client ?? UltimaClient.Default;

        /// <summary>
        /// The Use Map Diff setting of <see cref="Client"/>.
        /// </summary>
        private bool DiffOn => Client.Maps.UseDiff;

        /// <summary>
        /// Closes the map and statics files if they were opened, without creating the tile matrix.
        /// </summary>
        public void CloseStreams()
        {
            _tiles?.CloseStreams();
        }

        /// <summary>
        /// Closes the files of the default client's facets and drops their blocks and caches
        /// (<see cref="MapStore.Reload"/>).
        /// </summary>
        [Obsolete("Use UltimaClient.Maps.Reload (IMapStore) of the client you work with.")]
        public static void Reload()
        {
            UltimaClient.Default.Maps.Reload();
        }

        /// <summary>
        /// Closes the files and drops the blocks and rendered caches; the next read opens the files
        /// again. The cached-flags of <see cref="IsCached"/> are kept, as they always were.
        /// </summary>
        internal void Unload()
        {
            _tiles?.CloseStreams();
            _tiles = null;

            _cache = null;
            _cacheNoStatics = null;
            _cacheNoPatch = null;
            _cacheNoStaticsNoPatch = null;

            ClearMipCaches();
            ClearAltitudeCaches();
            ClearLitCache();
        }

        /// <summary>
        /// Closes the map and statics files for good: <see cref="Tiles"/> throws
        /// <see cref="ObjectDisposedException"/> afterwards.
        /// </summary>
        public void Dispose()
        {
            _disposed = true;
            _tiles?.Dispose();
        }

        private void ClearMipCaches()
        {
            _cacheHalf = null;
            _cacheHalfNoStatics = null;
            _cacheHalfNoPatch = null;
            _cacheHalfNoStaticsNoPatch = null;
            _cacheQuarter = null;
            _cacheQuarterNoStatics = null;
            _cacheQuarterNoPatch = null;
            _cacheQuarterNoStaticsNoPatch = null;
        }

        private void ClearAltitudeCaches()
        {
            _altitudeCache = null;
            _altitudeCacheNoStatics = null;
            _altitudeCacheNoPatch = null;
            _altitudeCacheNoStaticsNoPatch = null;
        }

        public void ResetCache()
        {
            _cache = null;
            _cacheNoPatch = null;
            _cacheNoStatics = null;
            _cacheNoStaticsNoPatch = null;

            ClearMipCaches();
            ClearAltitudeCaches();
            ClearLitCache();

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

                return _tiles ??= new TileMatrix(_client, FileIndex, _mapId, Width, Height, _path);
            }
        }

        public int Width { get; set; }

        public int Height { get; }

        public int FileIndex { get; }

        ///// <summary>
        ///// Returns Bitmap with Statics
        ///// </summary>
        ///// <param name="x">8x8 Block</param>
        ///// <param name="y">8x8 Block</param>
        ///// <param name="width">8x8 Block</param>
        ///// <param name="height">8x8 Block</param>
        ///// <returns></returns>
        // TODO: unused?
        //public Bitmap GetImage(int x, int y, int width, int height)
        //{
        //    return GetImage(x, y, width, height, true);
        //}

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

        private bool _isCachedDefault;
        private bool _isCachedNoStatics;
        private bool _isCachedNoPatch;
        private bool _isCachedNoStaticsNoPatch;

        private ushort[][][] _cache;
        private ushort[][][] _cacheNoStatics;
        private ushort[][][] _cacheNoPatch;
        private ushort[][][] _cacheNoStaticsNoPatch;
        private ushort[] _black;

        // Half-resolution mipmap (4x4 px per block, 16 ushorts)
        private ushort[][][] _cacheHalf;
        private ushort[][][] _cacheHalfNoStatics;
        private ushort[][][] _cacheHalfNoPatch;
        private ushort[][][] _cacheHalfNoStaticsNoPatch;
        private ushort[] _blackHalf;

        // Quarter-resolution mipmap (2x2 px per block, 4 ushorts)
        private ushort[][][] _cacheQuarter;
        private ushort[][][] _cacheQuarterNoStatics;
        private ushort[][][] _cacheQuarterNoPatch;
        private ushort[][][] _cacheQuarterNoStaticsNoPatch;
        private ushort[] _blackQuarter;

        // Per-block altitude data (sbyte[64])
        private sbyte[][][] _altitudeCache;
        private sbyte[][][] _altitudeCacheNoStatics;
        private sbyte[][][] _altitudeCacheNoPatch;
        private sbyte[][][] _altitudeCacheNoStaticsNoPatch;
        private sbyte[] _blackAltitude;

        // Pre-shaded color blocks for NormalWithAltitude mode (ushort[64])
        private ushort[][][] _litCache;
        private ushort[][][] _litCacheNoStatics;
        private ushort[][][] _litCacheNoPatch;
        private ushort[][][] _litCacheNoStaticsNoPatch;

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
            TileMatrix matrix = Tiles;

            if (x < 0 || y < 0 || x >= matrix.BlockWidth || y >= matrix.BlockHeight)
            {
                _black ??= new ushort[64];
                return;
            }

            ushort[][][] cache = EnsureColorCacheArray(statics);

            if (cache[y] == null)
            {
                cache[y] = new ushort[_tiles.BlockWidth][];
            }

            if (cache[y][x] == null)
            {
                cache[y][x] = RenderBlock(x, y, statics, DiffOn);
            }
        }

        private ushort[][][] EnsureColorCacheArray(bool statics)
        {
            ushort[][][] cache;
            if (DiffOn)
            {
                cache = statics ? _cache : _cacheNoStatics;
                if (cache == null)
                {
                    cache = new ushort[_tiles.BlockHeight][][];
                    if (statics) _cache = cache; else _cacheNoStatics = cache;
                }
            }
            else
            {
                cache = statics ? _cacheNoPatch : _cacheNoStaticsNoPatch;
                if (cache == null)
                {
                    cache = new ushort[_tiles.BlockHeight][][];
                    if (statics) _cacheNoPatch = cache; else _cacheNoStaticsNoPatch = cache;
                }
            }
            return cache;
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

        private ushort[] GetRenderedBlock(int x, int y, bool statics)
        {
            TileMatrix matrix = Tiles;

            if (x < 0 || y < 0 || x >= matrix.BlockWidth || y >= matrix.BlockHeight)
            {
                return _black ??= new ushort[64];
            }

            bool diff = DiffOn;
            ushort[][][] cache;
            if (diff)
            {
                cache = (statics ? _cache : _cacheNoStatics);
            }
            else
            {
                cache = (statics ? _cacheNoPatch : _cacheNoStaticsNoPatch);
            }

            if (cache == null)
            {
                if (diff)
                {
                    if (statics)
                    {
                        _cache = cache = new ushort[_tiles.BlockHeight][][];
                    }
                    else
                    {
                        _cacheNoStatics = cache = new ushort[_tiles.BlockHeight][][];
                    }
                }
                else
                {
                    if (statics)
                    {
                        _cacheNoPatch = cache = new ushort[_tiles.BlockHeight][][];
                    }
                    else
                    {
                        _cacheNoStaticsNoPatch = cache = new ushort[_tiles.BlockHeight][][];
                    }
                }
            }

            if (cache[y] == null)
            {
                cache[y] = new ushort[_tiles.BlockWidth][];
            }

            ushort[] data = cache[y][x];

            if (data == null)
            {
                cache[y][x] = data = RenderBlock(x, y, statics, diff);
            }

            return data;
        }

        private sbyte[] GetAltitudeBlockCached(int x, int y, bool statics)
        {
            TileMatrix matrix = Tiles;

            if (x < 0 || y < 0 || x >= matrix.BlockWidth || y >= matrix.BlockHeight)
            {
                return _blackAltitude ??= new sbyte[64];
            }

            sbyte[][][] cache;
            if (DiffOn)
            {
                cache = statics ? _altitudeCache : _altitudeCacheNoStatics;
            }
            else
            {
                cache = statics ? _altitudeCacheNoPatch : _altitudeCacheNoStaticsNoPatch;
            }

            if (cache == null)
            {
                cache = new sbyte[_tiles.BlockHeight][][];
                if (DiffOn)
                {
                    if (statics) _altitudeCache = cache; else _altitudeCacheNoStatics = cache;
                }
                else
                {
                    if (statics) _altitudeCacheNoPatch = cache; else _altitudeCacheNoStaticsNoPatch = cache;
                }
            }

            if (cache[y] == null)
            {
                cache[y] = new sbyte[_tiles.BlockWidth][];
            }

            sbyte[] data = cache[y][x];

            if (data == null)
            {
                cache[y][x] = data = GetAltitudeBlock(x, y, statics);
            }

            return data;
        }

        private ushort[] GetLitBlock(int x, int y, bool statics)
        {
            TileMatrix matrix = Tiles;

            MapShadingOptions shading = Client.Maps.Shading;
            int generation = shading.Generation;
            if (_litShading != shading || _litGeneration != generation)
            {
                ClearLitCache();
                _litShading = shading;
                _litGeneration = generation;
            }

            if (x < 0 || y < 0 || x >= matrix.BlockWidth || y >= matrix.BlockHeight)
            {
                return _black ??= new ushort[64];
            }

            ushort[][][] cache;
            if (DiffOn)
            {
                cache = statics ? _litCache : _litCacheNoStatics;
            }
            else
            {
                cache = statics ? _litCacheNoPatch : _litCacheNoStaticsNoPatch;
            }

            if (cache == null)
            {
                cache = new ushort[_tiles.BlockHeight][][];
                if (DiffOn)
                {
                    if (statics) _litCache = cache; else _litCacheNoStatics = cache;
                }
                else
                {
                    if (statics) _litCacheNoPatch = cache; else _litCacheNoStaticsNoPatch = cache;
                }
            }

            if (cache[y] == null)
            {
                cache[y] = new ushort[_tiles.BlockWidth][];
            }

            ushort[] data = cache[y][x];

            if (data == null)
            {
                ushort[] colors = GetRenderedBlock(x, y, statics);
                sbyte[] altitudes = GetAltitudeBlockCached(x, y, statics);
                cache[y][x] = data = ProcessBlockWithAltitude(colors, altitudes, shading);
            }

            return data;
        }

        private ushort[] GetRenderedBlockHalf(int x, int y, bool statics)
        {
            TileMatrix matrix = Tiles;

            if (x < 0 || y < 0 || x >= matrix.BlockWidth || y >= matrix.BlockHeight)
            {
                return _blackHalf ??= new ushort[16];
            }

            ushort[][][] cache;
            if (DiffOn)
            {
                cache = statics ? _cacheHalf : _cacheHalfNoStatics;
            }
            else
            {
                cache = statics ? _cacheHalfNoPatch : _cacheHalfNoStaticsNoPatch;
            }

            if (cache == null)
            {
                cache = new ushort[_tiles.BlockHeight][][];
                if (DiffOn)
                {
                    if (statics) _cacheHalf = cache; else _cacheHalfNoStatics = cache;
                }
                else
                {
                    if (statics) _cacheHalfNoPatch = cache; else _cacheHalfNoStaticsNoPatch = cache;
                }
            }

            if (cache[y] == null)
            {
                cache[y] = new ushort[_tiles.BlockWidth][];
            }

            ushort[] data = cache[y][x];

            if (data == null)
            {
                ushort[] full = GetRenderedBlock(x, y, statics);
                var half = new ushort[16];
                // Subsample 8x8 -> 4x4 (nearest neighbour, same as GDI NearestNeighbor)
                for (int j = 0; j < 4; ++j)
                {
                    int srcRow = (j * 2) * 8;
                    int dstRow = j * 4;
                    half[dstRow + 0] = full[srcRow + 0];
                    half[dstRow + 1] = full[srcRow + 2];
                    half[dstRow + 2] = full[srcRow + 4];
                    half[dstRow + 3] = full[srcRow + 6];
                }
                cache[y][x] = data = half;
            }

            return data;
        }

        private ushort[] GetRenderedBlockQuarter(int x, int y, bool statics)
        {
            TileMatrix matrix = Tiles;

            if (x < 0 || y < 0 || x >= matrix.BlockWidth || y >= matrix.BlockHeight)
            {
                return _blackQuarter ??= new ushort[4];
            }

            ushort[][][] cache;
            if (DiffOn)
            {
                cache = statics ? _cacheQuarter : _cacheQuarterNoStatics;
            }
            else
            {
                cache = statics ? _cacheQuarterNoPatch : _cacheQuarterNoStaticsNoPatch;
            }

            if (cache == null)
            {
                cache = new ushort[_tiles.BlockHeight][][];
                if (DiffOn)
                {
                    if (statics) _cacheQuarter = cache; else _cacheQuarterNoStatics = cache;
                }
                else
                {
                    if (statics) _cacheQuarterNoPatch = cache; else _cacheQuarterNoStaticsNoPatch = cache;
                }
            }

            if (cache[y] == null)
            {
                cache[y] = new ushort[_tiles.BlockWidth][];
            }

            ushort[] data = cache[y][x];

            if (data == null)
            {
                ushort[] full = GetRenderedBlock(x, y, statics);
                cache[y][x] = data = new ushort[]
                {
                    full[0],  full[4],
                    full[32], full[36]
                };
            }

            return data;
        }

        private unsafe ushort[] RenderBlock(int x, int y, bool drawStatics, bool diff)
        {
            var data = new ushort[64];

            Tile[] tiles = _tiles.GetLandBlock(x, y, diff);

            UltimaClient client = Client;
            IHueStore hues = client.Hues;

            fixed (ushort* pColors = client.RadarColors.Colors)
            {
                fixed (int* pHeight = client.TileData.HeightTable)
                {
                    fixed (Tile* ptTiles = tiles)
                    {
                        Tile* pTiles = ptTiles;

                        fixed (ushort* pData = data)
                        {
                            ushort* pvData = pData;

                            if (drawStatics)
                            {
                                HuedTile[][][] statics = _tiles.GetStaticBlock(x, y, diff);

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

                                        StaticTile[] pending = _tiles.GetPendingStatics(x, y);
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
        public unsafe void GetImage(int x, int y, int width, int height, Bitmap bmp, bool statics)
        {
            BitmapData bd = bmp.LockBits(
                new Rectangle(0, 0, width << 3, height << 3), ImageLockMode.WriteOnly, PixelFormat.Format16bppRgb555);
            int stride = bd.Stride;
            int blockStride = stride << 3;

            var pStart = (byte*)bd.Scan0;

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
                    ushort[] data = GetRenderedBlock(bx, by, statics);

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

            bmp.UnlockBits(bd);
        }

        /// <summary>
        /// Renders the requested block region into a half-resolution bitmap (4x4 px per block).
        /// Bitmap must be Format16bppRgb555 sized (width*4, height*4).
        /// </summary>
        public unsafe void GetImageHalf(int x, int y, int width, int height, Bitmap bmp, bool statics)
        {
            BitmapData bd = bmp.LockBits(
                new Rectangle(0, 0, width << 2, height << 2), ImageLockMode.WriteOnly, PixelFormat.Format16bppRgb555);
            int stride = bd.Stride;
            int blockStride = stride << 2; // 4 rows per block

            var pStart = (byte*)bd.Scan0;

            for (int oy = 0, by = y; oy < height; ++oy, ++by, pStart += blockStride)
            {
                var pRow0 = (int*)(pStart + (0 * stride));
                var pRow1 = (int*)(pStart + (1 * stride));
                var pRow2 = (int*)(pStart + (2 * stride));
                var pRow3 = (int*)(pStart + (3 * stride));

                for (int ox = 0, bx = x; ox < width; ++ox, ++bx)
                {
                    ushort[] data = GetRenderedBlockHalf(bx, by, statics);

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

            bmp.UnlockBits(bd);
        }

        /// <summary>
        /// Renders the requested block region into a quarter-resolution bitmap (2x2 px per block).
        /// Bitmap must be Format16bppRgb555 sized (width*2, height*2).
        /// </summary>
        public unsafe void GetImageQuarter(int x, int y, int width, int height, Bitmap bmp, bool statics)
        {
            BitmapData bd = bmp.LockBits(
                new Rectangle(0, 0, width << 1, height << 1), ImageLockMode.WriteOnly, PixelFormat.Format16bppRgb555);
            int stride = bd.Stride;
            int blockStride = stride << 1; // 2 rows per block

            var pStart = (byte*)bd.Scan0;

            for (int oy = 0, by = y; oy < height; ++oy, ++by, pStart += blockStride)
            {
                var pRow0 = (int*)(pStart + (0 * stride));
                var pRow1 = (int*)(pStart + (1 * stride));

                for (int ox = 0, bx = x; ox < width; ++ox, ++bx)
                {
                    ushort[] data = GetRenderedBlockQuarter(bx, by, statics);

                    fixed (ushort* pData = data)
                    {
                        var pvData = (int*)pData;
                        *pRow0++ = *pvData++;
                        *pRow1++ = *pvData;
                    }
                }
            }

            bmp.UnlockBits(bd);
        }

        /// <summary>
        /// Kept so existing plugins keep compiling. New code should drive
        /// <see cref="Ultima.Statics.StaticsDefragmenter"/> directly, which exposes the filters,
        /// the dry run and the report this overload cannot.
        /// </summary>
        [Obsolete("Use Ultima.Statics.StaticsDefragmenter, which reports what it removed instead of dropping tiles silently.")]
        public static void DefragStatics(string path, Map map, int width, int height, bool remove)
        {
            StaticsDefragOptions options = StaticsDefragOptions.Legacy(path, map, remove);

            options.BlockWidth = width >> 3;
            options.BlockHeight = height >> 3;

            StaticsDefragmenter.Defrag(options);
        }

        /// <summary>
        /// <see cref="MapStore.RewriteMap"/> of the default client.
        /// </summary>
        [Obsolete("Use UltimaClient.Maps.RewriteMap (IMapStore) of the client you work with.")]
        public static void RewriteMap(string path, int mapIndex, int width, int height)
        {
            UltimaClient.Default.Maps.RewriteMap(path, mapIndex, width, height);
        }

        public void ReportInvisibleStatics(string reportFile)
        {
            reportFile = Path.Combine(reportFile, $"staticReport-{_mapId}.csv");
            ItemData[] items = Client.TileData.ItemTable;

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
            IArtStore art = Client.Art;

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
        public unsafe void GetImageWithAltitude(int x, int y, int width, int height, Bitmap bmp, bool statics, MapAltitudeMode altitudeMode)
        {
            PixelFormat format = altitudeMode == MapAltitudeMode.Altitude
                ? PixelFormat.Format8bppIndexed
                : PixelFormat.Format16bppRgb555;

            BitmapData bd = bmp.LockBits(
                new Rectangle(0, 0, width << 3, height << 3), ImageLockMode.WriteOnly, format);
            int stride = bd.Stride;
            int blockStride = stride << 3;

            var pStart = (byte*)bd.Scan0;

            if (altitudeMode == MapAltitudeMode.Altitude)
            {
                // 8-bit altitude mode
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
                        sbyte[] altitudeData = GetAltitudeBlockCached(bx, by, statics);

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
            else
            {
                // 16-bit color modes (Normal and NormalWithAltitude)
                bool withAltitude = altitudeMode == MapAltitudeMode.NormalWithAltitude;

                for (int oy = 0, by = y; oy < height; ++oy, ++by, pStart += blockStride)
                {
                    var pRow0 = (ushort*)(pStart + (0 * stride));
                    var pRow1 = (ushort*)(pStart + (1 * stride));
                    var pRow2 = (ushort*)(pStart + (2 * stride));
                    var pRow3 = (ushort*)(pStart + (3 * stride));
                    var pRow4 = (ushort*)(pStart + (4 * stride));
                    var pRow5 = (ushort*)(pStart + (5 * stride));
                    var pRow6 = (ushort*)(pStart + (6 * stride));
                    var pRow7 = (ushort*)(pStart + (7 * stride));

                    for (int ox = 0, bx = x; ox < width; ++ox, ++bx)
                    {
                        ushort[] colorData = withAltitude
                            ? GetLitBlock(bx, by, statics)
                            : GetRenderedBlock(bx, by, statics);

                        fixed (ushort* pData = colorData)
                        {
                            ushort* pd = pData;

                            for (int col = 0; col < 8; ++col) *pRow0++ = *pd++;
                            for (int col = 0; col < 8; ++col) *pRow1++ = *pd++;
                            for (int col = 0; col < 8; ++col) *pRow2++ = *pd++;
                            for (int col = 0; col < 8; ++col) *pRow3++ = *pd++;
                            for (int col = 0; col < 8; ++col) *pRow4++ = *pd++;
                            for (int col = 0; col < 8; ++col) *pRow5++ = *pd++;
                            for (int col = 0; col < 8; ++col) *pRow6++ = *pd++;
                            for (int col = 0; col < 8; ++col) *pRow7++ = *pd++;
                        }
                    }
                }
            }

            bmp.UnlockBits(bd);
        }

        /// <summary>
        /// Gets altitude data for an 8x8 block
        /// </summary>
        private sbyte[] GetAltitudeBlock(int x, int y, bool drawStatics)
        {
            var altitudeData = new sbyte[64];
            TileMatrix matrix = Tiles;

            if (x < 0 || y < 0 || x >= matrix.BlockWidth || y >= matrix.BlockHeight)
            {
                return altitudeData;
            }

            bool diff = DiffOn;
            Tile[] tiles = _tiles.GetLandBlock(x, y, diff);

            unsafe
            {
                fixed (int* pHeight = Client.TileData.HeightTable)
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
                                    HuedTile[][][] statics = _tiles.GetStaticBlock(x, y, diff);
                                    HuedTile[] curStatics = statics[p][k];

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

                                    StaticTile[] pending = _tiles.GetPendingStatics(x, y);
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