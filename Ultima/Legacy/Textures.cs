using System;
using System.Drawing;

namespace Ultima
{
    [Obsolete("Use UltimaClient.Textures (ITextureStore) of the client you work with.")]
    public sealed class Textures
    {
        /// <summary>
        /// ReReads texmaps
        /// </summary>
        public static void Reload()
        {
            UltimaClient.Default.Textures.Reload();
        }

        public static int GetIdxLength()
        {
            return UltimaClient.Default.Textures.GetIdxLength();
        }

        /// <summary>
        /// Removes Texture
        /// </summary>
        /// <param name="index"></param>
        public static void Remove(int index)
        {
            UltimaClient.Default.Textures.Remove(index);
        }

        /// <summary>
        /// Replaces Texture
        /// </summary>
        /// <param name="index"></param>
        /// <param name="bmp"></param>
        /// <exception cref="ArgumentException">Thrown when the bitmap is not 64x64 or 128x128</exception>
        public static void Replace(int index, Bitmap bmp)
        {
            UltimaClient.Default.Textures.Replace(index, bmp);
        }

        /// <summary>
        /// Tests if the Texture at <paramref name="index"/> was replaced or removed since the textures
        /// were loaded or last saved.
        /// </summary>
        public static bool IsModified(int index)
        {
            return UltimaClient.Default.Textures.IsModified(index);
        }

        /// <summary>
        /// Number of Textures edited since the textures were loaded or last saved.
        /// </summary>
        public static int ModifiedCount => UltimaClient.Default.Textures.ModifiedCount;

        /// <summary>
        /// Drops every modified mark without touching the edits themselves.
        /// </summary>
        public static void ClearModified()
        {
            UltimaClient.Default.Textures.ClearModified();
        }

        /// <summary>
        /// Tests if index is valid Texture
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public static bool TestTexture(int index)
        {
            return UltimaClient.Default.Textures.TestTexture(index);
        }

        /// <summary>
        /// Returns Bitmap of Texture
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public static Bitmap GetTexture(int index)
        {
            return UltimaClient.Default.Textures.GetTexture(index);
        }

        /// <summary>
        /// Returns Bitmap of Texture with verdata bool
        /// </summary>
        /// <param name="index"></param>
        /// <param name="patched"></param>
        /// <returns></returns>
        public static Bitmap GetTexture(int index, out bool patched)
        {
            return UltimaClient.Default.Textures.GetTexture(index, out patched);
        }

        public static void Save(string path)
        {
            UltimaClient.Default.Textures.Save(path);
        }
    }
}
