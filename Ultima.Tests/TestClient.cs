/***************************************************************************
 *
 * $Author: Turley
 *
 * "THE BEER-WARE LICENSE"
 * As long as you retain this notice you can do whatever you want with
 * this stuff. If you meet me some day, and you think
 * this stuff is worth it, you can buy me a beer in return.
 *
 ***************************************************************************/

using System.Collections.Generic;
using System.Linq;

namespace Ultima.Tests
{
    /// <summary>
    /// Points the SDK's process-wide state at one directory. Every test that touches the static SDK
    /// classes must be marked <c>[NotInParallel(TestClient.StaticsKey)]</c> and call
    /// <see cref="PointAt"/> itself, then reload the classes it reads.
    /// </summary>
    public static class TestClient
    {
        public const string StaticsKey = "UltimaStatics";

        public static void PointAt(string directory)
        {
            // SetMulPath keeps entries that already hold an absolute path, so clear them all first.
            List<string> keys = Files.MulPath.Keys.ToList();
            foreach (string key in keys)
            {
                Files.MulPath[key] = string.Empty;
            }

            Files.SetMulPath(directory);
            Verdata.Initialize();
        }
    }
}
