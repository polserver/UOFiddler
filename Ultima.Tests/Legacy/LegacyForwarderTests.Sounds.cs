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
using static Ultima.Tests.Synthetic.SoundStoreTests;

namespace Ultima.Tests.Legacy
{
    [NotInParallel(TestClient.StaticsKey)]
    public class SoundForwarderTests
    {
        [Test]
        public async Task Set_default_switches_what_the_static_class_sees()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteSounds(dir, "oink", 9);
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            UltimaClient.SetDefault(client);
            try
            {
                await Assert.That(Sounds.GetSound(1).Name).IsEqualTo("oink");
                Sounds.Remove(1);
                await Assert.That(client.Sounds.IsRemovedSound(1)).IsTrue();
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            await Assert.That(client.Sounds.IsRemovedSound(1)).IsTrue();
            await Assert.That(Sounds.IsRemovedSound(1)).IsEqualTo(previous.Sounds.IsRemovedSound(1));
        }
    }
}
