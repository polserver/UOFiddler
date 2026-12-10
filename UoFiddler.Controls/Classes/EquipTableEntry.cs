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

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// One line of equipconv.def: the gump, hue and animation an equipment animation is converted to.
    /// </summary>
    public class EquipTableEntry
    {
        public int NewId { get; }
        public int NewHue { get; }
        public int NewAnim { get; }

        public EquipTableEntry(int newId, int newHue, int newAnim)
        {
            NewId = newId;
            NewHue = newHue;
            NewAnim = newAnim;
        }
    }
}
