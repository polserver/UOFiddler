using System;
using System.IO;
using System.Runtime.InteropServices;
using Ultima.Helpers;

namespace Ultima
{
    public sealed class TileMatrixPatch
    {
        public int LandBlocksCount { get; }
        public int StaticBlocksCount { get; }
        public Tile[][][] LandBlocks { get; }
        public HuedTile[][][][][] StaticBlocks { get; }

        private readonly int _blockWidth;
        private readonly int _blockHeight;
        private readonly Tile[] _invalidLandBlock;
        private readonly HuedTile[][][] _emptyStaticBlock;

        /// <remarks>
        /// The arrays are only allocated when the matching diff files are present, and a client can
        /// ship one half of the set without the other - 7.0.114.4 has stadif but no mapdif - so the
        /// accessors have to cope with a null array rather than assume the files were there.
        /// </remarks>
        public bool IsLandBlockPatched(int x, int y)
        {
            if (x < 0 || y < 0 || x >= _blockWidth || y >= _blockHeight)
            {
                return false;
            }

            if (LandBlocks?[x]?[y] == null)
            {
                return false;
            }

            return true;
        }

        public Tile[] GetLandBlock(int x, int y)
        {
            if (x < 0 || y < 0 || x >= _blockWidth || y >= _blockHeight)
            {
                return _invalidLandBlock;
            }

            return LandBlocks?[x]?[y] ?? _invalidLandBlock;
        }

        public Tile GetLandTile(int x, int y)
        {
            return GetLandBlock(x >> 3, y >> 3)[((y & 0x7) << 3) + (x & 0x7)];
        }

        public bool IsStaticBlockPatched(int x, int y)
        {
            if (x < 0 || y < 0 || x >= _blockWidth || y >= _blockHeight)
            {
                return false;
            }

            if (StaticBlocks?[x]?[y] == null)
            {
                return false;
            }

            return true;
        }

        public HuedTile[][][] GetStaticBlock(int x, int y)
        {
            if (x < 0 || y < 0 || x >= _blockWidth || y >= _blockHeight)
            {
                return _emptyStaticBlock;
            }

            return StaticBlocks?[x]?[y] ?? _emptyStaticBlock;
        }

        public HuedTile[] GetStaticTiles(int x, int y)
        {
            return GetStaticBlock(x >> 3, y >> 3)[x & 0x7][y & 0x7];
        }

        public TileMatrixPatch(TileMatrix matrix, int index, string path)
            : this(matrix, index, path, path == null ? matrix.Owner.Files : null)
        {
        }

        /// <summary>
        /// Reads the diff files from <paramref name="path"/> or, when that is null, through
        /// <paramref name="files"/>, making static ids legal with the art of the matrix's client.
        /// </summary>
        internal TileMatrixPatch(TileMatrix matrix, int index, string path, ClientFiles files)
        {
            _blockWidth = matrix.BlockWidth;
            _blockHeight = matrix.BlockHeight;
            _invalidLandBlock = matrix.InvalidBlock;
            _emptyStaticBlock = matrix.EmptyBlock;

            LandBlocksCount = StaticBlocksCount = 0;
            string mapDataPath, mapIndexPath;
            if (path == null)
            {
                mapDataPath = files.GetFilePath($"mapdif{index}.mul");
                mapIndexPath = files.GetFilePath($"mapdifl{index}.mul");
            }
            else
            {
                mapDataPath = Path.Combine(path, $"mapdif{index}.mul");
                if (!File.Exists(mapDataPath))
                {
                    mapDataPath = null;
                }

                mapIndexPath = Path.Combine(path, $"mapdifl{index}.mul");
                if (!File.Exists(mapIndexPath))
                {
                    mapIndexPath = null;
                }
            }

            if (mapDataPath != null && mapIndexPath != null)
            {
                LandBlocks = new Tile[matrix.BlockWidth][][];
                LandBlocksCount = PatchLand(matrix, mapDataPath, mapIndexPath);
            }

            string staDataPath, staIndexPath, staLookupPath;
            if (path == null)
            {
                staDataPath = files.GetFilePath($"stadif{index}.mul");
                staIndexPath = files.GetFilePath($"stadifl{index}.mul");
                staLookupPath = files.GetFilePath($"stadifi{index}.mul");
            }
            else
            {
                staDataPath = Path.Combine(path, $"stadif{index}.mul");
                if (!File.Exists(staDataPath))
                {
                    staDataPath = null;
                }

                staIndexPath = Path.Combine(path, $"stadifl{index}.mul");
                if (!File.Exists(staIndexPath))
                {
                    staIndexPath = null;
                }

                staLookupPath = Path.Combine(path, $"stadifi{index}.mul");
                if (!File.Exists(staLookupPath))
                {
                    staLookupPath = null;
                }
            }

            if (staDataPath == null || staIndexPath == null || staLookupPath == null)
            {
                return;
            }

            StaticBlocks = new HuedTile[matrix.BlockWidth][][][][];
            StaticBlocksCount = PatchStatics(matrix, staDataPath, staIndexPath, staLookupPath, matrix.Owner.Art);
        }

        /// <summary>
        /// The whole of a small diff index file. Such files hold a few thousand records; one longer than a
        /// span is read as far as a span goes.
        /// </summary>
        private static ReadOnlySpan<byte> WholeFile(MappedFile file)
        {
            return file.GetSpan(0, (int)Math.Min(file.Length, int.MaxValue));
        }

        private int PatchLand(TileMatrix matrix, string dataPath, string indexPath)
        {
            using (MappedFile data = new MappedFile(dataPath))
            using (MappedFile index = new MappedFile(indexPath))
            {
                SpanReader indexReader = new SpanReader(WholeFile(index));
                int count = (int)(index.Length / 4);
                long position = 0;

                for (int i = 0; i < count; ++i)
                {
                    int blockId = indexReader.ReadInt32();
                    int x = blockId / matrix.BlockHeight;
                    int y = blockId % matrix.BlockHeight;

                    // A diff for a block outside the configured map size is skipped, not applied.
                    if (blockId < 0 || x >= matrix.BlockWidth)
                    {
                        position += 4 + (64 * 3);
                        continue;
                    }

                    // Past the block header; a block the file cuts short throws EndOfStreamException.
                    position += 4;

                    Tile[] tiles = new Tile[64];
                    Span<byte> destination = MemoryMarshal.AsBytes(tiles.AsSpan());
                    data.GetSpan(position, destination.Length).CopyTo(destination);
                    position += destination.Length;

                    if (LandBlocks[x] == null)
                    {
                        LandBlocks[x] = new Tile[matrix.BlockHeight][];
                    }

                    LandBlocks[x][y] = tiles;
                }

                return count;
            }
        }

        private int PatchStatics(TileMatrix matrix, string dataPath, string indexPath, string lookupPath, IArtStore art)
        {
            using (MappedFile data = new MappedFile(dataPath))
            using (MappedFile index = new MappedFile(indexPath))
            using (MappedFile lookup = new MappedFile(lookupPath))
            {
                SpanReader indexReader = new SpanReader(WholeFile(index));
                SpanReader lookupReader = new SpanReader(WholeFile(lookup));
                int count = Math.Min((int)(index.Length / 4), (int)(lookup.Length / 12));

                HuedTileList[][] lists = new HuedTileList[8][];

                for (int x = 0; x < 8; ++x)
                {
                    lists[x] = new HuedTileList[8];

                    for (int y = 0; y < 8; ++y)
                    {
                        lists[x][y] = new HuedTileList();
                    }
                }

                for (int i = 0; i < count; ++i)
                {
                    int blockId = indexReader.ReadInt32();
                    int blockX = blockId / matrix.BlockHeight;
                    int blockY = blockId % matrix.BlockHeight;

                    int offset = lookupReader.ReadInt32();
                    int length = lookupReader.ReadInt32();

                    lookupReader.ReadInt32(); // Extra

                    // A diff for a block outside the configured map size is skipped, not applied.
                    if (blockId < 0 || blockX >= matrix.BlockWidth)
                    {
                        continue;
                    }

                    if (offset < 0 || length <= 0)
                    {
                        if (StaticBlocks[blockX] == null)
                        {
                            StaticBlocks[blockX] = new HuedTile[matrix.BlockHeight][][][];
                        }

                        StaticBlocks[blockX][blockY] = _emptyStaticBlock;
                        continue;
                    }

                    int tileCount = length / 7;

                    // A block the file cuts short throws EndOfStreamException; one too short to hold a
                    // tile reads nothing, wherever its offset points.
                    ReadOnlySpan<StaticTile> staTiles = tileCount == 0
                        ? ReadOnlySpan<StaticTile>.Empty
                        : MemoryMarshal.Cast<byte, StaticTile>(data.GetSpan(offset, tileCount * 7));

                    for (int j = 0; j < staTiles.Length; ++j)
                    {
                        StaticTile cur = staTiles[j];
                        lists[cur.X & 0x7][cur.Y & 0x7].Add(art.GetLegalItemId(cur.Id), cur.Hue, cur.Z);
                    }

                    HuedTile[][][] tiles = new HuedTile[8][][];

                    for (int x = 0; x < 8; ++x)
                    {
                        tiles[x] = new HuedTile[8][];

                        for (int y = 0; y < 8; ++y)
                        {
                            tiles[x][y] = lists[x][y].ToArray();
                        }
                    }

                    if (StaticBlocks[blockX] == null)
                    {
                        StaticBlocks[blockX] = new HuedTile[matrix.BlockHeight][][][];
                    }

                    StaticBlocks[blockX][blockY] = tiles;
                }

                return count;
            }
        }
    }
}
