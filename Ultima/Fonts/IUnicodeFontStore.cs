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

using Ultima.Imaging;

namespace Ultima.Fonts
{
    /// <summary>
    /// The unicode fonts of one client.
    /// </summary>
    public interface IUnicodeFontStore
    {
        /// <summary>
        /// The thirteen fonts, edited in place; an entry is null when the client lacks that file.
        /// </summary>
        UnicodeFont[] Fonts { get; }

        /// <summary>
        /// ReReads unifont*.mul
        /// </summary>
        void Initialize();

        UoImage WriteText(int fontId, string text);

        /// <summary>
        /// Saves a font and returns the file name.
        /// </summary>
        string Save(string path, int fileType);
    }
}
