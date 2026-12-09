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

using System;
using System.Collections.Generic;

namespace Ultima
{
    /// <summary>
    /// The <c>mobtypes.txt</c> of <see cref="UltimaClient.Default"/>; see <see cref="MobTypeStore"/>.
    /// </summary>
    [Obsolete("Use UltimaClient.MobTypes (IMobTypeStore) of the client you work with.")]
    public static class MobTypes
    {
        public const int MaxBody = MobTypeStore.MaxBody;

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

        public static int GetActionCount(MobType type) => MobTypeStore.GetActionCount(type);

        public static int GetIdxStride(MobType type) => MobTypeStore.GetIdxStride(type);

        public static IEnumerable<int> GetDefinedBodies()
        {
            return UltimaClient.Default.MobTypes.GetDefinedBodies();
        }
    }
}
