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
using static Ultima.Tests.Synthetic.AnimdataStoreTests;

namespace Ultima.Tests.Legacy
{
    [NotInParallel(TestClient.StaticsKey)]
    public class AnimdataForwarderTests
    {
        [Test]
        public async Task Set_default_switches_what_the_static_class_sees()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteAnimdata(dir, 70);
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            UltimaClient.SetDefault(client);
            try
            {
                await Assert.That(Animdata.AnimData).IsSameReferenceAs(client.Animdata.AnimData);
                await Assert.That(Animdata.SlotCount).IsEqualTo(8);
                await Assert.That(Animdata.GetAnimData(0).Unknown).IsEqualTo((byte)71);

                Dictionary<int, AnimdataEntry> replacement = new Dictionary<int, AnimdataEntry>();
                Animdata.AnimData = replacement;
                await Assert.That(client.Animdata.AnimData).IsSameReferenceAs(replacement);
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            await Assert.That(Animdata.AnimData).IsSameReferenceAs(previous.Animdata.AnimData);
        }
    }
}
