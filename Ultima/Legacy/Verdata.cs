using System;
using System.IO;

namespace Ultima
{
    /// <summary>
    /// The verdata patches of <see cref="UltimaClient.Default"/>.
    /// </summary>
    [Obsolete("Use UltimaClient.Verdata (VerdataPatches) of the client you work with.")]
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
}