/***************************************************************************
 *
 * "THE BEER-WARE LICENSE"
 * As long as you retain this notice you can do whatever you want with
 * this stuff. If we meet some day, and you think this stuff is worth it,
 * you can buy me a beer in return.
 *
 ***************************************************************************/

using System.Collections.Generic;
using UoFiddler.Plugin.MultiEditor.Model;

namespace UoFiddler.Plugin.MultiEditor.Editing
{
    /// <summary>
    /// The editor's own copy of the last copied tiles, shared by every document of one editor so a copy in
    /// one tab pastes into another. It goes with the editor when the profile session ends.
    /// </summary>
    internal sealed class EditorClipboard
    {
        /// <summary>The copied tiles, relative to their lowest X, Y and Z; null before the first copy.</summary>
        public List<ClipboardTile> Tiles { get; set; }
    }
}
