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

using System.Collections.Generic;
using Ultima;
using Ultima.TileData;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// What the hue editor previews: an item, a gump and an animation body. -1 means "none".
    /// </summary>
    public sealed class HuePreviewSubject
    {
        public HuePreviewSubject(string name, int itemId, int gumpId, int bodyId)
        {
            Name = name;
            ItemId = itemId;
            GumpId = gumpId;
            BodyId = bodyId;
        }

        public string Name { get; }

        public int ItemId { get; }

        public int GumpId { get; }

        public int BodyId { get; }

        public override string ToString() => Name;
    }

    /// <summary>The preview presets offered by the hue editor.</summary>
    public static class HuePreviewPresets
    {
        public const string CustomName = "Custom";

        private const int _maleGumpOffset = 50000;

        /// <summary>
        /// Presets that wear an item use the item's tiledata animation for the gump and the body,
        /// so they follow whatever the loaded client has. Checked against 6.0.14 and 7.0.114 clients.
        /// </summary>
        public static IReadOnlyList<HuePreviewSubject> Build(UltimaClient client)
        {
            return
            [
                Wearable(client, "Cloth (robe)", 0x1F03),
                Wearable(client, "Cloth (cloak)", 0x1515),
                Wearable(client, "Cloth (shirt)", 0x1517),
                Wearable(client, "Metal (platemail)", 0x1415),
                Wearable(client, "Leather (tunic)", 0x13CC),
                Wearable(client, "Hair (long)", 0x203C),
                new HuePreviewSubject("Skin (human)", -1, 0x000C, 400),
            ];
        }

        /// <summary>The paperdoll gump and body animation an item is drawn with, or -1.</summary>
        public static (int GumpId, int BodyId) WornAppearance(UltimaClient client, int itemId)
        {
            if (itemId < 0 || client.TileData.ItemTable == null || itemId >= client.TileData.ItemTable.Length)
            {
                return (-1, -1);
            }

            int animation = client.TileData.ItemTable[itemId].Animation;
            if (animation <= 0)
            {
                return (-1, -1);
            }

            return (_maleGumpOffset + animation, animation);
        }

        /// <summary>True when the item's tiledata says only its grey pixels take a hue.</summary>
        public static bool IsPartialHue(UltimaClient client, int itemId)
        {
            return itemId >= 0
                && client.TileData.ItemTable != null
                && itemId < client.TileData.ItemTable.Length
                && (client.TileData.ItemTable[itemId].Flags & TileFlag.PartialHue) != 0;
        }

        private static HuePreviewSubject Wearable(UltimaClient client, string name, int itemId)
        {
            (int gumpId, int bodyId) = WornAppearance(client, itemId);
            return new HuePreviewSubject(name, itemId, gumpId, bodyId);
        }
    }
}
