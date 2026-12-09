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
using System.IO;

namespace Ultima
{
    /// <summary>
    /// The multimap and facet images of <see cref="UltimaClient.Default"/> (see <see cref="MultiMapStore"/>),
    /// plus the savers, which need no client.
    /// </summary>
    [Obsolete("Use UltimaClient.MultiMaps (IMultiMapStore) of the client you work with.")]
    public static class MultiMap
    {
        /// <summary>
        /// Returns Bitmap
        /// </summary>
        public static Bitmap GetMultiMap()
        {
            return UltimaClient.Default.MultiMaps.GetMultiMap();
        }

        public static unsafe void SaveMultiMap(Bitmap image, BinaryWriter bin) => MultiMapCodec.SaveMultiMap(image, bin);

        /// <summary>
        /// reads facet0*.mul into Bitmap
        /// </summary>
        /// <param name="id">facet id</param>
        /// <returns>Bitmap</returns>
        public static Bitmap GetFacetImage(int id)
        {
            return UltimaClient.Default.MultiMaps.GetFacetImage(id);
        }

        public static unsafe void SaveFacetImage(string path, Bitmap sourceBitmap) => MultiMapCodec.SaveFacetImage(path, sourceBitmap);
    }
}
