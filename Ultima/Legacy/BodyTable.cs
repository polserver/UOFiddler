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
using System.Collections.Generic;

namespace Ultima
{
    /// <summary>
    /// The body.def entries of <see cref="UltimaClient.Default"/> (see <see cref="BodyTableStore"/>).
    /// </summary>
    [Obsolete("Use UltimaClient.BodyTable (IBodyTableStore) of the client you work with.")]
    public sealed class BodyTable
    {
        public static Dictionary<int, BodyTableEntry> Entries => UltimaClient.Default.BodyTable.Entries;

        public static void Initialize()
        {
            UltimaClient.Default.BodyTable.Initialize();
        }
    }
}
