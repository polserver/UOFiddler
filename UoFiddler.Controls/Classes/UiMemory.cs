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
    /// UI choices remembered for the profile session and shared by tabs that have nothing else in common. Not saved:
    /// a new session starts empty. State only one owner uses stays on that owner.
    /// </summary>
    public sealed class UiMemory
    {
        /// <summary>
        /// Folder of the last sprite sheet saved or opened, shared by the Items and Animations sheet dialogs so an
        /// import starts where the export went. Null until a sheet has been saved or opened.
        /// </summary>
        public string SpriteSheetFolder { get; set; }

        /// <summary>
        /// Folder the Map and Statics Copy dialog last read a source map from, so reopening the dialog starts
        /// there. Null until a folder has been chosen in it.
        /// </summary>
        public string MapCopyFolder { get; set; }

        /// <summary>
        /// <see cref="SpriteSheetFolder"/>, or <paramref name="outputPath"/> (the profile's output path) until a
        /// sheet has been saved or opened.
        /// </summary>
        public string GetSpriteSheetFolder(string outputPath)
        {
            return string.IsNullOrEmpty(SpriteSheetFolder) ? outputPath : SpriteSheetFolder;
        }
    }
}
