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
using System.Buffers.Binary;
using System.IO;
using Ultima.Art;
using Ultima.Hues;
using Ultima.TileData;

namespace Ultima.Maps
{
    /// <summary>
    /// The facets of one <see cref="UltimaClient"/> with its Use Map Diff setting. Facets are bound to
    /// the store: they read its map, statics and diff files, art, tile data, hues and radar colors.
    /// No file is opened until a facet's <see cref="Map.Tiles"/> reads a block.
    /// </summary>
    public sealed class MapStore : IMapStore, IDisposable
    {
        // A map block on disk: a 4-byte header and 64 three-byte tiles.
        private const int _mapBlockSize = 196;

        private readonly Func<IArtStore> _art;
        private readonly Func<ITileDataStore> _tileData;
        private readonly Func<IHueStore> _hues;
        private readonly Func<IRadarColorStore> _radarColors;
        private bool _useDiff;
        private bool _disposed;

        /// <summary>
        /// The six facets of the map files in <paramref name="files"/>. Art, tile data, hues and radar
        /// colors are asked for only when a facet reads or draws blocks. <paramref name="options"/> gives
        /// <see cref="ClientOptions.CacheCapacityMapBlocks"/>; null uses the defaults.
        /// </summary>
        public MapStore(ClientFiles files, Func<IArtStore> art, Func<ITileDataStore> tileData, Func<IHueStore> hues,
            Func<IRadarColorStore> radarColors, ClientOptions options = null)
        {
            ArgumentNullException.ThrowIfNull(files);
            ArgumentNullException.ThrowIfNull(art);
            ArgumentNullException.ThrowIfNull(tileData);
            ArgumentNullException.ThrowIfNull(hues);
            ArgumentNullException.ThrowIfNull(radarColors);

            Files = files;
            _art = art;
            _tileData = tileData;
            _hues = hues;
            _radarColors = radarColors;
            MapBlockCacheCapacity = Math.Max(0, (options ?? new ClientOptions()).CacheCapacityMapBlocks);

            Felucca = new Map(this, 0, 0, 6144, 4096);
            Trammel = new Map(this, 0, 1, 6144, 4096);
            Ilshenar = new Map(this, 2, 2, 2304, 1600);
            Malas = new Map(this, 3, 3, 2560, 2048);
            Tokuno = new Map(this, 4, 4, 1448, 1448);
            TerMur = new Map(this, 5, 5, 1280, 4096);
        }

        /// <summary>
        /// The client files the facets read, unless a facet was made from a folder.
        /// </summary>
        internal ClientFiles Files { get; }

        /// <summary>
        /// How many decoded land blocks, and how many decoded static blocks, each facet's
        /// <see cref="TileMatrix"/> keeps (<see cref="ClientOptions.CacheCapacityMapBlocks"/>).
        /// </summary>
        internal int MapBlockCacheCapacity { get; }

        internal IArtStore Art => _art();

        internal ITileDataStore TileData => _tileData();

        internal IHueStore Hues => _hues();

        internal IRadarColorStore RadarColors => _radarColors();

        /// <summary>
        /// Facet 0. Replaceable, like <see cref="Trammel"/>: the app widens both to 7168 for the
        /// post-ML map size.
        /// </summary>
        public Map Felucca { get; set; }

        /// <summary>
        /// Facet 1, which reads map0 when the client has no map1 (see <see cref="CheckForNewMapSize"/>).
        /// </summary>
        public Map Trammel { get; set; }

        public Map Ilshenar { get; }

        public Map Malas { get; }

        public Map Tokuno { get; }

        public Map TerMur { get; }

        /// <summary>
        /// A facet read from a folder of the caller's choosing (the Compare plugin's second map).
        /// </summary>
        public Map Custom { get; set; }

        /// <summary>
        /// A facet of this client's map{fileIndex}, statics and diff files with a size of the caller's
        /// choosing. The caller owns it: it is not reloaded or disposed with the store unless it is
        /// assigned to one of the replaceable facets.
        /// </summary>
        public Map CreateMap(int fileIndex, int mapId, int width, int height)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            return new Map(this, null, fileIndex, mapId, width, height);
        }

        /// <summary>
        /// A facet read from the files in <paramref name="path"/>, drawn with this client's art, tile
        /// data, hues and radar colors. The caller owns it, as with <see cref="CreateMap(int, int, int, int)"/>.
        /// </summary>
        public Map CreateMap(string path, int fileIndex, int mapId, int width, int height)
        {
            ArgumentNullException.ThrowIfNull(path);
            ObjectDisposedException.ThrowIf(_disposed, this);

            return new Map(this, path, fileIndex, mapId, width, height);
        }

        /// <summary>
        /// Altitude-shading settings of every facet of this client. They survive <see cref="Reload"/>.
        /// </summary>
        public MapShadingOptions Shading { get; } = new MapShadingOptions();

        /// <summary>
        /// Whether mapdif/stadif patches are applied when blocks are read. Setting it reloads the facets.
        /// </summary>
        public bool UseDiff
        {
            get => _useDiff;
            set
            {
                _useDiff = value;
                Reload();
            }
        }

        /// <summary>
        /// Sets <see cref="UseDiff"/> without reloading, for profile loading before any facet was read.
        /// </summary>
        public void StartUpSetDiff(bool value)
        {
            _useDiff = value;
        }

        /// <summary>
        /// Closes the files of the six facets and drops their blocks and rendered caches. The next read
        /// opens the files again. <see cref="Custom"/> is left alone.
        /// </summary>
        public void Reload()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            foreach (Map map in Facets())
            {
                map.Unload();
            }
        }

        /// <summary>
        /// Points <see cref="Trammel"/> at map1 when the client has one and at map0 otherwise, keeping
        /// its width. The replaced facet is left open: a caller may still be drawing it.
        /// </summary>
        public void CheckForNewMapSize()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            int fileIndex = Files.GetFilePath("map1.mul") != null
                || Files.GetFilePath("map1legacymul.uop") != null
                ? 1
                : 0;

            Trammel = new Map(this, fileIndex, 1, Trammel.Width == 7168 ? 7168 : 6144, 4096);
        }

        /// <summary>
        /// Writes this client's map{mapIndex}.mul, or the map{mapIndex}LegacyMUL.uop it holds instead, as
        /// map{mapIndex}.mul into <paramref name="path"/>, block by block, setting land ids outside 0..0x3FFF to 0
        /// and filling blocks the source does not hold with zeroes.
        /// </summary>
        /// <exception cref="FileNotFoundException">The client has neither file.</exception>
        public void RewriteMap(string path, int mapIndex, int width, int height)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (Files.GetFilePath($"map{mapIndex}.mul") == null && Files.GetFilePath($"map{mapIndex}LegacyMUL.uop") == null)
            {
                throw new FileNotFoundException($"The client has no map{mapIndex}.mul or map{mapIndex}LegacyMUL.uop.");
            }

            // A matrix of its own at the given size: block offsets follow it, and a UOP map's chunks are resolved.
            using (TileMatrix source = new TileMatrix(this, mapIndex, mapIndex, width, height, null))
            {
                int blockX = Math.Max(width >> 3, 0);
                int blockY = Math.Max(height >> 3, 0);

                string mulPath = Path.Combine(path, $"map{mapIndex}.mul");

                using (FileStream fileStream = new FileStream(mulPath, FileMode.Create, FileAccess.Write, FileShare.Write))
                {
                    // Blocks are written a column at a time; a block the source does not hold reads as zeroes.
                    byte[] column = new byte[blockY * _mapBlockSize];

                    for (int x = 0; x < blockX; ++x)
                    {
                        for (int y = 0; y < blockY; ++y)
                        {
                            Span<byte> block = column.AsSpan(y * _mapBlockSize, _mapBlockSize);
                            source.ReadLandBlockBytes(x, y, block);

                            for (int i = 0; i < 64; ++i)
                            {
                                Span<byte> tile = block.Slice(4 + (i * 3), 2);
                                short tileId = BinaryPrimitives.ReadInt16LittleEndian(tile);

                                if (tileId is < 0 or >= 0x4000)
                                {
                                    tile.Clear();
                                }
                            }
                        }

                        fileStream.Write(column);
                    }
                }
            }
        }

        private Map[] Facets()
        {
            return new[] { Felucca, Trammel, Ilshenar, Malas, Tokuno, TerMur };
        }

        /// <summary>
        /// Closes the files of every facet, <see cref="Custom"/> included, for good.
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            foreach (Map map in Facets())
            {
                map?.Dispose();
            }

            Custom?.Dispose();
        }
    }
}
