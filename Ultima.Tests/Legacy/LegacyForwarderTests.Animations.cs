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
using static Ultima.Tests.Synthetic.AnimationStoreTests;

namespace Ultima.Tests.Legacy
{
    [NotInParallel(TestClient.StaticsKey)]
    public class AnimationForwarderTests
    {
        [Test]
        public async Task Set_default_switches_what_the_static_class_sees()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            MulSet set = new MulSet(5);
            set.Write(dir);
            WriteDefs(dir);
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            AnimationFrame[] loaded = Get(client.Animations, 1, 0, 0);
            int hue = 0;

            UltimaClient.SetDefault(client);
            try
            {
                // no reload: the static class reads the store as it is, cache included
                await Assert.That(Animations.GetAnimation(1, 0, 0, ref hue, true, false)).IsSameReferenceAs(loaded);
                await Assert.That(Animations.GetFileName(10)).IsEqualTo("anim2.mul");
                await Assert.That(Animations.IsActionDefined(1, 1, 0)).IsTrue();
                await Assert.That(Animations.GetAnimLength(1, 1)).IsEqualTo(22);
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            await Assert.That(client.Animations.GetFileName(10)).IsEqualTo("anim2.mul");
        }
    }
}
