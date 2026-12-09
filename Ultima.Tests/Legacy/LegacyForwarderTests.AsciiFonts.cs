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
    public class AsciiFontForwarderTests
    {
        [Test]
        public async Task Set_default_switches_what_the_static_class_sees()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("fonts.mul", AsciiFontFixture.Build(60));
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            UltimaClient.SetDefault(client);
            try
            {
                await Assert.That(AsciiText.Fonts).IsSameReferenceAs(client.AsciiFonts.Fonts);
                await Assert.That(AsciiText.Fonts[5].Header).IsEqualTo((byte)65);
                AsciiText.Fonts[5].ReplaceCharacter(0, Pixels.Create(1, 1, new ushort[] { 0x8005 }));
                await Assert.That(client.AsciiFonts.Fonts[5].Characters[0].Width).IsEqualTo(1);
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            await Assert.That(AsciiText.Fonts).IsSameReferenceAs(previous.AsciiFonts.Fonts);
            await Assert.That(AsciiText.Fonts).IsNotSameReferenceAs(client.AsciiFonts.Fonts);
        }
    }
}
