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
using static Ultima.Tests.Synthetic.MultiMapStoreTests;

namespace Ultima.Tests.Legacy
{
    [NotInParallel(TestClient.StaticsKey)]
    public class MultiMapForwarderTests
    {
        [Test]
        public async Task Set_default_switches_what_the_static_class_sees()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("multimap.rle", MultiMapFile(5));
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            UltimaClient.SetDefault(client);
            try
            {
                using Bitmap bmp = MultiMap.GetMultiMap();
                await Assert.That(Format(bmp)).IsEqualTo(Pixels.Format(Expected(5)));
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            using Bitmap viaPrevious = MultiMap.GetMultiMap();
            using Bitmap direct = previous.MultiMaps.GetMultiMap();
            await Assert.That(viaPrevious == null).IsEqualTo(direct == null);
        }
    }
}
