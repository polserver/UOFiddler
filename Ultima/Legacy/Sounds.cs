
using System;

namespace Ultima
{
    [Obsolete("Use UltimaClient.Sounds (ISoundStore) of the client you work with.")]
    public static class Sounds
    {
        /// <summary>
        /// Reads Sounds and def
        /// </summary>
        public static void Initialize()
        {
            UltimaClient.Default.Sounds.Initialize();
        }

        /// <summary>
        /// Returns <see cref="UoSound"/> of ID
        /// </summary>
        /// <param name="soundId"></param>
        /// <returns></returns>
        public static UoSound GetSound(int soundId)
        {
            return UltimaClient.Default.Sounds.GetSound(soundId);
        }

        /// <summary>
        /// Returns <see cref="UoSound"/> of ID with bool translated in .def
        /// </summary>
        /// <param name="soundId"></param>
        /// <param name="translated"></param>
        /// <returns></returns>
        public static UoSound GetSound(int soundId, out bool translated)
        {
            return UltimaClient.Default.Sounds.GetSound(soundId, out translated);
        }

        /// <summary>
        /// Returns Sound name and tests if valid
        /// </summary>
        /// <param name="soundId"></param>
        /// <param name="name"></param>
        /// <param name="translated"></param>
        /// <returns></returns>
        public static bool IsValidSound(int soundId, out string name, out bool translated)
        {
            return UltimaClient.Default.Sounds.IsValidSound(soundId, out name, out translated);
        }

        /// <summary>
        /// Returns length of SoundID
        /// </summary>
        /// <param name="soundId"></param>
        /// <returns></returns>
        public static double GetSoundLength(int soundId)
        {
            return UltimaClient.Default.Sounds.GetSoundLength(soundId);
        }

        public static void Add(int id, string name, string file)
        {
            UltimaClient.Default.Sounds.Add(id, name, file);
        }

        public static void Remove(int id)
        {
            UltimaClient.Default.Sounds.Remove(id);
        }

        public static void Save(string path)
        {
            UltimaClient.Default.Sounds.Save(path);
        }

        public static void SaveSoundListToCsv(string fileName, int soundIdOffset = 0)
        {
            UltimaClient.Default.Sounds.SaveSoundListToCsv(fileName, soundIdOffset);
        }

        public static bool IsRemovedSound(int soundId)
        {
            return UltimaClient.Default.Sounds.IsRemovedSound(soundId);
        }

    }
}
