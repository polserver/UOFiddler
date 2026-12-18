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
    /// The ASCII fonts of one client.
    /// </summary>
    public interface IAsciiFontStore
    {
        /// <summary>
        /// The ten fonts, edited in place; an entry is null when the client has no fonts.
        /// </summary>
        AsciiFont[] Fonts { get; }

        /// <summary>
        /// ReReads fonts.mul
        /// </summary>
        void Initialize();

        void Save(string fileName);

        UoImage DrawText(int fontId, string text);
    }
}
