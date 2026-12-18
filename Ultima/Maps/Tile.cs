using System.Runtime.InteropServices;
using Ultima.TileData;

namespace Ultima.Maps
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct Tile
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

        /// <summary>
        /// Orders two tiles by Z, then item height, then background flag, read from
        /// <paramref name="tileData"/>.
        /// </summary>
        public static int Compare(Tile ours, Tile theirs, ITileDataStore tileData)
        {
            if (ours.Z > theirs.Z)
            {
                return 1;
            }

            if (theirs.Z > ours.Z)
            {
                return -1;
            }

            ItemData ourData = tileData.ItemTable[ours.Id];
            ItemData theirData = tileData.ItemTable[theirs.Id];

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