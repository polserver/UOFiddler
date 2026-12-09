using System.IO;

/*
    FileIDs
    --------------
     0 - map0.mul
     1 - staidx0.mul
     2 - statics0.mul
     3 - artidx.mul
     4 - art.mul
     5 - anim.idx
     6 - anim.mul
     7 - soundidx.mul
     8 - sound.mul
     9 - texidx.mul
    10 - texmaps.mul
    11 - gumpidx.mul
    12 - gumpart.mul
    13 - multi.idx
    14 - multi.mul
    15 - skills.idx
    16 - skills.mul
    30 - tiledata.mul
    31 - animdata.mul
*/

namespace Ultima
{
    /// <summary>
    /// The verdata patches of <see cref="UltimaClient.Default"/>.
    /// </summary>
    public sealed class Verdata
    {
        public static Stream Stream => UltimaClient.Default.Verdata.Stream;
        public static Entry5D[] Patches => UltimaClient.Default.Verdata.Patches;

        public static void Initialize()
        {
            UltimaClient.Default.Verdata.Reload();
        }

        /// <inheritdoc cref="VerdataPatches.ReadPatch"/>
        public static Stream ReadPatch(int lookup, int length)
        {
            return UltimaClient.Default.Verdata.ReadPatch(lookup, length);
        }

        public static void Seek(int lookup)
        {
            UltimaClient.Default.Verdata.Seek(lookup);
        }
    }

    public struct Entry5D
    {
        public int File;
        public int Index;
        public int Lookup;
        public int Length;
        public int Extra;
    }
}