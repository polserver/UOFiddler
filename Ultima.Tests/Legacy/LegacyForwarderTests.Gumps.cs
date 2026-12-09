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
using static Ultima.Tests.Synthetic.GumpStoreTests;

namespace Ultima.Tests.Legacy
{
    [NotInParallel(TestClient.StaticsKey)]
    public class GumpForwarderTests
    {
        [Test]
        public async Task Set_default_switches_what_the_static_class_sees()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteGumps(dir, 20);
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            UltimaClient.SetDefault(client);
            try
            {
                await Assert.That(Format(Gumps.GetGump(1))).IsEqualTo(Expected(20));
                Gumps.RemoveGump(1);
                await Assert.That(client.Gumps.IsValidIndex(1)).IsFalse();
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            await Assert.That(Gumps.IsValidIndex(1)).IsEqualTo(previous.Gumps.IsValidIndex(1));
            await Assert.That(Gumps.ModifiedCount).IsEqualTo(previous.Gumps.ModifiedCount);
            await Assert.That(client.Gumps.IsValidIndex(1)).IsFalse();
        }
    }
}
