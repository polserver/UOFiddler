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

namespace UoFiddler.Controls.Classes.TabCommands
{
    /// <summary>What a tab exposes to the convention checker and the shortcuts window.</summary>
    public interface ITabCommands
    {
        TabCommandTable Commands { get; }

        /// <summary>False: the tab has no Save button by design.</summary>
        bool SavesFiles { get; }
    }
}
