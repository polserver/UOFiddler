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
using System.Drawing;

namespace Ultima
{
    /// <summary>
    /// The lights of one client install (lightidx.mul / light.mul).
    /// </summary>
    public interface ILightStore : IDisposable
    {
        /// <summary>
        /// ReReads light.mul
        /// </summary>
        void Reload();

        /// <summary>
        /// Gets count of defined lights
        /// </summary>
        int GetCount();

        /// <summary>
        /// Tests if given index is valid
        /// </summary>
        bool TestLight(int index);

        /// <summary>
        /// Removes Light
        /// </summary>
        void Remove(int index);

        /// <summary>
        /// Replaces Light
        /// </summary>
        void Replace(int index, Bitmap bmp);

        byte[] GetRawLight(int index, out int width, out int height);

        /// <summary>
        /// Returns Bitmap of given index
        /// </summary>
        Bitmap GetLight(int index);

        void Save(string path);
    }
}
