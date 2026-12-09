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

using System.Drawing;
using System.Threading.Tasks;
using Ultima.Tests.Fixtures;
using static Ultima.Tests.Synthetic.TextureStoreTests;

namespace Ultima.Tests.Legacy
{
    [NotInParallel(TestClient.StaticsKey)]
    public class TextureForwarderTests
    {
        [Test]
        public async Task Set_default_switches_what_the_static_class_sees()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteTextures(dir, 20);
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            UltimaClient.SetDefault(client);
            try
            {
                Bitmap bmp = Textures.GetTexture(0, out bool patched);
                await Assert.That(Pixels.Format(Pixels.Read(bmp))).IsEqualTo(Decoded(64, 20));
                await Assert.That(patched).IsFalse();
                await Assert.That(Textures.GetIdxLength()).IsEqualTo(3);
                Textures.Remove(2);
                await Assert.That(Textures.ModifiedCount).IsEqualTo(1);
                await Assert.That(client.Textures.IsModified(2)).IsTrue();
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            await Assert.That(Textures.ModifiedCount).IsEqualTo(previous.Textures.ModifiedCount);
            await Assert.That(client.Textures.ModifiedCount).IsEqualTo(1);
        }
    }
}
