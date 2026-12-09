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
using static Ultima.Tests.Synthetic.LightStoreTests;

namespace Ultima.Tests.Legacy
{
    [NotInParallel(TestClient.StaticsKey)]
    public class LightForwarderTests
    {
        [Test]
        public async Task Set_default_switches_what_the_static_class_sees()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteLights(dir, -12);
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            UltimaClient.SetDefault(client);
            try
            {
                await Assert.That(FirstPixel(Light.GetLight(0))).IsEqualTo(LightFixture.Pixel(-12));
                Light.Remove(0);
                await Assert.That(client.Light.TestLight(0)).IsFalse();
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            await Assert.That(Light.TestLight(0)).IsEqualTo(previous.Light.TestLight(0));
            await Assert.That(client.Light.TestLight(0)).IsFalse();
        }
    }
}
