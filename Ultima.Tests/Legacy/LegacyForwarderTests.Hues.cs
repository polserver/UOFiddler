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

// Pins the [Obsolete] default-client API; this file goes away with Ultima/Legacy/.
#pragma warning disable CS0618

using System.Threading.Tasks;
using Ultima.Tests.Fixtures;
using static Ultima.Tests.Synthetic.HueStoreTests;

namespace Ultima.Tests.Legacy
{
    [NotInParallel(TestClient.StaticsKey)]
    public class HueForwarderTests
    {
        [Test]
        public async Task Set_default_switches_what_hues_returns_without_a_reload()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            firstDir.Write("hues.mul", Build("A", 1));
            secondDir.Write("hues.mul", Build("B", 1));

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            UltimaClient previous = UltimaClient.Default;
            try
            {
                UltimaClient.SetDefault(first);
                await Assert.That(Hues.List).IsSameReferenceAs(first.Hues.List);
                await Assert.That(Hues.GetHue(2).Name).IsEqualTo("A2");

                UltimaClient.SetDefault(second);
                await Assert.That(Hues.List).IsSameReferenceAs(second.Hues.List);
                await Assert.That(Hues.GetHue(2).Name).IsEqualTo("B2");
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }
        }
    }
}
