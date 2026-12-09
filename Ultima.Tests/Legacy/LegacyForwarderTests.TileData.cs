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
using static Ultima.Tests.Synthetic.TileDataStoreTests;

namespace Ultima.Tests.Legacy
{
    [NotInParallel(TestClient.StaticsKey)]
    public class TileDataForwarderTests
    {
        [Test]
        public async Task Set_default_switches_what_tile_data_returns_without_a_reload()
        {
            using SyntheticDirectory oldDir = new SyntheticDirectory();
            using SyntheticDirectory newDir = new SyntheticDirectory();
            Write(oldDir, false, 2);
            Write(newDir, true, 3);

            using UltimaClient oldClient = Open(oldDir);
            using UltimaClient newClient = Open(newDir);

            UltimaClient previous = UltimaClient.Default;
            try
            {
                UltimaClient.SetDefault(oldClient);
                await Assert.That(TileData.ItemTable).IsSameReferenceAs(oldClient.TileData.ItemTable);
                await Assert.That(TileData.ItemTable.Length).IsEqualTo(64);

                UltimaClient.SetDefault(newClient);
                await Assert.That(TileData.ItemTable).IsSameReferenceAs(newClient.TileData.ItemTable);
                await Assert.That(TileData.LandTable).IsSameReferenceAs(newClient.TileData.LandTable);
                await Assert.That(TileData.HeightTable).IsSameReferenceAs(newClient.TileData.HeightTable);

                // An edit through the static table lands in the default client's data.
                TileData.ItemTable[4].Name = "through the facade";
                await Assert.That(newClient.TileData.ItemTable[4].Name).IsEqualTo("through the facade");
                await Assert.That(oldClient.TileData.ItemTable[4].Name).IsEqualTo("item_4");
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }
        }
    }
}
