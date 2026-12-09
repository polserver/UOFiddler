using System.Collections.Generic;

namespace Ultima
{
    public sealed class HuedTileList
    {
        private readonly List<HuedTile> _tiles;
        public HuedTileList()
        {
            _tiles = new List<HuedTile>();
        }

        public int Count { get { return _tiles.Count; } }

        public void Add(ushort id, short hue, sbyte z)
        {
            _tiles.Add(new HuedTile(id, hue, z));
        }

        public HuedTile[] ToArray()
        {
            var tiles = new HuedTile[Count];

            if (_tiles.Count > 0)
            {
                _tiles.CopyTo(tiles);
            }

            _tiles.Clear();

            return tiles;
        }
    }

    public sealed class TileList
    {
        private readonly List<Tile> _tiles;

        public TileList()
        {
            _tiles = new List<Tile>();
        }

        public int Count { get { return _tiles.Count; } }

        public void Add(ushort id, sbyte z)
        {
            _tiles.Add(new Tile(id, z));
        }

        public Tile[] ToArray()
        {
            var tiles = new Tile[Count];
            if (_tiles.Count > 0)
            {
                _tiles.CopyTo(tiles);
            }

            _tiles.Clear();

            return tiles;
        }

        public Tile Get(int i)
        {
            return _tiles[i];
        }
    }

    public sealed class MTileList
    {
        private readonly List<MTile> _tiles;

        public MTileList()
        {
            _tiles = new List<MTile>();
        }

        public int Count { get { return _tiles.Count; } }

        public void Add(IArtStore art, ushort id, sbyte z)
        {
            _tiles.Add(new MTile(art, id, z));
        }

        public void Add(IArtStore art, ushort id, sbyte z, sbyte flag)
        {
            _tiles.Add(new MTile(art, id, z, flag));
        }

        /// <summary>
        /// Adds a tile whose id is made legal by <paramref name="art"/>.
        /// </summary>
        public void Add(IArtStore art, ushort id, sbyte z, sbyte flag, int unk1)
        {
            _tiles.Add(new MTile(art, id, z, flag, unk1));
        }

        public MTile[] ToArray()
        {
            var tiles = new MTile[Count];

            if (_tiles.Count > 0)
            {
                _tiles.CopyTo(tiles);
            }

            _tiles.Clear();

            return tiles;
        }

        public MTile Get(int i)
        {
            return _tiles[i];
        }

        public void Set(int i, IArtStore art, ushort id, sbyte z)
        {
            if (i < Count)
            {
                MTile tile = _tiles[i];
                tile.Set(art, id, z);
                _tiles[i] = tile;
            }
        }

        public void Set(int i, IArtStore art, ushort id, sbyte z, sbyte flag)
        {
            if (i < Count)
            {
                MTile tile = _tiles[i];
                tile.Set(art, id, z, flag);
                _tiles[i] = tile;
            }
        }

        public void Set(int i, IArtStore art, ushort id, sbyte z, sbyte flag, int unk1)
        {
            if (i < Count)
            {
                MTile tile = _tiles[i];
                tile.Set(art, id, z, flag, unk1);
                _tiles[i] = tile;
            }
        }
        public void Remove(int i)
        {
            if (i < Count)
            {
                _tiles.RemoveAt(i);
            }
        }
    }
}