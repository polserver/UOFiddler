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
    /// One line of gump.def: the gump drawn instead of <see cref="OldId"/>, and its hue.
    /// </summary>
    public class GumpTableEntry
    {
        public int OldId { get; }
        public int NewId { get; }
        public int NewHue { get; }

        public GumpTableEntry(int oldId, int newId, int newHue)
        {
            OldId = oldId;
            NewId = newId;
            NewHue = newHue;
        }
    }
}
