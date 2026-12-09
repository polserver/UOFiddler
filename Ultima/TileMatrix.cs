using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Ultima.Helpers;
using Ultima.Uop;

namespace Ultima
{
    public sealed class TileMatrix : IDisposable
    {
        /// <summary>On disk size of one land block: a 4-byte header plus 64 three-byte tiles.</summary>
        public const int MapBlockSize = 196;

        /// <summary>Size of the per-block header the renderer ignores.</summary>
        public const int BlockHeaderSize = 4;

        private const int MapStreamBufferSize = 1 << 20;

        private readonly HuedTile[][][][][] _staticTiles;
        private readonly Tile[][][] _landTiles;
        private bool[][] _removedStaticBlock;
        private List<StaticTile>[][] _staticTilesToAdd;

        /// <summary>
        /// The client whose art and diff setting this matrix reads; null follows
        /// <see cref="UltimaClient.Default"/> at the time of use.
        /// </summary>
        private readonly UltimaClient _client;

        // Returned for blocks outside the grid and blocks without statics. Each matrix has its own, so
        // a caller writing into one cannot reach another matrix (they used to be swapped for fresh ones
        // whenever any matrix was constructed).
        private readonly Tile[] _invalidLandBlock = new Tile[64];
        private readonly HuedTile[][][] _emptyStaticBlock = CreateEmptyStaticBlock();

        // Scratch space of ReadStaticBlock, per matrix so two maps can be read on two threads.
        private HuedTileList[][] _lists;
        private byte[] _buffer;

        private bool _disposed;

        /// <summary>
        /// 64 empty land tiles, the value of a block outside the grid. A matrix returns its own copy.
        /// </summary>
        public static Tile[] InvalidLandBlock { get; } = new Tile[64];

        /// <summary>
        /// 8 x 8 empty cells, the value of a block without statics. A matrix returns its own copy.
        /// </summary>
        public static HuedTile[][][] EmptyStaticBlock { get; } = CreateEmptyStaticBlock();

        private FileStream _map;
        private FileStream _statics;
        private Entry3D[] _staticIndex;

        public bool StaticIndexInit { get; set; }

        public TileMatrixPatch Patch { get; }

        public int BlockWidth { get; }

        public int BlockHeight { get; }

        public int Width { get; }

        public int Height { get; }

        private readonly string _mapPath;
        private readonly string _indexPath;
        private readonly string _staticsPath;

        internal Tile[] InvalidBlock => _invalidLandBlock;

        internal HuedTile[][][] EmptyBlock => _emptyStaticBlock;

        /// <summary>
        /// The client this matrix reads.
        /// </summary>
        internal UltimaClient Owner => _client ?? UltimaClient.Default;

        /// <summary>
        /// Closes the map and statics files. They are opened again by the next read.
        /// </summary>
        public void CloseStreams()
        {
            _map?.Close();
            _statics?.Close();
        }

        /// <summary>
        /// Closes the map and statics files for good: later reads throw <see cref="ObjectDisposedException"/>.
        /// </summary>
        public void Dispose()
        {
            _disposed = true;
            CloseStreams();
        }

        private static HuedTile[][][] CreateEmptyStaticBlock()
        {
            var block = new HuedTile[8][][];

            for (int i = 0; i < 8; ++i)
            {
                block[i] = new HuedTile[8][];

                for (int j = 0; j < 8; ++j)
                {
                    block[i][j] = Array.Empty<HuedTile>();
                }
            }

            return block;
        }

        public bool AllFilesExist()
        {
            return _mapPath != null && _indexPath != null && _staticsPath != null;
        }

        public TileMatrix(int fileIndex, int mapId, int width, int height, string path)
            : this(null, fileIndex, mapId, width, height, path)
        {
        }

        /// <summary>
        /// A matrix whose files, art and diff setting come from <paramref name="client"/>; null follows
        /// <see cref="UltimaClient.Default"/> (paths are resolved here, the rest at the time of use).
        /// A non-null <paramref name="path"/> reads the map and statics files from that folder instead.
        /// </summary>
        public TileMatrix(UltimaClient client, int fileIndex, int mapId, int width, int height, string path)
        {
            _client = client;
            ClientFiles files = path == null ? Owner.Files : null;

            Width = width;
            Height = height;
            BlockWidth = width >> 3;
            BlockHeight = height >> 3;

            if (path == null)
            {
                _mapPath = files.GetFilePath($"map{fileIndex}.mul");
                if (string.IsNullOrEmpty(_mapPath) || !File.Exists(_mapPath))
                {
                    _mapPath = files.GetFilePath($"map{fileIndex}LegacyMUL.uop");
                }

                if (_mapPath?.EndsWith(".uop") == true)
                {
                    IsUOPFormat = true;
                }
            }
            else
            {
                _mapPath = Path.Combine(path, $"map{fileIndex}.mul");
                if (!File.Exists(_mapPath))
                {
                    _mapPath = Path.Combine(path, $"map{fileIndex}LegacyMUL.uop");
                }

                if (!File.Exists(_mapPath))
                {
                    _mapPath = null;
                }
                else if (_mapPath?.EndsWith(".uop") == true)
                {
                    IsUOPFormat = true;
                }
            }

            if (path == null)
            {
                _indexPath = files.GetFilePath($"staidx{fileIndex}.mul");
            }
            else
            {
                _indexPath = Path.Combine(path, $"staidx{fileIndex}.mul");
                if (!File.Exists(_indexPath))
                {
                    _indexPath = null;
                }
            }

            if (path == null)
            {
                _staticsPath = files.GetFilePath($"statics{fileIndex}.mul");
            }
            else
            {
                _staticsPath = Path.Combine(path, $"statics{fileIndex}.mul");
                if (!File.Exists(_staticsPath))
                {
                    _staticsPath = null;
                }
            }

            // The invalid land block holds 64 tiles, not 196 - 196 is the on-disk byte size of a block
            // (4-byte header plus 64 three-byte tiles), which is a different thing. A caller that
            // enumerates the block rather than indexing 0..63 used to get 196 tiles back and write a
            // malformed block.
            _landTiles = new Tile[BlockWidth][][];
            _staticTiles = new HuedTile[BlockWidth][][][][];

            Patch = new TileMatrixPatch(this, mapId, path, files);
        }

        // TODO: unused?
        //public void SetStaticBlock(int x, int y, HuedTile[][][] value)
        //{
        //    if (x < 0 || y < 0 || x >= BlockWidth || y >= BlockHeight)
        //    {
        //        return;
        //    }

        //    if (_staticTiles[x] == null)
        //    {
        //        _staticTiles[x] = new HuedTile[BlockHeight][][][];
        //    }

        //    _staticTiles[x][y] = value;
        //}

        public HuedTile[][][] GetStaticBlock(int x, int y, bool patch = true)
        {
            if (x < 0 || y < 0 || x >= BlockWidth || y >= BlockHeight)
            {
                return _emptyStaticBlock;
            }

            if (_staticTiles[x] == null)
            {
                _staticTiles[x] = new HuedTile[BlockHeight][][][];
            }

            HuedTile[][][] tiles = _staticTiles[x][y] ?? (_staticTiles[x][y] = ReadStaticBlock(x, y));

            if (patch && Patch.StaticBlocksCount > 0 && UseDiff && Patch.StaticBlocks[x]?[y] != null)
            {
                tiles = Patch.StaticBlocks[x][y];
            }

            return tiles;
        }

        public HuedTile[] GetStaticTiles(int x, int y, bool patch)
        {
            return GetStaticBlock(x >> 3, y >> 3, patch)[x & 0x7][y & 0x7];
        }

        public HuedTile[] GetStaticTiles(int x, int y)
        {
            return GetStaticBlock(x >> 3, y >> 3)[x & 0x7][y & 0x7];
        }

        public void SetLandBlock(int x, int y, Tile[] value)
        {
            if (x < 0 || y < 0 || x >= BlockWidth || y >= BlockHeight)
            {
                return;
            }

            if (_landTiles[x] == null)
            {
                _landTiles[x] = new Tile[BlockHeight][];
            }

            _landTiles[x][y] = value;
        }

        public Tile[] GetLandBlock(int x, int y, bool patch = true)
        {
            if (x < 0 || y < 0 || x >= BlockWidth || y >= BlockHeight)
            {
                return _invalidLandBlock;
            }

            if (_landTiles[x] == null)
            {
                _landTiles[x] = new Tile[BlockHeight][];
            }

            Tile[] tiles = _landTiles[x][y] ?? (_landTiles[x][y] = ReadLandBlock(x, y));

            if (patch && Patch.LandBlocksCount > 0 && UseDiff && Patch.LandBlocks[x]?[y] != null)
            {
                tiles = Patch.LandBlocks[x][y];
            }

            return tiles;
        }
        public Tile GetLandTile(int x, int y, bool patch)
        {
            return GetLandBlock(x >> 3, y >> 3, patch)[((y & 0x7) << 3) + (x & 0x7)];
        }

        public Tile GetLandTile(int x, int y)
        {
            return GetLandBlock(x >> 3, y >> 3)[((y & 0x7) << 3) + (x & 0x7)];
        }

        private void InitStatics()
        {
            _staticIndex = new Entry3D[BlockHeight * BlockWidth];
            if (_indexPath == null)
            {
                return;
            }

            using (var index = new FileStream(_indexPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                _statics = new FileStream(_staticsPath, FileMode.Open, FileAccess.Read, FileShare.Read);

                int readLen = (int)Math.Min(index.Length, (long)BlockHeight * BlockWidth * 12);
                index.ReadExactly(MemoryMarshal.AsBytes(_staticIndex.AsSpan()).Slice(0, readLen));

                // index.Length is bytes and the loop counts blocks, so the divisor matters: without it a short
                // staidx leaves its tail blocks as zeroes instead of the -1 sentinel.
                for (var i = (int)Math.Min(index.Length / 12, BlockHeight * BlockWidth); i < BlockHeight * BlockWidth; ++i)
                {
                    _staticIndex[i].Lookup = -1;
                    _staticIndex[i].Length = -1;
                    _staticIndex[i].Extra = -1;
                }

                StaticIndexInit = true;
            }
        }

        /// <summary>
        /// The client's Use Map Diff setting (<see cref="MapStore.UseDiff"/>).
        /// </summary>
        private bool UseDiff => Owner.Maps.UseDiff;

        private unsafe HuedTile[][][] ReadStaticBlock(int x, int y)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (!StaticIndexInit)
            {
                InitStatics();
            }

            if (_statics?.CanRead != true || !_statics.CanSeek)
            {
                _statics = _staticsPath == null
                    ? null
                    : new FileStream(_staticsPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            }

            if (_statics == null)
            {
                return _emptyStaticBlock;
            }

            int lookup = _staticIndex[(x * BlockHeight) + y].Lookup;
            int length = _staticIndex[(x * BlockHeight) + y].Length;

            if (lookup < 0 || length <= 0)
            {
                return _emptyStaticBlock;
            }

            int count = length / 7;

            _statics.Seek(lookup, SeekOrigin.Begin);

            if (_buffer == null || _buffer.Length < length)
            {
                _buffer = new byte[length];
            }

            _statics.ReadExactly(_buffer, 0, length);

            if (_lists == null)
            {
                _lists = new HuedTileList[8][];

                for (int i = 0; i < 8; ++i)
                {
                    _lists[i] = new HuedTileList[8];

                    for (int j = 0; j < 8; ++j)
                    {
                        _lists[i][j] = new HuedTileList();
                    }
                }
            }

            HuedTileList[][] lists = _lists;
            IArtStore art = Owner.Art;

            ReadOnlySpan<StaticTile> staticTiles = MemoryMarshal.Cast<byte, StaticTile>(
                _buffer.AsSpan(0, count * sizeof(StaticTile)));

            for (int i = 0; i < count; ++i)
            {
                StaticTile cur = staticTiles[i];
                lists[cur.X & 0x7][cur.Y & 0x7].Add(art.GetLegalItemId(cur.Id), cur.Hue, cur.Z);
            }

            var tiles = new HuedTile[8][][];

            for (int i = 0; i < 8; ++i)
            {
                tiles[i] = new HuedTile[8][];

                for (int j = 0; j < 8; ++j)
                {
                    tiles[i][j] = lists[i][j].ToArray();
                }
            }

            return tiles;
        }

        /*
         * UOP map files support code, written by Wyatt (c) www.ruosi.org
         * The container walk now lives in Ultima.Uop.MapUopReader so the map writer and size
         * detection can use it without building a TileMatrix.
         */
        public bool IsUOPFormat { get; set; }
        public bool IsUOPAlreadyRead { get; set; }

        private MapUopEntry[] UOPFiles { get; set; }
        private long UOPLength { get { return _map.Length; } }

        private void ReadUOPFiles(string pattern)
        {
            UOPFiles = MapUopReader.ReadEntryTable(_map, pattern);

            _uopFullChunk = 0;
            foreach (MapUopEntry t in UOPFiles)
            {
                _uopFullChunk = Math.Max(_uopFullChunk, t.Length);
            }
        }

        private long _uopFullChunk;

        private long CalculateOffsetFromUOP(long offset)
        {
            long pos = 0;

            // An absent chunk still covers its blocks: give it the size of a full chunk so the blocks
            // after it keep their place, and read the ones inside it as empty.
            foreach (MapUopEntry t in UOPFiles)
            {
                long currentPosition = pos + (t.IsPresent ? t.Length : _uopFullChunk);

                if (offset < currentPosition)
                {
                    return t.IsPresent ? t.Offset + (offset - pos) : UOPLength;
                }

                pos = currentPosition;
            }

            return UOPLength;
        }

        /// <summary>
        /// Reads one land block as it sits on disk: the 4-byte block header followed by 64
        /// three-byte tiles. Copying through this rather than through <see cref="GetLandBlock"/>
        /// keeps the header, which the renderer ignores but which real files do carry - a shard map
        /// may hold the same constant in every block, a shipped one the block index.
        /// </summary>
        public void ReadLandBlockBytes(int x, int y, Span<byte> destination)
        {
            if (destination.Length != MapBlockSize)
            {
                throw new ArgumentException($"A land block is {MapBlockSize} bytes.", nameof(destination));
            }

            destination.Clear();

            if (x < 0 || y < 0 || x >= BlockWidth || y >= BlockHeight)
            {
                return;
            }

            EnsureMapStream();

            if (_map == null)
            {
                return;
            }

            long offset = ((x * BlockHeight) + y) * (long)MapBlockSize;

            if (IsUOPFormat)
            {
                offset = CalculateOffsetFromUOP(offset);
            }

            if (offset < 0 || offset + destination.Length > _map.Length)
            {
                return;
            }

            _map.Seek(offset, SeekOrigin.Begin);
            _map.ReadExactly(destination);
        }

        private void EnsureMapStream()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (_map?.CanRead == true && _map.CanSeek)
            {
                return;
            }

            // Land blocks are 196 bytes and are normally walked in index order, so the default
            // 4 KB buffer means one physical read per twenty blocks. A megabyte turns a full-facet
            // pass from hundreds of thousands of reads into a few hundred.
            _map = _mapPath == null
                ? null
                : new FileStream(_mapPath, FileMode.Open, FileAccess.Read, FileShare.Read, MapStreamBufferSize);

            if (!IsUOPFormat || _mapPath == null || IsUOPAlreadyRead)
            {
                return;
            }

            ReadUOPFiles(MapUopReader.PatternFromPath(_mapPath));
            IsUOPAlreadyRead = true;
        }

        private Tile[] ReadLandBlock(int x, int y)
        {
            EnsureMapStream();

            var tiles = new Tile[64];
            if (_map == null)
            {
                return tiles;
            }

            long offset = (((x * BlockHeight) + y) * (long)MapBlockSize) + BlockHeaderSize;

            if (IsUOPFormat)
            {
                offset = CalculateOffsetFromUOP(offset);
            }

            Span<byte> destination = MemoryMarshal.AsBytes(tiles.AsSpan());

            // The configured map size can cover more blocks than the file actually holds - a client
            // whose map0 is the pre-T2A 6144 wide one read as the modern 7168 grid, say - and the
            // tail blocks are then simply absent. Reading them as empty is what the statics index
            // already does with a short staidx, and it beats throwing at whoever asked to draw them.
            if (offset < 0 || offset + destination.Length > _map.Length)
            {
                return tiles;
            }

            _map.Seek(offset, SeekOrigin.Begin);

            _map.ReadExactly(destination);

            return tiles;
        }

        public void RemoveStaticBlock(int blockX, int blockY)
        {
            if (_removedStaticBlock == null)
            {
                _removedStaticBlock = new bool[BlockWidth][];
            }

            if (_removedStaticBlock[blockX] == null)
            {
                _removedStaticBlock[blockX] = new bool[BlockHeight];
            }

            _removedStaticBlock[blockX][blockY] = true;

            if (_staticTiles[blockX] == null)
            {
                _staticTiles[blockX] = new HuedTile[BlockHeight][][][];
            }

            _staticTiles[blockX][blockY] = _emptyStaticBlock;
        }

        public bool IsStaticBlockRemoved(int blockX, int blockY)
        {
            if (_removedStaticBlock?[blockX] == null)
            {
                return false;
            }

            return _removedStaticBlock[blockX][blockY];
        }

        public bool PendingStatic(int blockX, int blockY)
        {
            if (_staticTilesToAdd?[blockY] == null)
            {
                return false;
            }

            if (_staticTilesToAdd[blockY][blockX] == null)
            {
                return false;
            }

            return true;
        }

        public void AddPendingStatic(int blockX, int blockY, StaticTile toAdd)
        {
            if (_staticTilesToAdd == null)
            {
                _staticTilesToAdd = new List<StaticTile>[BlockHeight][];
            }

            if (_staticTilesToAdd[blockY] == null)
            {
                _staticTilesToAdd[blockY] = new List<StaticTile>[BlockWidth];
            }

            if (_staticTilesToAdd[blockY][blockX] == null)
            {
                _staticTilesToAdd[blockY][blockX] = new List<StaticTile>();
            }

            _staticTilesToAdd[blockY][blockX].Add(toAdd);
        }

        public StaticTile[] GetPendingStatics(int blockX, int blockY)
        {
            if (_staticTilesToAdd?[blockY] == null)
            {
                return null;
            }

            if (_staticTilesToAdd[blockY][blockX] == null)
            {
                return null;
            }

            return _staticTilesToAdd[blockY][blockX].ToArray();
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct StaticTile
    {
        public ushort Id;
        public byte X;
        public byte Y;
        public sbyte Z;
        public short Hue;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct HuedTile
    {
        public ushort Id { get; set; }

        public int Hue { get; set; }

        public sbyte Z { get; set; }

        public HuedTile(ushort id, short hue, sbyte z)
        {
            Id = id;
            Hue = hue;
            Z = z;
        }
    }

    public struct MTile : IComparable
    {
        public ushort Id { get; internal set; }
        public sbyte Z { get; set; }

        public sbyte Flag { get; set; }

        public int Unk1 { get; set; }

        public int Solver { get; set; }

        public MTile(ushort id, sbyte z)
        {
            Id = Art.GetLegalItemId(id);
            Z = z;
            Flag = 1;
            Solver = 0;
            Unk1 = 0;
        }

        public MTile(ushort id, sbyte z, sbyte flag)
        {
            Id = Art.GetLegalItemId(id);
            Z = z;
            Flag = flag;
            Solver = 0;
            Unk1 = 0;
        }

        public MTile(ushort id, sbyte z, sbyte flag, int unk1)
        {
            Id = Art.GetLegalItemId(id);
            Z = z;
            Flag = flag;
            Solver = 0;
            Unk1 = unk1;
        }

        /// <summary>
        /// A tile whose id is made legal by <paramref name="art"/> instead of the default client's art.
        /// </summary>
        internal MTile(IArtStore art, ushort id, sbyte z, sbyte flag, int unk1)
        {
            Id = art.GetLegalItemId(id);
            Z = z;
            Flag = flag;
            Solver = 0;
            Unk1 = unk1;
        }

        public void Set(ushort id, sbyte z)
        {
            Id = Art.GetLegalItemId(id);
            Z = z;
        }

        public void Set(ushort id, sbyte z, sbyte flag)
        {
            Id = Art.GetLegalItemId(id);
            Z = z;
            Flag = flag;
        }

        public void Set(ushort id, sbyte z, sbyte flag, int unk1)
        {
            Id = Art.GetLegalItemId(id);
            Z = z;
            Flag = flag;
            Unk1 = unk1;
        }

        public int CompareTo(object x)
        {
            if (x == null)
            {
                return 1;
            }

            if (!(x is MTile))
            {
                throw new ArgumentNullException();
            }

            return Compare(this, (MTile)x, UltimaClient.Default.TileData);
        }

        /// <summary>
        /// Orders two tiles the way the client draws them, reading item heights and flags from
        /// <paramref name="tileData"/>.
        /// </summary>
        internal static int Compare(MTile ours, MTile theirs, ITileDataStore tileData)
        {
            ItemData ourData = tileData.ItemTable[ours.Id];
            ItemData theirData = tileData.ItemTable[theirs.Id];

            int ourThreshold = 0;
            if (ourData.Height > 0)
            {
                ++ourThreshold;
            }

            if (!ourData.Background)
            {
                ++ourThreshold;
            }

            int ourZ = ours.Z;
            int theirThreshold = 0;
            if (theirData.Height > 0)
            {
                ++theirThreshold;
            }

            if (!theirData.Background)
            {
                ++theirThreshold;
            }

            int theirZ = theirs.Z;

            ourZ += ourThreshold;
            theirZ += theirThreshold;
            int res = ourZ - theirZ;
            if (res == 0)
            {
                res = ourThreshold - theirThreshold;
            }

            if (res == 0)
            {
                res = ours.Solver - theirs.Solver;
            }

            return res;
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct Tile : IComparable
    {
        public ushort Id { get; internal set; }

        public sbyte Z { get; set; }

        public Tile(ushort id, sbyte z)
        {
            Id = id;
            Z = z;
        }

        public void Set(ushort id, sbyte z)
        {
            Id = id;
            Z = z;
        }

        public int CompareTo(object x)
        {
            if (x == null)
            {
                return 1;
            }

            if (!(x is Tile))
            {
                throw new ArgumentNullException();
            }

            var a = (Tile)x;

            if (Z > a.Z)
            {
                return 1;
            }

            if (a.Z > Z)
            {
                return -1;
            }

            ItemData ourData = TileData.ItemTable[Id];
            ItemData theirData = TileData.ItemTable[a.Id];

            if (ourData.Height > theirData.Height)
            {
                return 1;
            }

            if (theirData.Height > ourData.Height)
            {
                return -1;
            }

            if (ourData.Background && !theirData.Background)
            {
                return -1;
            }

            if (theirData.Background && !ourData.Background)
            {
                return 1;
            }

            return 0;
        }
    }
}