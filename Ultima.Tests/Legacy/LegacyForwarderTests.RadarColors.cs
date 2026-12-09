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

namespace Ultima.Tests.Legacy
{
    [NotInParallel(TestClient.StaticsKey)]
    public class RadarColorForwarderTests
    {
        [Test]
        public async Task Set_default_switches_what_radar_col_returns_without_a_reload()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            firstDir.Write("radarcol.mul", RadarColFixture.Build(0x4010));
            secondDir.Write("radarcol.mul", RadarColFixture.Build(0x4004));

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            UltimaClient previous = UltimaClient.Default;
            try
            {
                UltimaClient.SetDefault(first);
                await Assert.That(RadarCol.Colors).IsSameReferenceAs(first.RadarColors.Colors);
                await Assert.That(RadarCol.GetItemColor(8)).IsEqualTo(RadarColFixture.Color(0x4008));

                UltimaClient.SetDefault(second);
                await Assert.That(RadarCol.Colors).IsSameReferenceAs(second.RadarColors.Colors);
                await Assert.That(RadarCol.GetItemColor(8)).IsEqualTo((ushort)0);

                RadarCol.SetLandColor(0, 0x7777);
                await Assert.That(second.RadarColors.GetLandColor(0)).IsEqualTo((ushort)0x7777);
                await Assert.That(first.RadarColors.GetLandColor(0)).IsEqualTo(RadarColFixture.Color(0));
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }
        }
    }
}
