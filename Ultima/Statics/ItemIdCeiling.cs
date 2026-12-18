// /***************************************************************************
//  *
//  * $Author: Turley
//  *
//  * "THE BEER-WARE LICENSE"
//  * As long as you retain this notice you can do whatever you want with
//  * this stuff. If we meet some day, and you think this stuff is worth it,
//  * you can buy me a beer in return.
//  *
//  ***************************************************************************/


namespace Ultima.Statics
{
    /// <summary>
    /// Where the "this item id does not exist" ceiling comes from.
    /// </summary>
    public enum ItemIdCeiling
    {
        /// <summary>Highest id described by tiledata.mul. The count the client can actually resolve.</summary>
        TileData,

        /// <summary>Highest id reported by <see cref="Ultima.Art.IArtStore.GetMaxItemId"/>.</summary>
        Art,

        /// <summary>0x3FFF, the pre-ML item id limit.</summary>
        Legacy
    }
}