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
using static Ultima.Tests.Synthetic.UltimaClientReloadTests;

namespace Ultima.Tests.Legacy
{
    [NotInParallel(TestClient.StaticsKey)]
    public class UltimaClientReloadForwarderTests
    {
        [Test]
        public async Task Reloading_a_second_client_leaves_the_default_client_alone()
        {
            using SyntheticDirectory defaultDir = new SyntheticDirectory();
            using SyntheticDirectory otherDir = new SyntheticDirectory();
            defaultDir.Write("radarcol.mul", RadarColFixture.Build(0x4004));
            otherDir.Write("radarcol.mul", RadarColFixture.Build(0x4004));

            using UltimaClient defaultClient = Open(defaultDir);
            using UltimaClient other = Open(otherDir);
            UltimaClient previous = UltimaClient.Default;
            try
            {
                UltimaClient.SetDefault(defaultClient);
                await Assert.That(defaultClient.RadarColors.Colors.Length).IsEqualTo(0x4004);
                await Assert.That(other.RadarColors.Colors.Length).IsEqualTo(0x4004);

                defaultDir.Write("radarcol.mul", RadarColFixture.Build(0x4010));
                otherDir.Write("radarcol.mul", RadarColFixture.Build(0x4010));
                other.Reload(new[] { ClientData.RadarColors });

                await Assert.That(other.RadarColors.Colors.Length).IsEqualTo(0x4010);
                await Assert.That(defaultClient.RadarColors.Colors.Length).IsEqualTo(0x4004);
                await Assert.That(RadarCol.Colors.Length).IsEqualTo(0x4004);
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }
        }
    }
}
