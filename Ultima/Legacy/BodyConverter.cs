using System;

namespace Ultima
{
    /// <summary>
    /// Contains translation tables used for mapping body values to file subsets, of
    /// <see cref="UltimaClient.Default"/> (see <see cref="BodyConverterStore"/>).
    /// <seealso cref="Animations" />
    /// </summary>
    [Obsolete("Use UltimaClient.BodyConverter (IBodyConverterStore) of the client you work with.")]
    public static class BodyConverter
    {
        public static int[] Table1 => UltimaClient.Default.BodyConverter.Table1;
        public static int[] Table2 => UltimaClient.Default.BodyConverter.Table2;
        public static int[] Table3 => UltimaClient.Default.BodyConverter.Table3;
        public static int[] Table4 => UltimaClient.Default.BodyConverter.Table4;
        public static int[] Table5 => UltimaClient.Default.BodyConverter.Table5;

        /// <summary>
        /// Fills bodyconv.def Tables
        /// </summary>
        public static void Initialize()
        {
            UltimaClient.Default.BodyConverter.Initialize();
        }

        /// <summary>
        /// Checks to see if <paramref name="body" /> is contained within the mapping table.
        /// </summary>
        /// <returns>True if it is, false if not.</returns>
        public static bool Contains(int body)
        {
            return UltimaClient.Default.BodyConverter.Contains(body);
        }

        /// <summary>
        ///     Attempts to convert <paramref name="body" /> to a body index relative to a file subset, specified by the return value.
        /// </summary>
        /// <returns>
        ///     A value indicating a file subset:
        ///     <list type="table">
        ///         <listheader>
        ///             <term>Return Value</term>
        ///             <description>File Subset</description>
        ///         </listheader>
        ///         <item>
        ///             <term>1</term>
        ///             <description>Anim.mul, Anim.idx (Standard)</description>
        ///         </item>
        ///         <item>
        ///             <term>2</term>
        ///             <description>Anim2.mul, Anim2.idx (LBR)</description>
        ///         </item>
        ///         <item>
        ///             <term>3</term>
        ///             <description>Anim3.mul, Anim3.idx (AOS)</description>
        ///         </item>
        ///         <item>
        ///             <term>4</term>
        ///             <description>Anim4.mul, Anim4.idx (SE)</description>
        ///         </item>
        ///         <item>
        ///             <term>5</term>
        ///             <description>Anim5.mul, Anim5.idx (ML)</description>
        ///         </item>
        ///         <item>
        ///             <term>6</term>
        ///             <description>Anim6.mul, Anim6.idx (SA/HS)</description>
        ///         </item>
        ///     </list>
        /// </returns>
        public static int Convert(ref int body)
        {
            return UltimaClient.Default.BodyConverter.Convert(ref body);
        }

        /// <summary>
        /// Converts backward
        /// </summary>
        /// <param name="fileType"></param>
        /// <param name="index"></param>
        /// <returns></returns>
        public static int GetTrueBody(int fileType, int index)
        {
            return UltimaClient.Default.BodyConverter.GetTrueBody(fileType, index);
        }
    }
}
