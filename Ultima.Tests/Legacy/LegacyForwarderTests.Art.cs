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
using static Ultima.Tests.Synthetic.ArtStoreTests;

namespace Ultima.Tests.Legacy
{
    [NotInParallel(TestClient.StaticsKey)]
    public class ArtForwarderTests
    {
        [Test]
        public async Task The_static_save_reports_progress_through_the_file_save_event()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            Write(firstDir, ArtFixture.ClassicSlots, 1);

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            int events = 0;
            FileSaveHandler handler = () => ++events;

            UltimaClient previous = UltimaClient.Default;
            Files.FileSaveEvent += handler;
            try
            {
                // The store alone raises nothing.
                first.Art.Save(firstDir.Output);
                await Assert.That(events).IsEqualTo(0);

                UltimaClient.SetDefault(first);
                Art.Save(firstDir.Output);
                await Assert.That(events).IsEqualTo(ArtFixture.ClassicSlots);
            }
            finally
            {
                Files.FileSaveEvent -= handler;
                UltimaClient.SetDefault(previous);
            }
        }

        [Test]
        public async Task Set_default_switches_what_art_returns_without_a_reload()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Write(firstDir, ArtFixture.ClassicSlots, 1);
            Write(secondDir, ArtFixture.HighSeasSlots, 2);

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            UltimaClient previous = UltimaClient.Default;
            try
            {
                UltimaClient.SetDefault(first);
                await Assert.That(Art.IsUOAHS()).IsFalse();
                await Assert.That(Pixels.Format(Pixels.Read(Art.GetLand(3)))).IsEqualTo(LandPixels(1));
                Art.Modified = true;

                UltimaClient.SetDefault(second);
                await Assert.That(Art.IsUOAHS()).IsTrue();
                await Assert.That(Pixels.Format(Pixels.Read(Art.GetStatic(7)))).IsEqualTo(StaticPixels(2));
                await Assert.That(Art.Modified).IsFalse();
                await Assert.That(first.Art.Modified).IsTrue();
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }
        }
    }
}
