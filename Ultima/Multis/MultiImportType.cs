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

namespace Ultima.Multis
{
    /// <summary>
    /// The multi file formats <see cref="MultiStore"/> imports.
    /// </summary>
    public enum MultiImportType
    {
        TXT,
        UOA,
        UOAB,
        WSC,
        CSV, // Punt's multi tool csv format
        UOX3,
        MULTICACHE,
        UOADESIGN,
        XML,
        UOH, // UO House Editor (UOHE) design
        WORLDFORGE, // WorldForge tile export
        MULTIFORGE, // POL multiforge package text: id x y z hue [multi flag]
        CENTREDCSV, // CentrED# blueprint: "id,x,y,z,hue,flags" header, then one tile per line
        TILESENTRY // CentrED# TilesEntry xml: named Entry elements holding Item ID X Y Z Hue
    }
}
