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

using System.Collections.Generic;
using System.Threading.Tasks;
using Ultima.Tests.Fixtures;
using static Ultima.Tests.Synthetic.UoaDesignFileTests;

namespace Ultima.Tests.Legacy
{
    [NotInParallel(TestClient.StaticsKey)]
    public class UoaDesignFileForwarderTests
    {
        [Test]
        public async Task A_design_loaded_with_a_client_uses_that_clients_art_whatever_the_default_is()
        {
            using SyntheticDirectory classicDir = new SyntheticDirectory();
            using SyntheticDirectory highSeasDir = new SyntheticDirectory();
            WriteClient(classicDir, false);
            WriteClient(highSeasDir, true);
            classicDir.Write("design.uoa", OneItemDesign(BeyondClassic));

            using UltimaClient classic = new UltimaClient(ClientFiles.FromDirectory(classicDir.Path));
            using UltimaClient highSeas = new UltimaClient(ClientFiles.FromDirectory(highSeasDir.Path));
            List<UoaDesign> designs = UoaDesignFile.ReadHeaders(classicDir.FilePath("design.uoa"));
            await Assert.That(designs.Count).IsEqualTo(1);

            UltimaClient previous = UltimaClient.Default;
            try
            {
                UltimaClient.SetDefault(classic);
                MultiComponentList viaHighSeas = UoaDesignFile.Load(highSeas, designs[0]);
                MultiComponentList viaDefault = UoaDesignFile.Load(designs[0]);
                UltimaClient.SetDefault(highSeas);
                MultiComponentList viaClassic = UoaDesignFile.Load(classic, designs[0]);

                await Assert.That(viaHighSeas.Tiles[0][0][0].Id).IsEqualTo(BeyondClassic);
                await Assert.That(viaClassic.Tiles[0][0][0].Id).IsEqualTo((ushort)0);
                // Without a client the list follows the default of the time it was built under.
                await Assert.That(viaDefault.Tiles[0][0][0].Id).IsEqualTo((ushort)0);
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }
        }
    }
}
