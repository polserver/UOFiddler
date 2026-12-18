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
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using Ultima.Imaging;
using Ultima.IO;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    public class VerdataTests
    {
        private static byte[] StaticEntry(int seed)
        {
            return ArtFixture.EncodeStatic(ArtFixture.StaticWidth, ArtFixture.StaticHeight, ArtFixture.StaticPixels(seed));
        }

        private static void WriteArt(SyntheticDirectory dir)
        {
            (byte[] index, byte[] data) = ArtFixture.Build(ArtFixture.ClassicSlots, new Dictionary<int, byte[]>
            {
                [2] = ArtFixture.EncodeLand(ArtFixture.LandRaw(1)),
                [ArtFixture.StaticBase + 7] = StaticEntry(1)
            });
            dir.Write("artidx.mul", index);
            dir.Write("art.mul", data);
        }

        [Test]
        public async Task Patch_headers_are_read()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("verdata.mul", VerdataFixture.Build(
                (VerdataFixture.ArtFile, 0x4007, 0, new byte[] { 1, 2, 3 }),
                (VerdataFixture.GumpFile, 40, 0x00020003, new byte[] { 4 })));
            using UltimaClient client = dir.OpenClient();

            await Assert.That(client.Verdata.Patches.Length).IsEqualTo(2);
            await Assert.That(client.Verdata.Patches[0].File).IsEqualTo(VerdataFixture.ArtFile);
            await Assert.That(client.Verdata.Patches[0].Index).IsEqualTo(0x4007);
            await Assert.That(client.Verdata.Patches[0].Length).IsEqualTo(3);
            await Assert.That(client.Verdata.Patches[0].Lookup).IsEqualTo(4 + (2 * 20));
            await Assert.That(client.Verdata.Patches[1].Lookup).IsEqualTo(4 + (2 * 20) + 3);
            await Assert.That(client.Verdata.Patches[1].Extra).IsEqualTo(0x00020003);

            using (Stream payload = client.Verdata.ReadPatch(client.Verdata.Patches[1].Lookup, 1))
            {
                await Assert.That(payload.ReadByte()).IsEqualTo(4);
            }
        }

        [Test]
        public async Task A_missing_file_gives_no_patches()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = dir.OpenClient();

            await Assert.That(client.Verdata.Patches.Length).IsEqualTo(0);
        }

        [Test]
        public async Task Patch_replaces_a_static_and_is_reported_as_patched()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteArt(dir);
            dir.Write("verdata.mul", VerdataFixture.Build(
                (VerdataFixture.ArtFile, ArtFixture.StaticBase + 7, 0, StaticEntry(9))));
            using UltimaClient client = dir.OpenClient();

            UoImage bmp = client.Art.GetStatic(7, out bool patched);
            await Assert.That(patched).IsTrue();
            await Assert.That(Pixels.Format(Pixels.Read(bmp))).IsEqualTo(Pixels.Format(ArtFixture.StaticPixels(9)));
            await Assert.That(client.Art.IsValidStatic(7)).IsTrue();
        }

        [Test]
        public async Task Patch_replaces_a_land_tile_and_leaves_the_others_alone()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteArt(dir);
            dir.Write("verdata.mul", VerdataFixture.Build(
                (VerdataFixture.ArtFile, 2, 0, ArtFixture.EncodeLand(ArtFixture.LandRaw(8)))));
            using UltimaClient client = dir.OpenClient();

            UoImage land = client.Art.GetLand(2, out bool landPatched);
            await Assert.That(landPatched).IsTrue();
            await Assert.That(Pixels.Format(Pixels.Read(land)))
                .IsEqualTo(Pixels.Format(ArtFixture.LandPixels(ArtFixture.LandRaw(8))));

            UoImage item = client.Art.GetStatic(7, out bool staticPatched);
            await Assert.That(staticPatched).IsFalse();
            await Assert.That(Pixels.Format(Pixels.Read(item))).IsEqualTo(Pixels.Format(ArtFixture.StaticPixels(1)));
        }

        [Test]
        public async Task Patch_can_fill_a_slot_the_mul_marks_unused()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteArt(dir);
            dir.Write("verdata.mul", VerdataFixture.Build(
                (VerdataFixture.ArtFile, ArtFixture.StaticBase + 20, 0, StaticEntry(4))));
            using UltimaClient client = dir.OpenClient();

            await Assert.That(client.Art.IsValidStatic(20)).IsTrue();
            UoImage bmp = client.Art.GetStatic(20, out bool patched);
            await Assert.That(patched).IsTrue();
            await Assert.That(Pixels.Format(Pixels.Read(bmp))).IsEqualTo(Pixels.Format(ArtFixture.StaticPixels(4)));
        }

        [Test]
        public async Task Patches_for_other_files_or_outside_the_index_are_ignored()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteArt(dir);
            dir.Write("verdata.mul", VerdataFixture.Build(
                // another file's id for the same index
                (VerdataFixture.GumpFile, ArtFixture.StaticBase + 7, 0, StaticEntry(9)),
                // past the end of the art index, and negative
                (VerdataFixture.ArtFile, 0x20000, 0, StaticEntry(9)),
                (VerdataFixture.ArtFile, -1, 0, StaticEntry(9))));
            using UltimaClient client = dir.OpenClient();

            UoImage bmp = client.Art.GetStatic(7, out bool patched);
            await Assert.That(patched).IsFalse();
            await Assert.That(Pixels.Format(Pixels.Read(bmp))).IsEqualTo(Pixels.Format(ArtFixture.StaticPixels(1)));
        }

        [Test]
        public async Task Patched_index_entry_carries_the_patch_flag_and_reads_from_verdata()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            MulFixture.Write(dir, "lightidx.mul", "light.mul", new[]
            {
                new MulEntry(new byte[] { 1, 1, 1, 1 }, 5),
                new MulEntry(new byte[] { 2, 2 }, 6)
            });
            dir.Write("verdata.mul", VerdataFixture.Build((77, 1, 0x00010003, new byte[] { 7, 8, 9 })));
            using UltimaClient client = dir.OpenClient();

            using FileIndex index = new FileIndex(client.Files, () => client.Verdata, "lightidx.mul", "light.mul", 2, 77);

            await Assert.That(index.Valid(0, out int _, out int _, out bool firstPatched)).IsTrue();
            await Assert.That(firstPatched).IsFalse();

            await Assert.That(index.Valid(1, out int length, out int extra, out bool patched)).IsTrue();
            await Assert.That(patched).IsTrue();
            await Assert.That(length).IsEqualTo(3);
            await Assert.That(extra).IsEqualTo(0x00010003);

            using (Stream stream = index.Seek(1, out int _, out int _, out bool _))
            {
                byte[] buffer = new byte[3];
                stream.ReadExactly(buffer, 0, 3);
                await Assert.That(Convert.ToHexString(buffer)).IsEqualTo("070809");
            }
        }

        [Test]
        public async Task Patch_replaces_a_texture_and_a_gump()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            ushort[] originalRaw = TextureFixture.Raw(64, 1);
            ushort[] patchRaw = TextureFixture.Raw(64, 6);
            MulFixture.Write(dir, "texidx.mul", "texmaps.mul",
                new[] { new MulEntry(TextureFixture.Payload(originalRaw), 0) }, 0, 0, 0);

            (byte[] gumpIndex, byte[] gumpData) = GumpFixture.Build(0x10000, (1, GumpFixture.Pixels6x3(0)));
            dir.Write("gumpidx.mul", gumpIndex);
            dir.Write("gumpart.mul", gumpData);

            dir.Write("verdata.mul", VerdataFixture.Build(
                (VerdataFixture.TexmapsFile, 0, 0, TextureFixture.Payload(patchRaw)),
                (VerdataFixture.GumpFile, 1, GumpFixture.Extra(6, 3),
                    GumpFixture.Encode(6, 3, GumpFixture.Pixels6x3(3)))));
            using UltimaClient client = dir.OpenClient();

            UoImage texture = client.Textures.GetTexture(0, out bool texturePatched);
            await Assert.That(texturePatched).IsTrue();
            await Assert.That(Pixels.Format(Pixels.Read(texture)))
                .IsEqualTo(Pixels.Format(TextureFixture.Decoded(patchRaw)));

            UoImage gump = client.Gumps.GetGump(1, null, false, out bool gumpPatched);
            await Assert.That(gumpPatched).IsTrue();
            await Assert.That(Pixels.Format(Pixels.Read(gump))).IsEqualTo(Pixels.Format(GumpFixture.Pixels6x3(3)));
        }
    }
}
