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
using Ultima.Helpers;

namespace Ultima
{
    /// <summary>
    /// The hues of <see cref="UltimaClient.Default"/>. See <see cref="HueStore"/>.
    /// </summary>
    [Obsolete("Use UltimaClient.Hues (IHueStore) of the client you work with.")]
    public static class Hues
    {
        public static Hue[] List => UltimaClient.Default.Hues.List;

        /// <summary>
        /// Reads hues.mul and fills <see cref="List"/>
        /// </summary>
        public static void Initialize()
        {
            UltimaClient.Default.Hues.Initialize();
        }

        public static void Save(string path)
        {
            UltimaClient.Default.Hues.Save(path);
        }

        /// <summary>
        /// Exports list of all hue names and id (as hex)
        /// </summary>
        /// <param name="fileName">Output file name</param>
        public static void ExportHueList(string fileName)
        {
            UltimaClient.Default.Hues.ExportHueList(fileName);
        }

        /// <summary>
        /// Returns <see cref="Hue"/>
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public static Hue GetHue(int index)
        {
            return UltimaClient.Default.Hues.GetHue(index);
        }

        public static unsafe void ApplyTo(Bitmap bmp, ushort[] colors, bool onlyHueGrayPixels) => HueHelpers.ApplyTo(bmp, colors, onlyHueGrayPixels);
    }
}