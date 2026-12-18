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
using System.Collections.Generic;
using System.Threading.Tasks;
using Ultima.Imaging;
using Ultima.IO;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    /// <summary>
    /// The public entry points a tool uses without an <see cref="UltimaClient"/>: containers that read
    /// entry bytes and decoders that turn them into images, checked against the stores.
    /// </summary>
    public class StandaloneDecodingTests
    {
        private static bool SameBytes(UoImage a, UoImage b)
        {
            return a.Width == b.Width && a.Height == b.Height && a.Format == b.Format && a.Bytes.SequenceEqual(b.Bytes);
        }

        [Test]
        public async Task ArtFromContainer_MatchesStore()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            ArtStoreTests.Write(dir, ArtFixture.ClassicSlots, 4);

            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            using MulContainer container = MulContainer.Open(dir.FilePath("artidx.mul"), dir.FilePath("art.mul"));

            byte[] staticEntry = container.Read(ArtFixture.StaticBase + 7);
            byte[] landEntry = container.Read(3);

            await Assert.That(container.Count).IsEqualTo(ArtFixture.ClassicSlots);
            await Assert.That(SameBytes(ArtDecoder.DecodeStatic(staticEntry), client.Art.GetStatic(7))).IsTrue();
            await Assert.That(SameBytes(ArtDecoder.DecodeLand(landEntry), client.Art.GetLand(3))).IsTrue();
            await Assert.That(container.Read(ArtFixture.StaticBase + 8)).IsNull();
            await Assert.That(container.Read(-1)).IsNull();
            await Assert.That(container.Read(ArtFixture.ClassicSlots)).IsNull();
        }

        [Test]
        public async Task GumpFromContainer_MatchesStore()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            GumpStoreTests.WriteGumps(dir, 3);

            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            using MulContainer container = MulContainer.Open(dir.FilePath("gumpidx.mul"), dir.FilePath("gumpart.mul"));

            byte[] entry = container.Read(5, out int extra);

            await Assert.That(SameBytes(GumpDecoder.Decode(entry, extra), client.Gumps.GetGump(5))).IsTrue();
        }

        [Test]
        public async Task TextureFromContainer_MatchesStore()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            TextureStoreTests.WriteTextures(dir, 2);

            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            using MulContainer container = MulContainer.Open(dir.FilePath("texidx.mul"), dir.FilePath("texmaps.mul"));

            foreach (int id in new[] { 0, 2 })
            {
                byte[] entry = container.Read(id, out int extra);
                await Assert.That(SameBytes(TextureDecoder.Decode(entry, extra), client.Textures.GetTexture(id))).IsTrue();
            }
        }

        [Test]
        public async Task UopContainer_ReadsStoredAndZlibEntries()
        {
            byte[] stored = ArtFixture.EncodeStatic(ArtFixture.StaticWidth, ArtFixture.StaticHeight, ArtFixture.StaticPixels(1));
            byte[] packed = ArtFixture.EncodeStatic(ArtFixture.StaticWidth, ArtFixture.StaticHeight, ArtFixture.StaticPixels(2));
            List<UopEntry> entries = new List<UopEntry>
            {
                UopEntry.Stored("artlegacymul", ".tga", ArtFixture.StaticBase + 1, stored),
                UopEntry.Zlib("artlegacymul", ".tga", ArtFixture.StaticBase + 2, packed)
            };

            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("artLegacyMUL.uop", UopFixture.Build(entries));

            using UopContainer container = UopContainer.Open(dir.FilePath("artLegacyMUL.uop"), ArtFixture.ClassicSlots, ".tga");

            await Assert.That(container.Count).IsEqualTo(ArtFixture.ClassicSlots);
            await Assert.That(container.Read(ArtFixture.StaticBase + 1).AsSpan().SequenceEqual(stored)).IsTrue();
            await Assert.That(container.Read(ArtFixture.StaticBase + 2).AsSpan().SequenceEqual(packed)).IsTrue();
            await Assert.That(container.Read(ArtFixture.StaticBase + 3)).IsNull();
        }

        [Test]
        public async Task GumpFromUopContainer_MatchesStore_WithInferredExtension()
        {
            const string pattern = "gumpartlegacymul";
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("gumpartLegacyMUL.uop", UopFixture.Build(new[]
            {
                UopEntry.Stored(pattern, ".tga", 5, UopFixture.WithExtra(6, 3, GumpFixture.Encode(6, 3, GumpFixture.Pixels6x3(1)))),
                UopEntry.Zlib(pattern, ".tga", 9, UopFixture.WithExtra(6, 3, GumpFixture.Encode(6, 3, GumpFixture.Pixels6x3(2))))
            }));

            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            using UopContainer container = UopContainer.Open(dir.FilePath("gumpartLegacyMUL.uop"), 16);

            foreach (int id in new[] { 5, 9 })
            {
                byte[] entry = container.Read(id);
                int width = BitConverter.ToInt32(entry, 0);
                int height = BitConverter.ToInt32(entry, 4);
                UoImage decoded = GumpDecoder.Decode(entry.AsSpan(8), (width << 16) | height);

                await Assert.That(SameBytes(decoded, client.Gumps.GetGump(id))).IsTrue();
            }

            await Assert.That(container.Read(6)).IsNull();
        }

        [Test]
        public async Task UopContainer_without_an_extension_needs_a_known_file_name()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("other.uop", UopFixture.Build(new List<UopEntry>()));

            await Assert.That(() => UopContainer.Open(dir.FilePath("other.uop"), 4)).Throws<ArgumentException>();
        }

        [Test]
        public async Task Disposed_container_throws()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            ArtStoreTests.Write(dir, ArtFixture.ClassicSlots, 1);

            MulContainer container = MulContainer.Open(dir.FilePath("artidx.mul"), dir.FilePath("art.mul"));
            container.Dispose();

            await Assert.That(() => container.Read(3)).Throws<ObjectDisposedException>();
        }
    }
}
