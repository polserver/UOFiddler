// /***************************************************************************
//  *
//  * $Author: Turley
//  *
//  * "THE BEER-WARE LICENSE"
//  * As long as you retain this notice you can do whatever you want with
//  * this stuff. If we meet some day, and you think this stuff is worth it,
//  * you can buy me a beer in return.
//  *
//  ***************************************************************************/

using System;

namespace Ultima.Helpers
{
    public sealed class MapHelper
    {
        /// <summary>
        /// Checks if map1.mul exists and sets <see cref="Ultima.Map"/>
        /// </summary>
        [Obsolete("Use MapHelper.CheckForNewMapSize(UltimaClient).")]
        public static void CheckForNewMapSize()
        {
            CheckForNewMapSize(UltimaClient.Default);
        }

        /// <summary>
        /// Checks if <paramref name="client"/> has a map1 and points its Trammel at it
        /// (<see cref="MapStore.CheckForNewMapSize"/>).
        /// </summary>
        public static void CheckForNewMapSize(UltimaClient client)
        {
            ArgumentNullException.ThrowIfNull(client);

            client.Maps.CheckForNewMapSize();
        }
    }
}