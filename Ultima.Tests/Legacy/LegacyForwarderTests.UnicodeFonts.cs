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
    public class UnicodeFontForwarderTests
    {
        [Test]
        public async Task Set_default_switches_what_the_static_class_sees()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("unifont.mul", UnicodeFontFixture.Build(5));
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            UltimaClient.SetDefault(client);
            try
            {
                await Assert.That(UnicodeFonts.Fonts).IsSameReferenceAs(client.UnicodeFonts.Fonts);
                await Assert.That(UnicodeFonts.Fonts[0].Chars[0x41].XOffset).IsEqualTo(UnicodeFontFixture.XOffset(5, 0x41));
                UnicodeFonts.Fonts[0].Chars[0x41].XOffset = 9;
                await Assert.That(client.UnicodeFonts.Fonts[0].Chars[0x41].XOffset).IsEqualTo((sbyte)9);
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            await Assert.That(UnicodeFonts.Fonts).IsSameReferenceAs(previous.UnicodeFonts.Fonts);
            await Assert.That(UnicodeFonts.Fonts).IsNotSameReferenceAs(client.UnicodeFonts.Fonts);
        }
    }
}
