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

namespace Ultima.Maps
{
    public interface IMapStore
    {
        Map Felucca { get; set; }

        Map Trammel { get; set; }

        Map Ilshenar { get; }

        Map Malas { get; }

        Map Tokuno { get; }

        Map TerMur { get; }

        Map Custom { get; set; }

        Map CreateMap(int fileIndex, int mapId, int width, int height);

        Map CreateMap(string path, int fileIndex, int mapId, int width, int height);

        bool UseDiff { get; set; }

        /// <summary>
        /// Altitude-shading settings of every facet of this client.
        /// </summary>
        MapShadingOptions Shading { get; }

        void StartUpSetDiff(bool value);

        void Reload();

        void CheckForNewMapSize();

        void RewriteMap(string path, int mapIndex, int width, int height);
    }
}
