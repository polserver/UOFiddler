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

namespace Ultima.Sounds
{
    /// <summary>
    /// The sounds of one client install (soundidx.mul / sound.mul or soundLegacyMUL.uop, and sound.def).
    /// </summary>
    public interface ISoundStore : IDisposable
    {
        /// <summary>
        /// Reads Sounds and def
        /// </summary>
        void Initialize();

        /// <summary>
        /// Returns <see cref="UoSound"/> of ID
        /// </summary>
        UoSound GetSound(int soundId);

        /// <summary>
        /// Returns <see cref="UoSound"/> of ID with bool translated in .def
        /// </summary>
        UoSound GetSound(int soundId, out bool translated);

        /// <summary>
        /// Returns Sound name and tests if valid
        /// </summary>
        bool IsValidSound(int soundId, out string name, out bool translated);

        /// <summary>
        /// Returns length of SoundID
        /// </summary>
        double GetSoundLength(int soundId);

        void Add(int id, string name, string file);

        void Remove(int id);

        void Save(string path);

        void SaveSoundListToCsv(string fileName, int soundIdOffset = 0);

        bool IsRemovedSound(int soundId);
    }
}
