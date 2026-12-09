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

namespace Ultima.Tests
{
    /// <summary>
    /// Shared test settings. Tests that touch process-wide SDK state (the default client and
    /// the static classes that follow it), and the golden tests, which share one client between
    /// their sections, are marked <c>[NotInParallel(TestClient.StaticsKey)]</c>.
    /// </summary>
    public static class TestClient
    {
        public const string StaticsKey = "UltimaStatics";
    }
}
