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
using static Ultima.Tests.Synthetic.AnimationEditStoreTests;

namespace Ultima.Tests.Legacy
{
    [NotInParallel(TestClient.StaticsKey)]
    public class AnimationEditForwarderTests
    {
        [Test]
        public async Task Set_default_switches_what_the_static_class_sees()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Set set = new Set(6);
            set.Write(dir);
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            AnimIdx loaded = client.AnimationEdit.GetAnimation(1, 1, 0, 0);
            loaded.RemoveFrame(1);

            UltimaClient.SetDefault(client);
            try
            {
                // no reload: the static class sees the store with its edits
                await Assert.That(AnimationEdit.GetAnimation(1, 1, 0, 0)).IsSameReferenceAs(loaded);
                await Assert.That(AnimationEdit.IsActionDefined(1, 1, 2)).IsTrue();
                AnimationEdit.GetAnimation(1, 1, 2, 0).ClearFrames();
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            await Assert.That(client.AnimationEdit.IsActionDefined(1, 1, 2)).IsFalse();
        }
    }
}
