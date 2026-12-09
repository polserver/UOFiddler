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

using System;
using System.Drawing;
using System.Threading.Tasks;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    [NotInParallel(TestClient.StaticsKey)]
    public class TextureStoreTests
    {
        private static void WriteTextures(SyntheticDirectory dir, int seed)
        {
            MulEntry[] slots =
            {
                new MulEntry(TextureFixture.Payload(TextureFixture.Raw(64, seed)), TextureFixture.Extra(64)),
                null,
                new MulEntry(TextureFixture.Payload(TextureFixture.Raw(128, seed + 1)), TextureFixture.Extra(128))
            };
            MulFixture.Write(dir, "texidx.mul", "texmaps.mul", slots, 0, 0, 0);
        }

        private static string Decoded(int size, int seed)
        {
            return Pixels.Format(TextureFixture.Decoded(TextureFixture.Raw(size, seed)));
        }

        [Test]
        public async Task Two_clients_read_their_own_textures()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            WriteTextures(firstDir, 1);
            WriteTextures(secondDir, 10);

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            await Assert.That(first.Textures).IsNotSameReferenceAs(second.Textures);
            await Assert.That(Pixels.Format(Pixels.Read(first.Textures.GetTexture(0)))).IsEqualTo(Decoded(64, 1));
            await Assert.That(Pixels.Format(Pixels.Read(second.Textures.GetTexture(0)))).IsEqualTo(Decoded(64, 10));
            await Assert.That(Pixels.Format(Pixels.Read(second.Textures.GetTexture(2)))).IsEqualTo(Decoded(128, 11));
            await Assert.That(first.Textures.GetIdxLength()).IsEqualTo(3);
            await Assert.That(second.Textures.TestTexture(1)).IsFalse();
        }

        [Test]
        public async Task Edits_and_saves_of_one_client_do_not_reach_the_other()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            WriteTextures(firstDir, 1);
            WriteTextures(secondDir, 10);
            byte[] secondBefore = secondDir.Read("texmaps.mul");

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            first.Textures.Remove(0);
            first.Textures.Replace(2, Pixels.Create(64, 64, TextureFixture.Decoded(TextureFixture.Raw(64, 99))));

            await Assert.That(first.Textures.IsModified(0)).IsTrue();
            await Assert.That(first.Textures.ModifiedCount).IsEqualTo(2);
            await Assert.That(second.Textures.IsModified(0)).IsFalse();
            await Assert.That(second.Textures.ModifiedCount).IsEqualTo(0);
            await Assert.That(first.Textures.TestTexture(0)).IsFalse();
            await Assert.That(second.Textures.TestTexture(0)).IsTrue();

            first.Textures.Save(firstDir.Output);

            await Assert.That(first.Textures.ModifiedCount).IsEqualTo(0);
            await Assert.That(secondDir.Read("texmaps.mul")).IsEquivalentTo(secondBefore);
            await Assert.That(Pixels.Format(Pixels.Read(second.Textures.GetTexture(2)))).IsEqualTo(Decoded(128, 11));
        }

        [Test]
        public async Task Reload_drops_the_edits_of_that_client_only()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            WriteTextures(firstDir, 1);
            WriteTextures(secondDir, 10);
            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            first.Textures.Remove(0);
            second.Textures.Remove(0);
            first.Textures.Reload();

            await Assert.That(first.Textures.TestTexture(0)).IsTrue();
            await Assert.That(second.Textures.TestTexture(0)).IsFalse();
        }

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

        [Test]
        public async Task Disposing_a_client_releases_the_texture_files()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteTextures(dir, 1);

            UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            await Assert.That(client.Textures.GetTexture(0)).IsNotNull();
            await Assert.That(FileHandles.CanDelete(dir.FilePath("texmaps.mul"))).IsFalse();

            client.Dispose();

            await Assert.That(FileHandles.CanDelete(dir.FilePath("texmaps.mul"))).IsTrue();
            await Assert.That(() => client.Textures.GetTexture(0)).Throws<ObjectDisposedException>();
            await Assert.That(() => client.Textures.TestTexture(0)).Throws<ObjectDisposedException>();
            await Assert.That(() => client.Textures.Reload()).Throws<ObjectDisposedException>();
        }
    }
}
