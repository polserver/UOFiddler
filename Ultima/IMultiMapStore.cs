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

using System.Drawing;

namespace Ultima
{
    /// <summary>
    /// The multimap and facet images of one client.
    /// </summary>
    public interface IMultiMapStore
    {
        /// <summary>
        /// Reads Multimap.rle into a bitmap; null when the client has none.
        /// </summary>
        Bitmap GetMultiMap();

        /// <summary>
        /// reads facet0*.mul into Bitmap
        /// </summary>
        /// <param name="id">facet id</param>
        /// <returns>Bitmap, or null when the client has no such facet</returns>
        Bitmap GetFacetImage(int id);
    }
}
