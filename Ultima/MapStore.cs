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
using System.IO;

namespace Ultima
{
    /// <summary>
    /// The facets of one <see cref="UltimaClient"/> with its Use Map Diff setting. Facets are bound to
    /// the store: they read its map, statics and diff files, art, tile data, hues and radar colors.
    /// No file is opened until a facet's <see cref="Map.Tiles"/> reads a block.
    /// </summary>
    public sealed class MapStore : IMapStore, IDisposable
    {
        private readonly Func<IArtStore> _art;
        private readonly Func<ITileDataStore> _tileData;
        private readonly Func<IHueStore> _hues;
        private readonly Func<IRadarColorStore> _radarColors;
        private bool _useDiff;
        private bool _disposed;

        /// <summary>
        /// The six facets of the map files in <paramref name="files"/>. Art, tile data, hues and radar
        /// colors are asked for only when a facet reads or draws blocks.
        /// </summary>
        public MapStore(ClientFiles files, Func<IArtStore> art, Func<ITileDataStore> tileData, Func<IHueStore> hues,
            Func<IRadarColorStore> radarColors)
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
        /// Copies this client's map{mapIndex}.mul into <paramref name="path"/>, block by block, setting
        /// land ids outside 0..0x3FFF to 0 and filling blocks the source does not hold with zeroes.
        /// Does nothing when the client has no map{mapIndex}.mul.
        /// </summary>
        public void RewriteMap(string path, int mapIndex, int width, int height)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            string mapPath = Files.GetFilePath($"map{mapIndex}.mul");
            if (mapPath == null)
            {
                return;
            }

            using (var mapStream = new FileStream(mapPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var mapReader = new BinaryReader(mapStream))
            {
                int blockX = width >> 3;
                int blockY = height >> 3;

                string mulPath = Path.Combine(path, $"map{mapIndex}.mul");

                using (var fileStream = new FileStream(mulPath, FileMode.Create, FileAccess.Write, FileShare.Write))
                {
                    var memoryStream = new MemoryStream();
                    using (var binaryWriter = new BinaryWriter(memoryStream))
                    {
                        for (int x = 0; x < blockX; ++x)
                        {
                            for (int y = 0; y < blockY; ++y)
                            {
                                try
                                {
                                    mapReader.BaseStream.Seek(((x * blockY) + y) * 196, SeekOrigin.Begin);
                                    int header = mapReader.ReadInt32();
                                    binaryWriter.Write(header);
                                    for (int i = 0; i < 64; ++i)
                                    {
                                        short tileId = mapReader.ReadInt16();
                                        sbyte z = mapReader.ReadSByte();

                                        if (tileId is < 0 or >= 0x4000)
                                        {
                                            tileId = 0;
                                        }

                                        binaryWriter.Write(tileId);
                                        binaryWriter.Write(z);
                                    }
                                }
                                catch // fill rest
                                {
                                    binaryWriter.BaseStream.Seek(((x * blockY) + y) * 196, SeekOrigin.Begin);
                                    for (; x < blockX; ++x)
                                    {
                                        for (; y < blockY; ++y)
                                        {
                                            binaryWriter.Write(0);
                                            for (int i = 0; i < 64; ++i)
                                            {
                                                binaryWriter.Write((short)0);
                                                binaryWriter.Write((sbyte)0);
                                            }
                                        }

                                        y = 0;
                                    }
                                }
                            }
                        }

                        memoryStream.WriteTo(fileStream);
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
