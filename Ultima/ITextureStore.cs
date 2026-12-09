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
    /// The textures of one client install (texidx.mul / texmaps.mul).
    /// </summary>
    public interface ITextureStore : IDisposable
    {
        /// <summary>
        /// ReReads texmaps
        /// </summary>
        void Reload();

        int GetIdxLength();

        /// <summary>
        /// Removes Texture
        /// </summary>
        void Remove(int index);

        /// <summary>
        /// Replaces Texture
        /// </summary>
        /// <exception cref="ArgumentException">Thrown when the bitmap is not 64x64 or 128x128</exception>
        void Replace(int index, Bitmap bmp);

        /// <summary>
        /// Tests if the Texture at <paramref name="index"/> was replaced or removed since the textures
        /// were loaded or last saved.
        /// </summary>
        bool IsModified(int index);

        /// <summary>
        /// Number of Textures edited since the textures were loaded or last saved.
        /// </summary>
        int ModifiedCount { get; }

        /// <summary>
        /// Drops every modified mark without touching the edits themselves.
        /// </summary>
        void ClearModified();

        /// <summary>
        /// Tests if index is valid Texture
        /// </summary>
        bool TestTexture(int index);

        /// <summary>
        /// Returns Bitmap of Texture
        /// </summary>
        Bitmap GetTexture(int index);

        /// <summary>
        /// Returns Bitmap of Texture with verdata bool
        /// </summary>
        Bitmap GetTexture(int index, out bool patched);

        void Save(string path);
    }
}
