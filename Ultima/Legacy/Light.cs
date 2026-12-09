using System;
using System.Drawing;

namespace Ultima
{
    [Obsolete("Use UltimaClient.Light (ILightStore) of the client you work with.")]
    public sealed class Light
    {
        /// <summary>
        /// ReReads light.mul
        /// </summary>
        public static void Reload()
        {
            UltimaClient.Default.Light.Reload();
        }

        /// <summary>
        /// Gets count of defined lights
        /// </summary>
        /// <returns></returns>
        public static int GetCount()
        {
            return UltimaClient.Default.Light.GetCount();
        }

        /// <summary>
        /// Tests if given index is valid
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public static bool TestLight(int index)
        {
            return UltimaClient.Default.Light.TestLight(index);
        }

        /// <summary>
        /// Removes Light
        /// </summary>
        /// <param name="index"></param>
        public static void Remove(int index)
        {
            UltimaClient.Default.Light.Remove(index);
        }

        /// <summary>
        /// Replaces Light
        /// </summary>
        /// <param name="index"></param>
        /// <param name="bmp"></param>
        public static void Replace(int index, Bitmap bmp)
        {
            UltimaClient.Default.Light.Replace(index, bmp);
        }

        public static byte[] GetRawLight(int index, out int width, out int height)
        {
            return UltimaClient.Default.Light.GetRawLight(index, out width, out height);
        }

        /// <summary>
        /// Returns Bitmap of given index
        /// </summary>
        /// <param name="index"></param>
        /// <returns></returns>
        public static Bitmap GetLight(int index)
        {
            return UltimaClient.Default.Light.GetLight(index);
        }

        public static void Save(string path)
        {
            UltimaClient.Default.Light.Save(path);
        }
    }
}
