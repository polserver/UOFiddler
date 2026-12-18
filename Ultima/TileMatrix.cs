using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Ultima.Uop;

namespace Ultima
{
    public sealed class TileMatrix : IDisposable
    {
        /// <summary>On disk size of one land block: a 4-byte header plus 64 three-byte tiles.</summary>
        public const int MapBlockSize = 196;

        /// <summary>Size of the per-block header the renderer ignores.</summary>
        public const int BlockHeaderSize = 4;

        private readonly HuedTile[][][][][] _staticTiles;
        private readonly Tile[][][] _landTiles;
        private bool[][] _removedStaticBlock;
        private bool[][] _editedLandBlock;
        private List<StaticTile>[][] _staticTilesToAdd;

        // The blocks decoded into _landTiles / _staticTiles, oldest first. Only these are ever dropped
        // from the arrays: edits and removals are not recorded, and a slot is cleared only while it still
        // holds the recorded block. Null until the first block is kept.
        private readonly int _blockCacheCapacity;
        private DecodedBlockRing<Tile[]> _decodedLand;
        private DecodedBlockRing<HuedTile[][][]> _decodedStatics;

        /// <summary>
        /// The map store whose files, art and diff setting this matrix reads.
        /// </summary>
        private readonly MapStore _maps;

        // Returned for blocks outside the grid and blocks without statics. Each matrix has its own, so
        // a caller writing into one cannot reach another matrix (they used to be swapped for fresh ones
        // whenever any matrix was constructed).
        private readonly Tile[] _invalidLandBlock = new Tile[64];
        private readonly HuedTile[][][] _emptyStaticBlock = CreateEmptyStaticBlock();

        private bool _disposed;

        // Guards the mapped files (no span over them leaves the lock), the scratch lists and the lazily
        // filled block arrays, so a background renderer and the UI thread can read the same matrix at once.
        private readonly object _sync = new object();

        /// <summary>
        /// 64 empty land tiles, the value of a block outside the grid. A matrix returns its own copy.
        /// </summary>
        public static Tile[] InvalidLandBlock { get; } = new Tile[64];

        /// <summary>
        /// 8 x 8 empty cells, the value of a block without statics. A matrix returns its own copy.
        /// </summary>
        public static HuedTile[][][] EmptyStaticBlock { get; } = CreateEmptyStaticBlock();

        private MappedFile _map;
        private MappedFile _statics;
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
        /// The map store this matrix reads.
        /// </summary>
        internal MapStore Owner => _maps;

        /// <summary>
        /// Closes the map and statics files. They are opened again by the next read.
        /// </summary>
        public void CloseStreams()
        {
            lock (_sync)
            {
                CloseFiles();
            }
        }

        /// <summary>
        /// Closes the map and statics files for good: later reads throw <see cref="ObjectDisposedException"/>.
        /// </summary>
        public void Dispose()
        {
            lock (_sync)
            {
                _disposed = true;
                CloseFiles();
            }
        }

        private void CloseFiles()
        {
            _map?.Dispose();
            _map = null;
            _statics?.Dispose();
            _statics = null;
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

        /// <summary>
        /// A matrix whose files, art and diff setting come from <paramref name="client"/>.
        /// A non-null <paramref name="path"/> reads the map and statics files from that folder instead.
        /// </summary>
        public TileMatrix(UltimaClient client, int fileIndex, int mapId, int width, int height, string path)
            : this(MapsOf(client), fileIndex, mapId, width, height, path)
        {
        }

        /// <summary>
        /// A matrix whose files, art and diff setting come from <paramref name="maps"/>.
        /// A non-null <paramref name="path"/> reads the map and statics files from that folder instead.
        /// </summary>
        internal TileMatrix(MapStore maps, int fileIndex, int mapId, int width, int height, string path)
        {
            ArgumentNullException.ThrowIfNull(maps);

            _maps = maps;
            _blockCacheCapacity = maps.MapBlockCacheCapacity;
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

        /// <summary>
        /// The static block (<paramref name="x"/>, <paramref name="y"/>), kept in the matrix's bounded
        /// block cache (see <see cref="GetStaticBlock(int, int, bool, bool)"/>).
        /// </summary>
        public HuedTile[][][] GetStaticBlock(int x, int y, bool patch = true)
        {
            return GetStaticBlock(x, y, patch, true);
        }

        /// <param name="x">Block x</param>
        /// <param name="y">Block y</param>
        /// <param name="patch">Apply the diff files</param>
        /// <param name="keepInCache">
        /// True keeps a decoded block in a bounded cache of the last
        /// <see cref="ClientOptions.CacheCapacityMapBlocks"/> decoded static blocks; an older one is
        /// dropped and decoded again, as a new array, on its next read. False reads a block that is not
        /// cached without caching it, for a caller that keeps its own result (the map renderer). Either
        /// way a cached block - removed, or read before and not dropped yet - is returned as it is held,
        /// so treat the result as read-only.
        /// </param>
        public HuedTile[][][] GetStaticBlock(int x, int y, bool patch, bool keepInCache)
        {
            if (x < 0 || y < 0 || x >= BlockWidth || y >= BlockHeight)
            {
                return _emptyStaticBlock;
            }

            HuedTile[][][] tiles;
            lock (_sync)
            {
                tiles = _staticTiles[x]?[y];

                if (tiles == null)
                {
                    tiles = DecodeStaticBlock(x, y);

                    if (keepInCache)
                    {
                        KeepStaticBlock(x, y, tiles);
                    }
                }
            }

            return PatchedStaticBlock(x, y, patch) ?? tiles;
        }

        /// <summary>
        /// Stores a freshly decoded static block and records it, dropping the oldest recorded block
        /// when the cache is full. The shared empty block is stored without a record: it costs nothing.
        /// </summary>
        private void KeepStaticBlock(int x, int y, HuedTile[][][] tiles)
        {
            if (_blockCacheCapacity == 0)
            {
                return;
            }

            if (_staticTiles[x] == null)
            {
                _staticTiles[x] = new HuedTile[BlockHeight][][][];
            }

            _staticTiles[x][y] = tiles;

            if (ReferenceEquals(tiles, _emptyStaticBlock))
            {
                return;
            }

            _decodedStatics ??= new DecodedBlockRing<HuedTile[][][]>(_blockCacheCapacity);

            if (_decodedStatics.Add(x, y, tiles, out int oldX, out int oldY, out HuedTile[][][] old)
                && ReferenceEquals(_staticTiles[oldX][oldY], old)
                && _removedStaticBlock?[oldX]?[oldY] != true)
            {
                _staticTiles[oldX][oldY] = null;
            }
        }

        /// <summary>
        /// Stores a freshly decoded land block and records it, dropping the oldest recorded block when
        /// the cache is full. An edited block (<see cref="SetLandBlock"/>) is never dropped.
        /// </summary>
        private void KeepLandBlock(int x, int y, Tile[] tiles)
        {
            if (_blockCacheCapacity == 0)
            {
                return;
            }

            if (_landTiles[x] == null)
            {
                _landTiles[x] = new Tile[BlockHeight][];
            }

            _landTiles[x][y] = tiles;

            _decodedLand ??= new DecodedBlockRing<Tile[]>(_blockCacheCapacity);

            if (_decodedLand.Add(x, y, tiles, out int oldX, out int oldY, out Tile[] old)
                && ReferenceEquals(_landTiles[oldX][oldY], old)
                && _editedLandBlock?[oldX]?[oldY] != true)
            {
                _landTiles[oldX][oldY] = null;
            }
        }

        /// <summary>
        /// A fixed number of (block x, block y, decoded array) records, first in first out.
        /// </summary>
        private sealed class DecodedBlockRing<T>
            where T : class
        {
            private readonly int[] _x;
            private readonly int[] _y;
            private readonly T[] _blocks;
            private int _next;

            public DecodedBlockRing(int capacity)
            {
                _x = new int[capacity];
                _y = new int[capacity];
                _blocks = new T[capacity];
            }

            /// <summary>
            /// Records a block; true, with the dropped record, when the ring was full.
            /// </summary>
            public bool Add(int x, int y, T block, out int oldX, out int oldY, out T oldBlock)
            {
                oldX = _x[_next];
                oldY = _y[_next];
                oldBlock = _blocks[_next];

                _x[_next] = x;
                _y[_next] = y;
                _blocks[_next] = block;
                _next = (_next + 1) % _blocks.Length;

                return oldBlock != null;
            }
        }

        /// <summary>
        /// Reads a static block without caching it: the same cells as
        /// <see cref="GetStaticBlock(int, int, bool)"/>, for a caller that walks many blocks once (a
        /// whole-facet diff, say) and should not push other blocks out of the bounded block cache. A
        /// block that is cached anyway - removed, or read before and not dropped yet - is returned as it
        /// is, so treat the result as read-only.
        /// </summary>
        /// <param name="x">Block x</param>
        /// <param name="y">Block y</param>
        /// <param name="patch">Apply the diff files</param>
        /// <exception cref="EndOfStreamException">The block runs past the end of the statics file.</exception>
        public HuedTile[][][] ReadStaticBlock(int x, int y, bool patch)
        {
            return GetStaticBlock(x, y, patch, false);
        }

        /// <summary>
        /// Hands every static of block (<paramref name="x"/>, <paramref name="y"/>) to
        /// <paramref name="folder"/>, in the order of each cell's array in
        /// <see cref="GetStaticBlock(int, int, bool)"/>, without building those arrays or caching the
        /// block. A cached, removed or diff-patched block is walked as it is held; any other block
        /// straight from the statics file, with ids made legal as <see cref="DecodeStaticBlock"/> does.
        /// </summary>
        /// <exception cref="EndOfStreamException">The block runs past the end of the statics file.</exception>
        internal void FoldStatics<TFolder>(int x, int y, bool patch, ref TFolder folder)
            where TFolder : struct, IStaticFolder
        {
            if (x < 0 || y < 0 || x >= BlockWidth || y >= BlockHeight)
            {
                Fold(_emptyStaticBlock, ref folder);
                return;
            }

            lock (_sync)
            {
                // The file is read even for a patched block, as GetStaticBlock does: a block running
                // past the end throws either way.
                HuedTile[][][] tiles = _staticTiles[x]?[y];
                ReadOnlySpan<StaticTile> raw = default;

                if (tiles == null && !TryGetStaticSpan(x, y, out raw))
                {
                    tiles = _emptyStaticBlock;
                }

                tiles = PatchedStaticBlock(x, y, patch) ?? tiles;

                if (tiles != null)
                {
                    Fold(tiles, ref folder);
                    return;
                }

                IArtStore art = Owner.Art;

                foreach (StaticTile cur in raw)
                {
                    folder.Add(cur.X & 0x7, cur.Y & 0x7, art.GetLegalItemId(cur.Id), cur.Hue, cur.Z);
                }
            }
        }

        /// <summary>
        /// The cells of static block (<paramref name="x"/>, <paramref name="y"/>) whose statics differ from
        /// those of the same block of <paramref name="other"/>: bit (cellX &lt;&lt; 3 | cellY) is set where
        /// the two cells' arrays in <see cref="GetStaticBlock(int, int, bool)"/> differ in length or, at
        /// some position, in id, z or hue. Neither block is cached. Two blocks read straight from their
        /// files with the same records, and ids made legal by the same art, compare without building the
        /// arrays.
        /// </summary>
        /// <param name="x">Block x</param>
        /// <param name="y">Block y</param>
        /// <param name="patch">Apply this matrix's diff files</param>
        /// <param name="other">The matrix to compare with.</param>
        /// <param name="otherPatch">Apply <paramref name="other"/>'s diff files</param>
        /// <exception cref="EndOfStreamException">Either block runs past the end of its statics file.</exception>
        public ulong CompareStaticBlock(int x, int y, bool patch, TileMatrix other, bool otherPatch)
        {
            ArgumentNullException.ThrowIfNull(other);

            StaticTile[] raw = null;
            StaticTile[] otherRaw = null;
            try
            {
                HuedTile[][][] block = HeldStaticBlockOrRaw(x, y, patch, ref raw, out int count);
                HuedTile[][][] otherBlock = other.HeldStaticBlockOrRaw(x, y, otherPatch, ref otherRaw, out int otherCount);

                ReadOnlySpan<StaticTile> records = raw.AsSpan(0, count);
                ReadOnlySpan<StaticTile> otherRecords = otherRaw.AsSpan(0, otherCount);

                if (block == null && otherBlock == null && ReferenceEquals(Owner.Art, other.Owner.Art)
                    && MemoryMarshal.AsBytes(records).SequenceEqual(MemoryMarshal.AsBytes(otherRecords)))
                {
                    return 0;
                }

                block ??= BuildStaticBlock(records, Owner.Art);
                otherBlock ??= BuildStaticBlock(otherRecords, other.Owner.Art);

                return DiffStaticCells(block, otherBlock);
            }
            finally
            {
                if (raw != null)
                {
                    ArrayPool<StaticTile>.Shared.Return(raw);
                }

                if (otherRaw != null)
                {
                    ArrayPool<StaticTile>.Shared.Return(otherRaw);
                }
            }
        }

        /// <summary>
        /// The static block (x, y) as <see cref="ReadStaticBlock"/> would return it when it is held (cached,
        /// removed or diff-patched) or outside the grid; otherwise null, with the block's raw file records
        /// copied into the first <paramref name="count"/> slots of <paramref name="raw"/>, a pooled array
        /// the caller returns.
        /// </summary>
        private HuedTile[][][] HeldStaticBlockOrRaw(int x, int y, bool patch, ref StaticTile[] raw, out int count)
        {
            count = 0;

            if (x < 0 || y < 0 || x >= BlockWidth || y >= BlockHeight)
            {
                return _emptyStaticBlock;
            }

            lock (_sync)
            {
                HuedTile[][][] tiles = _staticTiles[x]?[y];
                ReadOnlySpan<StaticTile> records = default;

                // Read even for a patched block, as GetStaticBlock does: a block running past the end
                // throws either way.
                if (tiles == null)
                {
                    TryGetStaticSpan(x, y, out records);
                }

                HuedTile[][][] held = PatchedStaticBlock(x, y, patch) ?? tiles;
                if (held != null)
                {
                    return held;
                }

                if (records.Length > 0)
                {
                    raw = ArrayPool<StaticTile>.Shared.Rent(records.Length);
                    records.CopyTo(raw);
                    count = records.Length;
                }

                return null;
            }
        }

        /// <summary>
        /// Bit (cellX &lt;&lt; 3 | cellY) set for each cell whose arrays differ in length or, at some
        /// position, in id, z or hue.
        /// </summary>
        private static ulong DiffStaticCells(HuedTile[][][] block, HuedTile[][][] other)
        {
            ulong mask = 0;
            for (int cellX = 0; cellX < 8; ++cellX)
            {
                HuedTile[][] column = block[cellX];
                HuedTile[][] otherColumn = other[cellX];

                for (int cellY = 0; cellY < 8; ++cellY)
                {
                    HuedTile[] cell = column[cellY];
                    HuedTile[] otherCell = otherColumn[cellY];
                    bool differs = cell.Length != otherCell.Length;

                    for (int i = 0; !differs && i < cell.Length; ++i)
                    {
                        differs = cell[i].Id != otherCell[i].Id
                            || cell[i].Z != otherCell[i].Z
                            || cell[i].Hue != otherCell[i].Hue;
                    }

                    if (differs)
                    {
                        mask |= 1UL << ((cellX << 3) | cellY);
                    }
                }
            }

            return mask;
        }

        private static void Fold<TFolder>(HuedTile[][][] block, ref TFolder folder)
            where TFolder : struct, IStaticFolder
        {
            for (int cellX = 0; cellX < 8; ++cellX)
            {
                HuedTile[][] column = block[cellX];

                for (int cellY = 0; cellY < 8; ++cellY)
                {
                    foreach (HuedTile tile in column[cellY])
                    {
                        folder.Add(cellX, cellY, tile.Id, tile.Hue, tile.Z);
                    }
                }
            }
        }

        /// <summary>
        /// The diff-file block that replaces block (x, y), or null when none does.
        /// </summary>
        private HuedTile[][][] PatchedStaticBlock(int x, int y, bool patch)
        {
            return patch && Patch.StaticBlocksCount > 0 && UseDiff ? Patch.StaticBlocks[x]?[y] : null;
        }

        /// <summary>
        /// The diff-file land block that replaces block (x, y), or null when none does.
        /// </summary>
        private Tile[] PatchedLandBlock(int x, int y, bool patch)
        {
            return patch && Patch.LandBlocksCount > 0 && UseDiff ? Patch.LandBlocks[x]?[y] : null;
        }

        public HuedTile[] GetStaticTiles(int x, int y, bool patch)
        {
            return GetStaticBlock(x >> 3, y >> 3, patch)[x & 0x7][y & 0x7];
        }

        public HuedTile[] GetStaticTiles(int x, int y)
        {
            return GetStaticBlock(x >> 3, y >> 3)[x & 0x7][y & 0x7];
        }

        /// <summary>
        /// Replaces land block (<paramref name="x"/>, <paramref name="y"/>) with <paramref name="value"/>
        /// for every later read of this matrix. An edited block is kept for the matrix's lifetime: the
        /// bounded block cache never drops it, even when <paramref name="value"/> is an array the matrix
        /// returned before.
        /// </summary>
        public void SetLandBlock(int x, int y, Tile[] value)
        {
            if (x < 0 || y < 0 || x >= BlockWidth || y >= BlockHeight)
            {
                return;
            }

            lock (_sync)
            {
                if (_landTiles[x] == null)
                {
                    _landTiles[x] = new Tile[BlockHeight][];
                }

                _landTiles[x][y] = value;

                _editedLandBlock ??= new bool[BlockWidth][];
                _editedLandBlock[x] ??= new bool[BlockHeight];
                _editedLandBlock[x][y] = true;
            }
        }

        /// <summary>
        /// The land block (<paramref name="x"/>, <paramref name="y"/>), kept in the matrix's bounded
        /// block cache (see <see cref="GetLandBlock(int, int, bool, bool)"/>).
        /// </summary>
        public Tile[] GetLandBlock(int x, int y, bool patch = true)
        {
            return GetLandBlock(x, y, patch, true);
        }

        /// <param name="x">Block x</param>
        /// <param name="y">Block y</param>
        /// <param name="patch">Apply the diff files</param>
        /// <param name="keepInCache">
        /// True keeps a decoded block in a bounded cache of the last
        /// <see cref="ClientOptions.CacheCapacityMapBlocks"/> decoded land blocks; an older one is
        /// dropped and decoded again, as a new array, on its next read. False reads a block that is not
        /// cached without caching it, for a caller that keeps its own result (the map renderer). Either
        /// way a cached block - edited, or read before and not dropped yet - is returned as it is held,
        /// so change a block through <see cref="SetLandBlock"/>, not by writing into the result.
        /// </param>
        public Tile[] GetLandBlock(int x, int y, bool patch, bool keepInCache)
        {
            if (x < 0 || y < 0 || x >= BlockWidth || y >= BlockHeight)
            {
                return _invalidLandBlock;
            }

            Tile[] tiles;
            lock (_sync)
            {
                tiles = _landTiles[x]?[y];

                if (tiles == null)
                {
                    tiles = DecodeLandBlock(x, y);

                    if (keepInCache)
                    {
                        KeepLandBlock(x, y, tiles);
                    }
                }
            }

            return PatchedLandBlock(x, y, patch) ?? tiles;
        }

        /// <summary>
        /// Copies the 64 tiles of land block (<paramref name="x"/>, <paramref name="y"/>) into
        /// <paramref name="destination"/> without caching the block: the same tiles as
        /// <see cref="GetLandBlock(int, int, bool)"/>, for a caller that walks many blocks once. An
        /// edited, cached or diff-patched block is copied; any other block is read straight from the
        /// map file. A block outside the grid or past the end of the file reads as empty tiles.
        /// </summary>
        /// <param name="x">Block x</param>
        /// <param name="y">Block y</param>
        /// <param name="patch">Apply the diff files</param>
        /// <param name="destination">64 tiles, row by row (index y * 8 + x).</param>
        public void ReadLandBlock(int x, int y, bool patch, Span<Tile> destination)
        {
            if (destination.Length != 64)
            {
                throw new ArgumentException("A land block is 64 tiles.", nameof(destination));
            }

            if (x < 0 || y < 0 || x >= BlockWidth || y >= BlockHeight)
            {
                CopyLandBlock(_invalidLandBlock, destination);
                return;
            }

            lock (_sync)
            {
                Tile[] tiles = _landTiles[x]?[y];
                Tile[] patched = PatchedLandBlock(x, y, patch);

                if (tiles == null)
                {
                    // Opens the map even for a patched block, as GetLandBlock does.
                    EnsureMapStream();

                    if (patched == null)
                    {
                        DecodeLandBlock(x, y, destination);
                        return;
                    }
                }

                CopyLandBlock(patched ?? tiles, destination);
            }
        }

        /// <summary>
        /// Copies a held block; an edited block of another length gives up to 64 tiles, the rest empty.
        /// </summary>
        private static void CopyLandBlock(Tile[] source, Span<Tile> destination)
        {
            int length = Math.Min(source.Length, destination.Length);

            source.AsSpan(0, length).CopyTo(destination);
            destination.Slice(length).Clear();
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
                _statics?.Dispose();
                _statics = new MappedFile(_staticsPath);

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
        private bool UseDiff => Owner.UseDiff;

        private static MapStore MapsOf(UltimaClient client)
        {
            ArgumentNullException.ThrowIfNull(client);

            return client.Maps;
        }

        /// <summary>
        /// The raw statics of block (x, y) in the mapped statics file; false for a block without any.
        /// The span is only valid under <see cref="_sync"/>.
        /// </summary>
        /// <exception cref="EndOfStreamException">The block runs past the end of the statics file.</exception>
        private bool TryGetStaticSpan(int x, int y, out ReadOnlySpan<StaticTile> tiles)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            tiles = default;

            if (!StaticIndexInit)
            {
                InitStatics();
            }

            if (_statics == null && _staticsPath != null)
            {
                _statics = new MappedFile(_staticsPath);
            }

            if (_statics == null)
            {
                return false;
            }

            int lookup = _staticIndex[(x * BlockHeight) + y].Lookup;
            int length = _staticIndex[(x * BlockHeight) + y].Length;

            if (lookup < 0 || length <= 0)
            {
                return false;
            }

            int count = length / 7;

            // A block running past the end of the file throws EndOfStreamException, as ReadExactly did.
            ReadOnlySpan<byte> data = _statics.GetSpan(lookup, length);

            tiles = MemoryMarshal.Cast<byte, StaticTile>(data.Slice(0, count * Unsafe.SizeOf<StaticTile>()));
            return true;
        }

        private HuedTile[][][] DecodeStaticBlock(int x, int y)
        {
            if (!TryGetStaticSpan(x, y, out ReadOnlySpan<StaticTile> staticTiles))
            {
                return _emptyStaticBlock;
            }

            return BuildStaticBlock(staticTiles, Owner.Art);
        }

        /// <summary>
        /// The 8 x 8 cells of <paramref name="staticTiles"/>, each in file order with ids made legal by
        /// <paramref name="art"/>. A cell without statics holds the shared empty array, as the cells of an
        /// empty block do.
        /// </summary>
        internal static HuedTile[][][] BuildStaticBlock(ReadOnlySpan<StaticTile> staticTiles, IArtStore art)
        {
            // Count each cell's statics first so every cell gets an array of its exact size.
            Span<int> counts = stackalloc int[64];
            foreach (StaticTile cur in staticTiles)
            {
                ++counts[((cur.X & 0x7) << 3) | (cur.Y & 0x7)];
            }

            var tiles = new HuedTile[8][][];

            for (int i = 0; i < 8; ++i)
            {
                tiles[i] = new HuedTile[8][];

                for (int j = 0; j < 8; ++j)
                {
                    int count = counts[(i << 3) | j];
                    tiles[i][j] = count == 0 ? Array.Empty<HuedTile>() : new HuedTile[count];
                }
            }

            counts.Clear();

            foreach (StaticTile cur in staticTiles)
            {
                int cellX = cur.X & 0x7;
                int cellY = cur.Y & 0x7;
                tiles[cellX][cellY][counts[(cellX << 3) | cellY]++] = new HuedTile(art.GetLegalItemId(cur.Id), cur.Hue, cur.Z);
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

        private MapUopOffsetTable _uopOffsets;
        private long UOPLength { get { return _map.Length; } }

        private void ReadUOPFiles(string pattern)
        {
            using (Stream stream = _map.CreateStream())
            {
                _uopOffsets = new MapUopOffsetTable(MapUopReader.ReadEntryTable(stream, pattern));
            }
        }

        private long CalculateOffsetFromUOP(long offset)
        {
            // An absent chunk still covers its blocks and reads them as empty (past the end of the file).
            return _uopOffsets.Resolve(offset, UOPLength);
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

            lock (_sync)
            {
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

                if (_map.TryGetSpan(offset, destination.Length, out ReadOnlySpan<byte> source))
                {
                    source.CopyTo(destination);
                }
            }
        }

        private void EnsureMapStream()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (_map != null || _mapPath == null)
            {
                return;
            }

            // Mapped rather than streamed: a 196-byte block is then a copy out of the page cache
            // instead of a Seek and a Read through a stream buffer.
            _map = new MappedFile(_mapPath);

            if (!IsUOPFormat || _mapPath == null || IsUOPAlreadyRead)
            {
                return;
            }

            ReadUOPFiles(MapUopReader.PatternFromPath(_mapPath));
            IsUOPAlreadyRead = true;
        }

        private Tile[] DecodeLandBlock(int x, int y)
        {
            EnsureMapStream();

            var tiles = new Tile[64];
            DecodeLandBlock(x, y, tiles);
            return tiles;
        }

        /// <summary>
        /// Reads land block (x, y) from the map file into 64 tiles; empty tiles when there is no file
        /// or the block lies past its end. <see cref="EnsureMapStream"/> must have run.
        /// </summary>
        private void DecodeLandBlock(int x, int y, Span<Tile> tiles)
        {
            tiles.Clear();

            if (_map == null)
            {
                return;
            }

            long offset = (((x * BlockHeight) + y) * (long)MapBlockSize) + BlockHeaderSize;

            if (IsUOPFormat)
            {
                offset = CalculateOffsetFromUOP(offset);
            }

            Span<byte> destination = MemoryMarshal.AsBytes(tiles);

            // The configured map size can cover more blocks than the file actually holds - a client
            // whose map0 is the pre-T2A 6144 wide one read as the modern 7168 grid, say - and the
            // tail blocks are then simply absent. Reading them as empty is what the statics index
            // already does with a short staidx, and it beats throwing at whoever asked to draw them.
            if (_map.TryGetSpan(offset, destination.Length, out ReadOnlySpan<byte> source))
            {
                source.CopyTo(destination);
            }
        }

        /// <summary>
        /// Empties static block (<paramref name="blockX"/>, <paramref name="blockY"/>) as of now: the file's statics
        /// and the pending statics added so far. Pending statics added afterwards are kept.
        /// </summary>
        public void RemoveStaticBlock(int blockX, int blockY)
        {
            lock (_sync)
            {
                if (_staticTilesToAdd?[blockY] != null)
                {
                    _staticTilesToAdd[blockY][blockX] = null;
                }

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
        }

        public bool IsStaticBlockRemoved(int blockX, int blockY)
        {
            lock (_sync)
            {
                if (_removedStaticBlock?[blockX] == null)
                {
                    return false;
                }

                return _removedStaticBlock[blockX][blockY];
            }
        }

        public bool PendingStatic(int blockX, int blockY)
        {
            lock (_sync)
            {
                if (_staticTilesToAdd?[blockY] == null)
                {
                    return false;
                }

                return _staticTilesToAdd[blockY][blockX] != null;
            }
        }

        public void AddPendingStatic(int blockX, int blockY, StaticTile toAdd)
        {
            lock (_sync)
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
        }

        public StaticTile[] GetPendingStatics(int blockX, int blockY)
        {
            lock (_sync)
            {
                if (_staticTilesToAdd?[blockY] == null)
                {
                    return null;
                }

                return _staticTilesToAdd[blockY][blockX]?.ToArray();
            }
        }
    }
}