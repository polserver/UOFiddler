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
using Ultima.Imaging;
using System.IO;
using System.Threading.Tasks;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    public class TexturesTests
    {
        // An unused texture row is (0, 0, 0): Textures.Save writes that, not -1.
        private static (byte[] Index, byte[] Data) Build(params MulEntry[] slots)
        {
            return MulFixture.Build(slots, 0, 0, 0);
        }

        private static MulEntry Texture(int size, int seed)
        {
            return new MulEntry(TextureFixture.Payload(TextureFixture.Raw(size, seed)), TextureFixture.Extra(size));
        }

        private static UltimaClient Write(SyntheticDirectory dir, (byte[] Index, byte[] Data) files)
        {
            dir.Write("texidx.mul", files.Index);
            dir.Write("texmaps.mul", files.Data);
            return dir.OpenClient();
        }

        [Test]
        public async Task Textures_of_both_sizes_decode_to_their_words_with_bit_15_flipped()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = Write(dir, Build(Texture(64, 1), null, Texture(128, 2)));

            UoImage small = client.Textures.GetTexture(0);
            await Assert.That(small.Width).IsEqualTo(64);
            await Assert.That(small.Height).IsEqualTo(64);
            await Assert.That(Pixels.Format(Pixels.Read(small)))
                .IsEqualTo(Pixels.Format(TextureFixture.Decoded(TextureFixture.Raw(64, 1))));

            UoImage large = client.Textures.GetTexture(2);
            await Assert.That(large.Width).IsEqualTo(128);
            await Assert.That(large.Height).IsEqualTo(128);
            await Assert.That(Pixels.Format(Pixels.Read(large)))
                .IsEqualTo(Pixels.Format(TextureFixture.Decoded(TextureFixture.Raw(128, 2))));
        }

        [Test]
        public async Task Empty_missing_and_truncated_textures_are_not_valid()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = Write(dir, Build(Texture(64, 1), null, new MulEntry(new byte[100], 0)));

            await Assert.That(client.Textures.TestTexture(0)).IsTrue();
            // zero length
            await Assert.That(client.Textures.TestTexture(1)).IsFalse();
            await Assert.That(client.Textures.GetTexture(1)).IsNull();
            // past the end of the idx
            await Assert.That(client.Textures.TestTexture(3)).IsFalse();
            // an entry shorter than the 64x64 it claims to be: listed as valid, but it does not decode
            await Assert.That(client.Textures.GetTexture(2)).IsNull();
        }

        [Test]
        public async Task A_texture_cut_short_by_the_end_of_the_file_throws_end_of_stream()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            (byte[] index, byte[] data) = Build(Texture(64, 1), Texture(64, 2));
            // texture 0 keeps 100 of its 8192 bytes; texture 1 starts past the end of the file
            using UltimaClient client = Write(dir, (index, data[..100]));

            await Assert.That(() => client.Textures.GetTexture(0)).Throws<EndOfStreamException>();
            await Assert.That(client.Textures.GetTexture(1, out bool patched)).IsNull();
            await Assert.That(patched).IsFalse();
        }

        [Test]
        public async Task Unmodified_textures_save_back_to_the_same_bytes()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            (byte[] index, byte[] data) files = Build(Texture(64, 1), null, Texture(128, 2), Texture(64, 3), null);
            using UltimaClient client = Write(dir, files);

            client.Textures.Save(dir.Output);

            await Assert.That(Pixels.Diff(dir.ReadOutput("texidx.mul"), files.index)).IsEqualTo("identical");
            await Assert.That(Pixels.Diff(dir.ReadOutput("texmaps.mul"), files.data)).IsEqualTo("identical");
        }

        [Test]
        public async Task Save_stores_identical_textures_once()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = Write(dir, Build(Texture(64, 5), Texture(64, 5), Texture(64, 6)));

            // Not byte identical to the input on purpose: rows 0 and 1 share a copy.
            client.Textures.Save(dir.Output);

            byte[] savedIndex = dir.ReadOutput("texidx.mul");
            await Assert.That(dir.ReadOutput("texmaps.mul").Length).IsEqualTo(2 * 64 * 64 * 2);
            await Assert.That(BitConverter.ToInt32(savedIndex, 0)).IsEqualTo(BitConverter.ToInt32(savedIndex, 12));
            await Assert.That(BitConverter.ToInt32(savedIndex, 24)).IsEqualTo(64 * 64 * 2);
        }

        [Test]
        public async Task Replaced_texture_is_saved_with_the_size_flag_of_its_bitmap()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = Write(dir, Build(Texture(64, 1), Texture(64, 2)));

            ushort[] pixels = TextureFixture.Decoded(TextureFixture.Raw(128, 9));
            client.Textures.Replace(1, Pixels.Image(128, 128, pixels));
            client.Textures.Remove(0);
            await Assert.That(client.Textures.IsModified(0)).IsTrue();
            await Assert.That(client.Textures.IsModified(1)).IsTrue();
            client.Textures.Save(dir.Output);

            byte[] savedIndex = dir.ReadOutput("texidx.mul");
            // row 0 was removed
            await Assert.That(BitConverter.ToInt32(savedIndex, 4)).IsEqualTo(0);
            // row 1: lookup 0 (nothing precedes it), 128x128 bytes, extra 1
            await Assert.That(BitConverter.ToInt32(savedIndex, 12)).IsEqualTo(0);
            await Assert.That(BitConverter.ToInt32(savedIndex, 16)).IsEqualTo(128 * 128 * 2);
            await Assert.That(BitConverter.ToInt32(savedIndex, 20)).IsEqualTo(1);

            using UltimaClient saved = dir.OpenOutputClient();
            await Assert.That(saved.Textures.TestTexture(0)).IsFalse();
            await Assert.That(Pixels.Format(Pixels.Read(saved.Textures.GetTexture(1)))).IsEqualTo(Pixels.Format(pixels));
        }

        [Test]
        public async Task Replacement_that_is_not_64_or_128_square_is_refused()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = Write(dir, Build(Texture(64, 1)));

            UoImage odd = Pixels.Image(2, 2, new ushort[4]);
            await Assert.That(() => client.Textures.Replace(0, odd)).Throws<ArgumentException>();
        }
    }

    public class LightTests
    {
        // 3 wide, 2 high; values stay between -30 and 0, which is what a 5 bit level can carry back.
        private static readonly sbyte[] _values = { 0, -1, -10, -20, -30, -15 };

        private static (byte[] Index, byte[] Data) Build()
        {
            MulEntry[] slots = new MulEntry[100];
            slots[0] = new MulEntry(LightFixture.Payload(_values), LightFixture.Extra(3, 2));
            slots[7] = new MulEntry(LightFixture.Payload(new sbyte[] { -5 }), LightFixture.Extra(1, 1));
            return MulFixture.Build(slots, -1, 0, 0);
        }

        private static UltimaClient Write(SyntheticDirectory dir, (byte[] Index, byte[] Data) files)
        {
            dir.Write("lightidx.mul", files.Index);
            dir.Write("light.mul", files.Data);
            return dir.OpenClient();
        }

        [Test]
        public async Task Light_decodes_signed_bytes_to_gray_levels_with_width_and_height_in_the_right_order()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = Write(dir, Build());

            UoImage bmp = client.Light.GetLight(0);

            await Assert.That(bmp.Width).IsEqualTo(3);
            await Assert.That(bmp.Height).IsEqualTo(2);
            ushort[] expected = new ushort[_values.Length];
            for (int i = 0; i < expected.Length; ++i)
            {
                expected[i] = LightFixture.Pixel(_values[i]);
            }

            await Assert.That(Pixels.Format(Pixels.Read(bmp))).IsEqualTo(Pixels.Format(expected));
        }

        [Test]
        public async Task Light_validity_follows_the_idx_extra()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = Write(dir, Build());

            await Assert.That(client.Light.GetCount()).IsEqualTo(100);
            await Assert.That(client.Light.TestLight(0)).IsTrue();
            await Assert.That(client.Light.TestLight(7)).IsTrue();
            await Assert.That(client.Light.TestLight(1)).IsFalse();
            await Assert.That(client.Light.GetLight(1)).IsNull();
        }

        [Test]
        public async Task Raw_light_returns_the_bytes_and_the_size()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = Write(dir, Build());

            byte[] raw = client.Light.GetRawLight(0, out int width, out int height);

            await Assert.That(width).IsEqualTo(3);
            await Assert.That(height).IsEqualTo(2);
            await Assert.That(Convert.ToHexString(raw)).IsEqualTo(Convert.ToHexString(LightFixture.Payload(_values)));
        }

        [Test]
        public async Task A_light_shorter_than_its_size_decodes_the_missing_pixels_as_level_zero()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            MulEntry[] slots = new MulEntry[100];
            slots[0] = new MulEntry(LightFixture.Payload(new sbyte[] { -1, -2, -3, -4 }), LightFixture.Extra(3, 2));
            using UltimaClient client = Write(dir, MulFixture.Build(slots, -1, 0, 0));

            ushort[] expected =
            {
                LightFixture.Pixel(-1), LightFixture.Pixel(-2), LightFixture.Pixel(-3),
                LightFixture.Pixel(-4), LightFixture.Pixel(0), LightFixture.Pixel(0)
            };

            await Assert.That(Pixels.Format(Pixels.Read(client.Light.GetLight(0)))).IsEqualTo(Pixels.Format(expected));
            await Assert.That(client.Light.GetRawLight(0, out int _, out int _).Length).IsEqualTo(4);
        }

        [Test]
        public async Task A_light_cut_short_by_the_end_of_the_file_throws_end_of_stream()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            (byte[] index, byte[] data) = Build();
            // light 0 keeps 3 of its 6 bytes; light 7 starts past the end of the file
            using UltimaClient client = Write(dir, (index, data[..3]));

            await Assert.That(client.Light.TestLight(0)).IsTrue();
            await Assert.That(() => client.Light.GetLight(0)).Throws<EndOfStreamException>();
            await Assert.That(() => client.Light.GetRawLight(0, out int _, out int _)).Throws<EndOfStreamException>();
            await Assert.That(client.Light.TestLight(7)).IsFalse();
            await Assert.That(client.Light.GetLight(7)).IsNull();
        }

        [Test]
        public async Task Unmodified_lights_save_back_to_the_same_bytes()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            (byte[] index, byte[] data) files = Build();
            using UltimaClient client = Write(dir, files);

            client.Light.Save(dir.Output);

            await Assert.That(Pixels.Diff(dir.ReadOutput("lightidx.mul"), files.index)).IsEqualTo("identical");
            await Assert.That(Pixels.Diff(dir.ReadOutput("light.mul"), files.data)).IsEqualTo("identical");
        }

        [Test]
        public async Task Removed_light_is_saved_as_unused()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = Write(dir, Build());

            client.Light.Remove(0);
            client.Light.Save(dir.Output);

            using UltimaClient saved = dir.OpenOutputClient();
            await Assert.That(saved.Light.TestLight(0)).IsFalse();
            await Assert.That(saved.Light.TestLight(7)).IsTrue();
        }

        [Test]
        public async Task Level_minus_31_does_not_survive_a_save()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            MulEntry[] slots = new MulEntry[100];
            slots[0] = new MulEntry(LightFixture.Payload(new sbyte[] { -31 }), LightFixture.Extra(1, 1));
            (byte[] index, byte[] data) = MulFixture.Build(slots, -1, 0, 0);
            using UltimaClient client = Write(dir, (index, data));

            // Pins current behaviour: -31 decodes to pixel 0 and Light.Save keeps "0 means transparent",
            // so the value comes back as 0 (Ultima/LightStore.cs, the "Zero should stay zero" branch).
            await Assert.That(Pixels.Read(client.Light.GetLight(0))[0]).IsEqualTo((ushort)0);
            client.Light.Save(dir.Output);

            await Assert.That(dir.ReadOutput("light.mul")[0]).IsEqualTo((byte)0);
        }
    }
}
