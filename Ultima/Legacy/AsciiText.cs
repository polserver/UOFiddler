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
    /// The ASCII fonts of <see cref="UltimaClient.Default"/> (see <see cref="AsciiFontStore"/>).
    /// </summary>
    [Obsolete("Use UltimaClient.AsciiFonts (IAsciiFontStore) of the client you work with.")]
    public static class AsciiText
    {
        /// <inheritdoc cref="IAsciiFontStore.Fonts"/>
        public static AsciiFont[] Fonts => UltimaClient.Default.AsciiFonts.Fonts;

        /// <summary>
        /// Reads fonts.mul
        /// </summary>
        public static void Initialize()
        {
            UltimaClient.Default.AsciiFonts.Initialize();
        }

        public static void Save(string fileName)
        {
            UltimaClient.Default.AsciiFonts.Save(fileName);
        }

        /// <summary>
        /// Draws Text with font in Bitmap and returns
        /// </summary>
        public static Bitmap DrawText(int fontId, string text)
        {
            return UltimaClient.Default.AsciiFonts.DrawText(fontId, text);
        }
    }
}
