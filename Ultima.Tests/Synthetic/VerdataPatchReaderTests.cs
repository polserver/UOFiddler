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
using System.Threading.Tasks;
using Ultima.Animations;
using Ultima.Art;
using Ultima.Gumps;
using Ultima.Imaging;
using Ultima.IO;
using Ultima.Multis;
using Ultima.Skills;
using Ultima.Tests.Fixtures;
using Ultima.Textures;

namespace Ultima.Tests.Synthetic
{
    /// <summary>
    /// A verdata.mul opened as a loose file, outside any client: its patches read on demand and decode
    /// with the stores' own decoders, to what a client applying the same patches shows.
    /// </summary>
    public class VerdataPatchReaderTests
    {
        private const int _animFile = 6;
        private const int _multiFile = 14;

        private static Entry5D Patch(int lookup, int length)
        {
            return new Entry5D { File = VerdataFixture.ArtFile, Index = 1, Lookup = lookup, Length = length };
        }

        /// <summary>
        /// Writes <paramref name="patches"/> as verdata.mul into <paramref name="dir"/> and returns its
        /// patch table, as the Verdata tab reads a file it loads.
        /// </summary>
        private static Entry5D[] WriteLoose(SyntheticDirectory dir, params (int File, int Index, int Extra, byte[] Payload)[] patches)
        {
            dir.Write("verdata.mul", VerdataFixture.Build(patches));
            using UltimaClient tableOnly = dir.OpenClient();
            return tableOnly.Verdata.Patches;
        }

        private static byte[] Read(SyntheticDirectory dir, Entry5D patch)
        {
            VerdataPatchExtent extent = VerdataPatchReader.TryRead(dir.FilePath("verdata.mul"), patch, out byte[] data);
            if (extent != VerdataPatchExtent.Inside)
            {
                throw new InvalidOperationException($"Patch is {extent}");
            }

            return data;
        }

        private static string Format(UoImage image)
        {
            return Pixels.Format(Pixels.Read(image));
        }

        [Test]
        public async Task Extent_tells_a_patch_inside_the_file_from_an_empty_or_outside_one()
        {
            await Assert.That(VerdataPatchReader.GetExtent(Patch(4, 10), 14)).IsEqualTo(VerdataPatchExtent.Inside);
            await Assert.That(VerdataPatchReader.GetExtent(Patch(4, 0), 14)).IsEqualTo(VerdataPatchExtent.Empty);
            await Assert.That(VerdataPatchReader.GetExtent(Patch(4, -1), 14)).IsEqualTo(VerdataPatchExtent.Empty);
            await Assert.That(VerdataPatchReader.GetExtent(Patch(4, 11), 14)).IsEqualTo(VerdataPatchExtent.OutsideFile);
            await Assert.That(VerdataPatchReader.GetExtent(Patch(-1, 2), 14)).IsEqualTo(VerdataPatchExtent.OutsideFile);
            await Assert.That(VerdataPatchReader.GetExtent(Patch(int.MaxValue, 10), 14)).IsEqualTo(VerdataPatchExtent.OutsideFile);
        }

        [Test]
        public async Task Read_returns_the_patch_bytes_and_nothing_for_a_patch_the_file_cuts_short()
        {
            using SyntheticDirectory loose = new SyntheticDirectory();
            Entry5D[] patches = WriteLoose(loose,
                (VerdataFixture.ArtFile, 1, 0, new byte[] { 1, 2, 3 }),
                (VerdataFixture.GumpFile, 2, 0, new byte[] { 4, 5 }));

            await Assert.That(Convert.ToHexString(Read(loose, patches[1]))).IsEqualTo("0405");

            Entry5D beyond = patches[1];
            beyond.Length = 3;
            VerdataPatchExtent extent = VerdataPatchReader.TryRead(loose.FilePath("verdata.mul"), beyond, out byte[] data);
            await Assert.That(extent).IsEqualTo(VerdataPatchExtent.OutsideFile);
            await Assert.That(data).IsNull();
        }

        [Test]
        public async Task Art_patches_decode_from_the_loose_file_as_a_client_applies_them()
        {
            byte[] landPatch = ArtFixture.EncodeLand(ArtFixture.LandRaw(8));
            byte[] staticPatch = ArtFixture.EncodeStatic(ArtFixture.StaticWidth, ArtFixture.StaticHeight, ArtFixture.StaticPixels(9));
            (int, int, int, byte[])[] patches =
            {
                (VerdataFixture.ArtFile, 2, 0, landPatch),
                (VerdataFixture.ArtFile, ArtFixture.StaticBase + 7, 0, staticPatch)
            };

            using SyntheticDirectory loose = new SyntheticDirectory();
            Entry5D[] table = WriteLoose(loose, patches);

            UoImage land = ArtCodec.DecodeLand(Read(loose, table[0]));
            UoImage item = ArtCodec.DecodeStatic(Read(loose, table[1]));
            await Assert.That(Format(land)).IsEqualTo(Pixels.Format(ArtFixture.LandPixels(ArtFixture.LandRaw(8))));
            await Assert.That(Format(item)).IsEqualTo(Pixels.Format(ArtFixture.StaticPixels(9)));

            // A client whose art is different reads the same pixels once the same verdata patches it.
            using SyntheticDirectory clientDir = new SyntheticDirectory();
            (byte[] index, byte[] data) = ArtFixture.Build(ArtFixture.ClassicSlots, new Dictionary<int, byte[]>
            {
                [2] = ArtFixture.EncodeLand(ArtFixture.LandRaw(1)),
                [ArtFixture.StaticBase + 7] = ArtFixture.EncodeStatic(ArtFixture.StaticWidth, ArtFixture.StaticHeight, ArtFixture.StaticPixels(1))
            });
            clientDir.Write("artidx.mul", index);
            clientDir.Write("art.mul", data);
            clientDir.Write("verdata.mul", VerdataFixture.Build(patches));
            using UltimaClient client = clientDir.OpenClient();

            await Assert.That(Format(client.Art.GetLand(2))).IsEqualTo(Format(land));
            await Assert.That(Format(client.Art.GetStatic(7))).IsEqualTo(Format(item));
        }

        [Test]
        public async Task A_short_land_patch_decodes_to_nothing()
        {
            await Assert.That(ArtCodec.DecodeLand(new byte[ArtCodec.LandTileBytes - 1])).IsNull();
        }

        [Test]
        public async Task Gump_and_texture_patches_decode_from_the_loose_file_as_a_client_applies_them()
        {
            ushort[] textureRaw = TextureFixture.Raw(128, 6);
            (int, int, int, byte[])[] patches =
            {
                (VerdataFixture.TexmapsFile, 0, TextureFixture.Extra(128), TextureFixture.Payload(textureRaw)),
                (VerdataFixture.GumpFile, 1, GumpFixture.Extra(6, 3), GumpFixture.Encode(6, 3, GumpFixture.Pixels6x3(3)))
            };

            using SyntheticDirectory loose = new SyntheticDirectory();
            Entry5D[] table = WriteLoose(loose, patches);

            UoImage texture = TextureCodec.DecodeEntry(Read(loose, table[0]), table[0].Extra);
            UoImage gump = GumpCodec.DecodeEntry(Read(loose, table[1]), table[1].Extra);
            await Assert.That(texture.Width).IsEqualTo(128);
            await Assert.That(Format(texture)).IsEqualTo(Pixels.Format(TextureFixture.Decoded(textureRaw)));
            await Assert.That(gump.Width).IsEqualTo(6);
            await Assert.That(gump.Height).IsEqualTo(3);
            await Assert.That(Format(gump)).IsEqualTo(Pixels.Format(GumpFixture.Pixels6x3(3)));

            using SyntheticDirectory clientDir = new SyntheticDirectory();
            MulFixture.Write(clientDir, "texidx.mul", "texmaps.mul",
                new[] { new MulEntry(TextureFixture.Payload(TextureFixture.Raw(64, 1)), 0) }, 0, 0, 0);
            (byte[] gumpIndex, byte[] gumpData) = GumpFixture.Build(0x10000, (1, GumpFixture.Pixels6x3(0)));
            clientDir.Write("gumpidx.mul", gumpIndex);
            clientDir.Write("gumpart.mul", gumpData);
            clientDir.Write("verdata.mul", VerdataFixture.Build(patches));
            using UltimaClient client = clientDir.OpenClient();

            await Assert.That(Format(client.Textures.GetTexture(0))).IsEqualTo(Format(texture));
            await Assert.That(Format(client.Gumps.GetGump(1))).IsEqualTo(Format(gump));
        }

        [Test]
        public async Task Texture_and_gump_patches_that_do_not_fit_their_extra_decode_to_nothing()
        {
            await Assert.That(TextureCodec.DecodeEntry(new byte[(64 * 64 * 2) - 1], 0)).IsNull();
            await Assert.That(TextureCodec.DecodeEntry(new byte[64 * 64 * 2], 1)).IsNull();
            await Assert.That(GumpCodec.DecodeEntry(GumpFixture.Encode(6, 3, GumpFixture.Pixels6x3(3)), 0)).IsNull();
            await Assert.That(GumpCodec.DecodeEntry(new byte[2], GumpFixture.Extra(6, 3))).IsNull();
        }

        [Test]
        public async Task Animation_patches_decode_from_the_loose_file_as_a_client_applies_them()
        {
            ushort[] palette = AnimationFixture.Palette(4);
            FixtureFrame[] frames = { AnimationFixture.Frame(4), AnimationFixture.Frame(5, 4, 2, 1, -3) };
            byte[] payload = AnimationFixture.MulEntry(palette, frames);
            int slot = AnimationFixture.LowBodySlot(1, 2, 3);
            (int, int, int, byte[])[] patches = { (_animFile, slot, 0, payload) };

            using SyntheticDirectory loose = new SyntheticDirectory();
            Entry5D[] table = WriteLoose(loose, patches);

            AnimationFrame[] decoded = AnimationStore.DecodeMulEntry(Read(loose, table[0]), false);
            await Assert.That(decoded.Length).IsEqualTo(2);
            for (int i = 0; i < frames.Length; ++i)
            {
                await Assert.That(decoded[i].Width).IsEqualTo(frames[i].Width);
                await Assert.That(decoded[i].Center.X).IsEqualTo(frames[i].CenterX);
                await Assert.That(Pixels.Format(decoded[i].Pixels.ToArray()))
                    .IsEqualTo(Pixels.Format(AnimationFixture.Pixels(frames[i], palette, false)));
            }

            using SyntheticDirectory clientDir = new SyntheticDirectory();
            MulFixture.Write(clientDir, "anim.idx", "anim.mul", MulFixture.Sparse(3 * AnimationFixture.LowBodyStride,
                (slot, new MulEntry(AnimationFixture.MulEntry(AnimationFixture.Palette(1), AnimationFixture.Frame(1))))));
            clientDir.Write("verdata.mul", VerdataFixture.Build(patches));
            using UltimaClient client = clientDir.OpenClient();

            AnimationFrame[] patched = client.Animations.GetAnimation(1, 2, 3, 1);
            await Assert.That(patched.Length).IsEqualTo(decoded.Length);
            for (int i = 0; i < patched.Length; ++i)
            {
                await Assert.That(Pixels.Format(patched[i].Pixels.ToArray())).IsEqualTo(Pixels.Format(decoded[i].Pixels.ToArray()));
            }
        }

        [Test]
        public async Task Animation_patches_too_short_for_a_palette_decode_to_nothing()
        {
            await Assert.That(AnimationStore.DecodeMulEntry(new byte[(256 * 2) + 3], false)).IsNull();
        }

        [Test]
        public async Task Mul_index_of_a_body_action_and_direction_follows_the_anim_mul_layout()
        {
            await Assert.That(AnimationStore.GetMulIndex(1, 2, 3)).IsEqualTo(AnimationFixture.LowBodySlot(1, 2, 3));
            await Assert.That(AnimationStore.GetMulIndex(199, 21, 4)).IsEqualTo((199 * 110) + 105 + 4);
            await Assert.That(AnimationStore.GetMulIndex(200, 0, 0)).IsEqualTo(22000);
            await Assert.That(AnimationStore.GetMulIndex(201, 12, 4)).IsEqualTo(22000 + 65 + 60 + 4);
            await Assert.That(AnimationStore.GetMulIndex(400, 0, 0)).IsEqualTo(35000);
            await Assert.That(AnimationStore.GetMulIndex(402, 34, 1)).IsEqualTo(35000 + 350 + 170 + 1);
        }

        [Test]
        public async Task Multi_and_skill_patches_decode_from_the_loose_file()
        {
            MulEntry multi = MultiFixture.Multi(false, MultiStoreTests.House);
            MulEntry skill = SkillsFixture.Skill("Patched", true, 0x1234);
            using SyntheticDirectory loose = new SyntheticDirectory();
            Entry5D[] table = WriteLoose(loose,
                (_multiFile, 0, 0, multi.Payload),
                (VerdataFixture.SkillsFile, 5, skill.Extra, skill.Payload));

            using SyntheticDirectory clientDir = new SyntheticDirectory();
            MultiStoreTests.Write(clientDir, false, 1, MultiStoreTests.House);
            using UltimaClient client = MultiStoreTests.Open(clientDir);

            MultiComponentList decoded = client.Multis.DecodeEntry(Read(loose, table[0]));
            MultiComponentList stored = client.Multis.GetComponents(0);
            await Assert.That(decoded).IsNotEqualTo(MultiComponentList.Empty);
            await Assert.That(decoded.SortedTiles.Length).IsEqualTo(stored.SortedTiles.Length);
            await Assert.That(decoded.SortedTiles[1].ItemId).IsEqualTo(MultiStoreTests.DrawnItem);
            await Assert.That(MultiStoreTests.Image(decoded)).IsEqualTo(MultiStoreTests.Image(stored));

            SkillInfo info = SkillStore.DecodeEntry(table[1].Index, Read(loose, table[1]), table[1].Extra);
            await Assert.That(info.Name).IsEqualTo("Patched");
            await Assert.That(info.IsAction).IsTrue();
            await Assert.That(info.Extra).IsEqualTo(0x1234);
            await Assert.That(info.Index).IsEqualTo(5);
        }
    }
}
