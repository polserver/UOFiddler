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
using System.Collections.Generic;
using System.Windows.Forms;
using Ultima;
using Ultima.Maps;
using UoFiddler.Plugin.MultiEditor.Model;
using UoFiddler.Plugin.MultiEditor.UI;

namespace UoFiddler.Plugin.MultiEditor.Storage
{
    /// <summary>An area of a facet to copy statics from.</summary>
    internal sealed record MapArea(Map Map, int X, int Y, int Width, int Height, int MinZ, int MaxZ, bool NewDesign);

    /// <summary>
    /// Copies the statics of a map area into multi tiles, so a building on the map can be edited
    /// as a design. Land tiles are not copied.
    /// </summary>
    internal static class MapExtract
    {
        public static readonly (string Name, Func<IMapStore, Map> Map)[] Facets =
        {
            ("Felucca", maps => maps.Felucca),
            ("Trammel", maps => maps.Trammel),
            ("Ilshenar", maps => maps.Ilshenar),
            ("Malas", maps => maps.Malas),
            ("Tokuno", maps => maps.Tokuno),
            ("Ter Mur", maps => maps.TerMur)
        };

        /// <summary>
        /// The statics in the area between the Z limits, placed relative to the area's corner
        /// and lowered so the lowest one sits at Z 0.
        /// </summary>
        public static List<ClipboardTile> Extract(MapArea area)
        {
            var found = new List<(ushort Id, int X, int Y, int Z)>();
            int x0 = Math.Max(0, area.X);
            int y0 = Math.Max(0, area.Y);
            int x1 = Math.Min(area.Map.Width, area.X + area.Width);
            int y1 = Math.Min(area.Map.Height, area.Y + area.Height);

            // One column of blocks at a time, each block read once and not cached.
            var column = new List<HuedTile[][][]>();
            for (int x = x0; x < x1; ++x)
            {
                if (x == x0 || (x & 0x7) == 0)
                {
                    column.Clear();
                    for (int blockY = y0 >> 3; blockY <= (y1 - 1) >> 3 && y0 < y1; ++blockY)
                    {
                        column.Add(area.Map.Tiles.ReadStaticBlock(x >> 3, blockY, true));
                    }
                }

                for (int y = y0; y < y1; ++y)
                {
                    foreach (HuedTile tile in column[(y >> 3) - (y0 >> 3)][x & 0x7][y & 0x7])
                    {
                        if (tile.Z >= area.MinZ && tile.Z <= area.MaxZ)
                        {
                            found.Add((tile.Id, x - area.X, y - area.Y, tile.Z));
                        }
                    }
                }
            }

            var result = new List<ClipboardTile>(found.Count);
            if (found.Count == 0)
            {
                return result;
            }

            int minZ = int.MaxValue;
            foreach (var t in found)
            {
                minZ = Math.Min(minZ, t.Z);
            }

            foreach (var t in found)
            {
                result.Add(new ClipboardTile(t.Id, t.X, t.Y, t.Z - minZ, false, 0));
            }

            return result;
        }

        /// <summary>
        /// Asks for the area, starting from <paramref name="initial"/>. Returns null when cancelled.
        /// </summary>
        public static MapArea Ask(IWin32Window owner, UltimaClient client, MapArea initial, bool canPlaceIntoDesign)
        {
            using var form = new MapExtractForm(client, initial, canPlaceIntoDesign);
            return form.ShowDialog(owner) == DialogResult.OK ? form.GetArea() : null;
        }
    }
}
