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
    public class TextureStoreTests
    {
        internal static void WriteTextures(SyntheticDirectory dir, int seed)
        {
            MulEntry[] slots =
            {
                new MulEntry(TextureFixture.Payload(TextureFixture.Raw(64, seed)), TextureFixture.Extra(64)),
                null,
                new MulEntry(TextureFixture.Payload(TextureFixture.Raw(128, seed + 1)), TextureFixture.Extra(128))
            };
            MulFixture.Write(dir, "texidx.mul", "texmaps.mul", slots, 0, 0, 0);
        }

        internal static string Decoded(int size, int seed)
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
        public async Task Save_does_not_cache_the_entries_it_reads()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteTextures(dir, 1);
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            client.Options.CacheData = false;

            client.Textures.Save(dir.Output);

            await Assert.That(client.Textures.GetTexture(0)).IsNotSameReferenceAs(client.Textures.GetTexture(0));
            await Assert.That(dir.ReadOutput("texmaps.mul")).IsEquivalentTo(dir.Read("texmaps.mul"));
        }

        [Test]
        public async Task Save_keeps_cached_and_replaced_textures_usable()
        {
            using SyntheticDirectory cachedDir = new SyntheticDirectory();
            using SyntheticDirectory uncachedDir = new SyntheticDirectory();
            WriteTextures(cachedDir, 1);
            WriteTextures(uncachedDir, 1);
            using UltimaClient cached = new UltimaClient(ClientFiles.FromDirectory(cachedDir.Path));
            using UltimaClient uncached = new UltimaClient(ClientFiles.FromDirectory(uncachedDir.Path));

            Bitmap replacement = Pixels.Create(64, 64, TextureFixture.Decoded(TextureFixture.Raw(64, 99)));
            cached.Textures.Replace(2, replacement);
            uncached.Textures.Replace(2, Pixels.Create(64, 64, TextureFixture.Decoded(TextureFixture.Raw(64, 99))));
            Bitmap read = cached.Textures.GetTexture(0);

            cached.Textures.Save(cachedDir.Output);
            uncached.Textures.Save(uncachedDir.Output);

            await Assert.That(cached.Textures.GetTexture(0)).IsSameReferenceAs(read);
            await Assert.That(cached.Textures.GetTexture(2)).IsSameReferenceAs(replacement);
            await Assert.That(Pixels.Format(Pixels.Read(read))).IsEqualTo(Decoded(64, 1));
            await Assert.That(Pixels.Format(Pixels.Read(replacement))).IsEqualTo(Pixels.Format(TextureFixture.Decoded(TextureFixture.Raw(64, 99))));
            await Assert.That(cachedDir.ReadOutput("texmaps.mul")).IsEquivalentTo(uncachedDir.ReadOutput("texmaps.mul"));
            await Assert.That(cachedDir.ReadOutput("texidx.mul")).IsEquivalentTo(uncachedDir.ReadOutput("texidx.mul"));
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
