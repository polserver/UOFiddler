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
using static Ultima.Tests.Synthetic.StringListTests;

namespace Ultima.Tests.Legacy
{
    [NotInParallel(TestClient.StaticsKey)]
    public class StringListForwarderTests
    {
        [Test]
        public async Task The_constructor_without_a_client_follows_the_default_client()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("cliloc.enu", Cliloc((42, 0, "from the default")));
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            UltimaClient.SetDefault(client);
            try
            {
                StringList list = new StringList("enu", false);
                await Assert.That(list.GetString(42)).IsEqualTo("from the default");
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            await Assert.That(new StringList("enu", false).GetString(42)).IsNull();
        }
    }
}
