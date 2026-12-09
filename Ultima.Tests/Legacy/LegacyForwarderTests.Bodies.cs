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
using static Ultima.Tests.Synthetic.BodyStoreTests;

namespace Ultima.Tests.Legacy
{
    [NotInParallel(TestClient.StaticsKey)]
    public class BodyForwarderTests
    {
        [Test]
        public async Task Set_default_switches_what_the_static_classes_see()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteSecond(dir);
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            await Assert.That(client.MobTypes.IsLoaded).IsTrue();

            UltimaClient.SetDefault(client);
            try
            {
                int body = 10;
                await Assert.That(BodyConverter.Convert(ref body)).IsEqualTo(3);
                await Assert.That(BodyConverter.Table2).IsSameReferenceAs(client.BodyConverter.Table2);
                await Assert.That(BodyConverter.GetTrueBody(3, 8)).IsEqualTo(10);
                await Assert.That(BodyTable.Entries).IsSameReferenceAs(client.BodyTable.Entries);
                await Assert.That(MobTypes.GetTypeOrDefault(1)).IsEqualTo(MobType.Sea);
                await Assert.That(MobTypes.TryGet(1, out MobType _, out uint flags)).IsTrue();
                await Assert.That(flags).IsEqualTo(0x4u);
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            await Assert.That(BodyTable.Entries).IsSameReferenceAs(previous.BodyTable.Entries);
        }
    }
}
