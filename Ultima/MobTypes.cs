/***************************************************************************
 *
 * $Author: UOFiddler Contributors
 *
 * "THE BEER-WARE LICENSE"
 * As long as you retain this notice you can do whatever you want with
 * this stuff. If we meet some day, and you think this stuff is worth it,
 * you can buy me a beer in return.
 *
 ***************************************************************************/

using System.Collections.Generic;

namespace Ultima
{
    public enum MobType
    {
        Monster = 0,
        Sea = 1,
        Animal = 2,
        Human = 3,
        Equipment = 4
    }

    /// <summary>
    /// Single source of truth for <c>mobtypes.txt</c>.
    ///
    /// The client uses this file (when present) to decide a body's category
    /// (MONSTER / ANIMAL / SEA_MONSTER / HUMAN / EQUIPMENT) and per-body
    /// optional-action flags. Without it, UOFiddler falls back to the
    /// historical body-id range convention (0–199 = monster, 200–399 = animal,
    /// 400+ = human/equipment).
    /// The file is read per client by <see cref="MobTypeStore"/>; this class forwards to
    /// <see cref="UltimaClient.Default"/> and holds the per-category action counts, which need no client.
    /// </summary>
    public static class MobTypes
    {
        public const int MaxBody = 2047;

        // Action counts per category. Equipment composites onto a humanoid so
        // shares the human action set size.
        private static readonly int[] _actionCounts = { 22, 9, 13, 35, 35 };

        public static bool IsLoaded => UltimaClient.Default.MobTypes.IsLoaded;

        public static void Reload()
        {
            UltimaClient.Default.MobTypes.Reload();
        }

        public static bool TryGet(int body, out MobType type, out uint flags)
        {
            return UltimaClient.Default.MobTypes.TryGet(body, out type, out flags);
        }

        /// <summary>
        /// Returns the mobtype for a body, or <see cref="MobType.Monster"/> if
        /// the body has no entry (per user-confirmed plan choice).
        /// </summary>
        public static MobType GetTypeOrDefault(int body)
        {
            return UltimaClient.Default.MobTypes.GetTypeOrDefault(body);
        }

        public static uint GetFlags(int body)
        {
            return UltimaClient.Default.MobTypes.GetFlags(body);
        }

        public static int GetActionCount(MobType type)
        {
            int idx = (int)type;
            return (uint)idx < _actionCounts.Length ? _actionCounts[idx] : 22;
        }

        /// <summary>
        /// idx records per body for a given category (5 directions × action count).
        /// </summary>
        public static int GetIdxStride(MobType type)
        {
            return GetActionCount(type) * 5;
        }

        public static IEnumerable<int> GetDefinedBodies()
        {
            return UltimaClient.Default.MobTypes.GetDefinedBodies();
        }
    }
}
