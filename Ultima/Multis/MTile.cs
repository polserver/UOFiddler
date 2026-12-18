using Ultima.Art;
using Ultima.TileData;

namespace Ultima.Multis
{
    public struct MTile
    {
        public ushort Id { get; internal set; }
        public sbyte Z { get; set; }

        public sbyte Flag { get; set; }

        public int Unk1 { get; set; }

        public int Solver { get; set; }

        public MTile(IArtStore art, ushort id, sbyte z)
        {
            Id = art.GetLegalItemId(id);
            Z = z;
            Flag = 1;
            Solver = 0;
            Unk1 = 0;
        }

        public MTile(IArtStore art, ushort id, sbyte z, sbyte flag)
        {
            Id = art.GetLegalItemId(id);
            Z = z;
            Flag = flag;
            Solver = 0;
            Unk1 = 0;
        }

        public MTile(IArtStore art, ushort id, sbyte z, sbyte flag, int unk1)
        {
            Id = art.GetLegalItemId(id);
            Z = z;
            Flag = flag;
            Solver = 0;
            Unk1 = unk1;
        }

        public void Set(IArtStore art, ushort id, sbyte z)
        {
            Id = art.GetLegalItemId(id);
            Z = z;
        }

        public void Set(IArtStore art, ushort id, sbyte z, sbyte flag)
        {
            Id = art.GetLegalItemId(id);
            Z = z;
            Flag = flag;
        }

        public void Set(IArtStore art, ushort id, sbyte z, sbyte flag, int unk1)
        {
            Id = art.GetLegalItemId(id);
            Z = z;
            Flag = flag;
            Unk1 = unk1;
        }

        /// <summary>
        /// Orders two tiles the way the client draws them, reading item heights and flags from
        /// <paramref name="tileData"/>.
        /// </summary>
        public static int Compare(MTile ours, MTile theirs, ITileDataStore tileData)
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
}