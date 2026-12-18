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

using Ultima.Imaging;

namespace Ultima.Maps
{
    /// <summary>
    /// The multimap and facet images of one client.
    /// </summary>
    public interface IMultiMapStore
    {
        /// <summary>
        /// Reads Multimap.rle into an unfrozen Argb1555 image; null when the client has none.
        /// </summary>
        UoImage GetMultiMap();

        /// <summary>
        /// reads facet0*.mul into an unfrozen Argb32 image
        /// </summary>
        /// <param name="id">facet id</param>
        /// <returns>The image, or null when the client has no such facet</returns>
        UoImage GetFacetImage(int id);
    }
}
