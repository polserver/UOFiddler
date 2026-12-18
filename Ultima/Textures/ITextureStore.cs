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
using Ultima.Imaging;

namespace Ultima.Textures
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
        /// Replaces Texture. The store freezes the image: the caller gives up write access.
        /// </summary>
        /// <exception cref="ArgumentException">Thrown when the image is not Argb1555 or not 64x64 or 128x128</exception>
        void Replace(int index, UoImage image);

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
        /// Returns the frozen image of the Texture
        /// </summary>
        UoImage GetTexture(int index);

        /// <summary>
        /// Returns the frozen image of the Texture with verdata bool
        /// </summary>
        UoImage GetTexture(int index, out bool patched);

        void Save(string path);
    }
}
