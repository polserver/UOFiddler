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

using System;
using System.Threading.Tasks;
using Ultima.Tests.Fixtures;
using static Ultima.Tests.Synthetic.UltimaClientTests;

namespace Ultima.Tests.Legacy
{
    [NotInParallel(TestClient.StaticsKey)]
    public class UltimaClientForwarderTests
    {
        [Test]
        public async Task Set_default_switches_what_the_static_classes_see()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteClient(dir, 3);

            ClientOptions options = new ClientOptions { CacheCapacityArt = 7 };
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path), options);
            UltimaClient.SetDefault(client);
            try
            {
                await Assert.That(UltimaClient.Default).IsSameReferenceAs(client);
                await Assert.That(Files.RootDir).IsEqualTo(dir.Path);
                await Assert.That(Files.MulPath).IsSameReferenceAs(client.Files.Paths);
                await Assert.That(Files.GetFilePath(MulName)).IsEqualTo(dir.FilePath(MulName));
                await Assert.That(Files.CacheCapacityArt).IsEqualTo(7);
                await Assert.That(Verdata.Patches.Length).IsEqualTo(1);
                await Assert.That(Verdata.Patches).IsSameReferenceAs(client.Verdata.Patches);

                // The old constructors read from the default client.
                using FileIndex index = new FileIndex(IdxName, MulName, 2, PatchFile);
                await Assert.That(Convert.ToHexString(ReadEntry(index, 0))).IsEqualTo("0303");
                await Assert.That(Convert.ToHexString(ReadEntry(index, 1))).IsEqualTo("6767");
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            await Assert.That(UltimaClient.Default).IsSameReferenceAs(previous);
            await Assert.That(Files.MulPath).IsSameReferenceAs(previous.Files.Paths);
        }
    }
}
