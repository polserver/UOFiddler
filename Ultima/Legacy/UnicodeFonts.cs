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
using System.Drawing;

namespace Ultima
{
    /// <summary>
    /// The unicode fonts of <see cref="UltimaClient.Default"/> (see <see cref="UnicodeFontStore"/>).
    /// </summary>
    [Obsolete("Use UltimaClient.UnicodeFonts (IUnicodeFontStore) of the client you work with.")]
    public static class UnicodeFonts
    {
        /// <inheritdoc cref="IUnicodeFontStore.Fonts"/>
        public static UnicodeFont[] Fonts => UltimaClient.Default.UnicodeFonts.Fonts;

        /// <summary>
        /// Reads unifont*.mul
        /// </summary>
        public static void Initialize()
        {
            UltimaClient.Default.UnicodeFonts.Initialize();
        }

        /// <summary>
        /// Draws Text with font in Bitmap and returns
        /// </summary>
        public static Bitmap WriteText(int fontId, string text)
        {
            return UltimaClient.Default.UnicodeFonts.WriteText(fontId, text);
        }

        /// <summary>
        /// Saves Font and returns string Filename
        /// </summary>
        public static string Save(string path, int fileType)
        {
            return UltimaClient.Default.UnicodeFonts.Save(path, fileType);
        }
    }
}
