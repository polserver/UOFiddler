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

namespace Ultima.Hues
{
    /// <summary>
    /// The hues of one client (hues.mul).
    /// </summary>
    public interface IHueStore
    {
        /// <summary>
        /// The 3000 hue slots; slots past the end of the file are placeholders.
        /// </summary>
        Hue[] List { get; }

        /// <summary>
        /// Re-reads hues.mul.
        /// </summary>
        void Initialize();

        /// <summary>
        /// Writes hues.mul into <paramref name="path"/>.
        /// </summary>
        void Save(string path);

        /// <summary>
        /// Writes every hue's id (hex) and name to <paramref name="fileName"/>.
        /// </summary>
        void ExportHueList(string fileName);

        /// <summary>
        /// The hue at <paramref name="index"/> (flag bits ignored), or hue 0 when out of range.
        /// </summary>
        Hue GetHue(int index);
    }
}
