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
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    public class ArtTests
    {
        private static Dictionary<int, byte[]> SampleEntries()
        {
            return new Dictionary<int, byte[]>
            {
                [0] = ArtFixture.EncodeLand(ArtFixture.LandRaw(1)),
                [3] = ArtFixture.EncodeLand(ArtFixture.LandRaw(2)),
                [0x3FFF] = ArtFixture.EncodeLand(ArtFixture.LandRaw(3)),
                [ArtFixture.StaticBase + 0] = ArtFixture.EncodeStatic(
                    ArtFixture.StaticWidth, ArtFixture.StaticHeight, ArtFixture.StaticPixels(0)),
                [ArtFixture.StaticBase + 7] = ArtFixture.EncodeStatic(
                    ArtFixture.StaticWidth, ArtFixture.StaticHeight, ArtFixture.StaticPixels(1))
            };
        }

        private static UltimaClient WriteSample(SyntheticDirectory dir, int slotCount, Dictionary<int, byte[]> entries)
        {
            (byte[] index, byte[] data) = ArtFixture.Build(slotCount, entries);
            dir.Write("artidx.mul", index);
            dir.Write("art.mul", data);
            return dir.OpenClient();
        }

        [Test]
        public async Task Land_tile_decodes_to_the_diamond_of_its_words()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = WriteSample(dir, ArtFixture.ClassicSlots, SampleEntries());

            Bitmap land = client.Art.GetLand(3);
            await Assert.That(land.Width).IsEqualTo(44);
            await Assert.That(land.Height).IsEqualTo(44);
            await Assert.That(Pixels.Format(Pixels.Read(land)))
                .IsEqualTo(Pixels.Format(ArtFixture.LandPixels(ArtFixture.LandRaw(2))));

            await Assert.That(client.Art.IsValidLand(3)).IsTrue();
            await Assert.That(client.Art.IsValidLand(0x3FFF)).IsTrue();
        }

        [Test]
        public async Task Land_slots_without_an_entry_are_invalid()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = WriteSample(dir, ArtFixture.ClassicSlots, SampleEntries());

            await Assert.That(client.Art.IsValidLand(1)).IsFalse();
            await Assert.That(client.Art.GetLand(1)).IsNull();
            await Assert.That(client.Art.GetRawLand(1)).IsNull();
        }

        [Test]
        public async Task Land_entry_shorter_than_a_tile_does_not_decode()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Dictionary<int, byte[]> entries = SampleEntries();
            entries[5] = new byte[100];
            using UltimaClient client = WriteSample(dir, ArtFixture.ClassicSlots, entries);

            await Assert.That(client.Art.GetLand(5)).IsNull();
        }

        [Test]
        public async Task Static_decodes_runs_gaps_and_transparent_rows()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = WriteSample(dir, ArtFixture.ClassicSlots, SampleEntries());

            Bitmap bmp = client.Art.GetStatic(7);
            await Assert.That(bmp.Width).IsEqualTo(ArtFixture.StaticWidth);
            await Assert.That(bmp.Height).IsEqualTo(ArtFixture.StaticHeight);
            await Assert.That(Pixels.Format(Pixels.Read(bmp)))
                .IsEqualTo(Pixels.Format(ArtFixture.StaticPixels(1)));

            await Assert.That(client.Art.IsValidStatic(7)).IsTrue();
            await Assert.That(client.Art.IsValidStatic(0)).IsTrue();
            await Assert.That(client.Art.IsValidStatic(8)).IsFalse();
            await Assert.That(client.Art.GetStatic(8)).IsNull();
        }

        [Test]
        public async Task Static_pixel_and_dimension_readers_agree_with_the_bitmap()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = WriteSample(dir, ArtFixture.ClassicSlots, SampleEntries());

            await Assert.That(client.Art.TryGetStaticDimensions(7, out int width, out int height)).IsTrue();
            await Assert.That(width).IsEqualTo(5);
            await Assert.That(height).IsEqualTo(4);

            ushort[] buffer = new ushort[width * height];
            await Assert.That(client.Art.TryGetStaticPixels(7, buffer, out int _, out int _, out bool _)).IsTrue();
            await Assert.That(Pixels.Format(buffer)).IsEqualTo(Pixels.Format(ArtFixture.StaticPixels(1)));

            await Assert.That(client.Art.TryGetStaticDimensions(8, out int _, out int _)).IsFalse();
            await Assert.That(client.Art.TryGetStaticPixels(8, buffer, out int _, out int _, out bool _)).IsFalse();

            ushort[] landBuffer = new ushort[44 * 44];
            await Assert.That(client.Art.TryGetLandPixels(3, landBuffer, out bool _)).IsTrue();
            await Assert.That(Pixels.Format(landBuffer))
                .IsEqualTo(Pixels.Format(ArtFixture.LandPixels(ArtFixture.LandRaw(2))));
        }

        [Test]
        public async Task Raw_readers_return_the_stored_entry()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Dictionary<int, byte[]> entries = SampleEntries();
            using UltimaClient client = WriteSample(dir, ArtFixture.ClassicSlots, entries);

            await Assert.That(Convert.ToHexString(client.Art.GetRawStatic(7)))
                .IsEqualTo(Convert.ToHexString(entries[ArtFixture.StaticBase + 7]));
            await Assert.That(Convert.ToHexString(client.Art.GetRawLand(3)))
                .IsEqualTo(Convert.ToHexString(entries[3]));
        }

        [Test]
        public async Task Static_with_zero_size_is_not_valid()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Dictionary<int, byte[]> entries = SampleEntries();
            // header word, then width 0 and height 0
            entries[ArtFixture.StaticBase + 9] = new byte[] { 0xD2, 0x04, 0, 0, 0, 0, 0, 0 };
            using UltimaClient client = WriteSample(dir, ArtFixture.ClassicSlots, entries);

            await Assert.That(client.Art.IsValidStatic(9)).IsFalse();
            await Assert.That(client.Art.GetStatic(9)).IsNull();
            await Assert.That(client.Art.TryGetStaticDimensions(9, out int _, out int _)).IsFalse();
        }

        [Test]
        public async Task Static_id_above_the_index_limit_folds_to_zero_unless_unchecked()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = WriteSample(dir, ArtFixture.ClassicSlots, SampleEntries());

            // Pins current behaviour: with the old index the largest item id is 0x3FFF and GetLegalItemId
            // turns anything above it into id 0, so the art of item 0 comes back.
            await Assert.That(client.Art.GetMaxItemId()).IsEqualTo(0x3FFF);
            Bitmap folded = client.Art.GetStatic(0x5000);
            await Assert.That(Pixels.Format(Pixels.Read(folded)))
                .IsEqualTo(Pixels.Format(ArtFixture.StaticPixels(0)));

            // Unchecked, the id is looked up as is and falls outside the 0x4100 slot index.
            await Assert.That(client.Art.GetStatic(0x5000, false)).IsNull();
        }

        [Test]
        public async Task Index_length_selects_the_item_id_limit()
        {
            foreach ((int slots, bool highSeas, int maxId) in new[]
            {
                (ArtFixture.ClassicSlots, false, 0x3FFF),
                (0xC000, false, 0x7FFF),
                (ArtFixture.HighSeasSlots - 1, false, 0x3FFF),
                (ArtFixture.HighSeasSlots, true, 0xFFDC)
            })
            {
                using SyntheticDirectory dir = new SyntheticDirectory();
                ArtFixture.WriteIndexOnly(dir, slots);
                using UltimaClient client = dir.OpenClient();

                await Assert.That(client.Art.GetIdxLength()).IsEqualTo(slots);
                await Assert.That(client.Art.IsUOAHS()).IsEqualTo(highSeas);
                await Assert.That(client.Art.GetMaxItemId()).IsEqualTo(maxId);
            }
        }

        [Test]
        public async Task Unmodified_art_saves_back_to_the_same_bytes()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Dictionary<int, byte[]> entries = SampleEntries();
            using UltimaClient client = WriteSample(dir, ArtFixture.ClassicSlots, entries);

            client.Art.Save(dir.Output);

            (byte[] index, byte[] data) = ArtFixture.Build(ArtFixture.ClassicSlots, entries);
            await Assert.That(Pixels.Diff(dir.ReadOutput("artidx.mul"), index)).IsEqualTo("identical");
            await Assert.That(Pixels.Diff(dir.ReadOutput("art.mul"), data)).IsEqualTo("identical");
        }

        [Test]
        public async Task Save_stores_identical_images_once()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            // Not byte identical to the input on purpose: two lands and two statics share their pixels,
            // and Save points both rows at one copy.
            byte[] land = ArtFixture.EncodeLand(ArtFixture.LandRaw(4));
            byte[] item = ArtFixture.EncodeStatic(
                ArtFixture.StaticWidth, ArtFixture.StaticHeight, ArtFixture.StaticPixels(2));
            using UltimaClient client = WriteSample(dir, ArtFixture.ClassicSlots, new Dictionary<int, byte[]>
            {
                [1] = land,
                [2] = land,
                [ArtFixture.StaticBase + 1] = item,
                [ArtFixture.StaticBase + 2] = item
            });

            client.Art.Save(dir.Output);

            byte[] savedIndex = dir.ReadOutput("artidx.mul");
            byte[] savedData = dir.ReadOutput("art.mul");
            await Assert.That(savedData.Length).IsEqualTo(land.Length + item.Length);
            await Assert.That(BitConverter.ToInt32(savedIndex, 1 * 12)).IsEqualTo(BitConverter.ToInt32(savedIndex, 2 * 12));
            int staticRow = ArtFixture.StaticBase + 1;
            await Assert.That(BitConverter.ToInt32(savedIndex, staticRow * 12))
                .IsEqualTo(BitConverter.ToInt32(savedIndex, (staticRow + 1) * 12));

            // Both still read back as the same picture.
            using UltimaClient saved = dir.OpenOutputClient();
            Bitmap first = saved.Art.GetStatic(1);
            Bitmap second = saved.Art.GetStatic(2);
            await Assert.That(Pixels.Format(Pixels.Read(first))).IsEqualTo(Pixels.Format(Pixels.Read(second)));
            await Assert.That(Pixels.Format(Pixels.Read(first)))
                .IsEqualTo(Pixels.Format(ArtFixture.StaticPixels(2)));
        }

        [Test]
        public async Task Replaced_and_removed_art_is_what_a_save_writes()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = WriteSample(dir, ArtFixture.ClassicSlots, SampleEntries());

            ushort[] replacement = ArtFixture.StaticPixels(5);
            using (Bitmap bmp = Pixels.Create(ArtFixture.StaticWidth, ArtFixture.StaticHeight, replacement))
            {
                client.Art.ReplaceStatic(7, bmp);
                await Assert.That(client.Art.IsStaticModified(7)).IsTrue();
                client.Art.RemoveStatic(0);
                client.Art.RemoveLand(3);
                await Assert.That(client.Art.ModifiedCount).IsEqualTo(3);

                client.Art.Save(dir.Output);
            }

            await Assert.That(client.Art.ModifiedCount).IsEqualTo(0);

            using UltimaClient saved = dir.OpenOutputClient();
            await Assert.That(saved.Art.IsValidStatic(0)).IsFalse();
            await Assert.That(saved.Art.IsValidLand(3)).IsFalse();
            await Assert.That(saved.Art.IsValidLand(0)).IsTrue();
            Bitmap savedStatic = saved.Art.GetStatic(7);
            await Assert.That(Pixels.Format(Pixels.Read(savedStatic))).IsEqualTo(Pixels.Format(replacement));
        }

        [Test]
        public async Task Replacement_of_the_wrong_size_is_refused()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = WriteSample(dir, ArtFixture.ClassicSlots, SampleEntries());

            using Bitmap notALandTile = Pixels.Create(2, 2, new ushort[4]);
            await Assert.That(() => client.Art.ReplaceLand(0, notALandTile)).Throws<ArgumentException>();
        }

        [Test]
        public async Task Uop_art_reads_like_the_mul_and_saves_as_the_same_mul()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Dictionary<int, byte[]> entries = SampleEntries();

            List<UopEntry> uopEntries = new List<UopEntry>();
            foreach (KeyValuePair<int, byte[]> pair in entries)
            {
                uopEntries.Add(UopEntry.Stored("artlegacymul", ".tga", pair.Key, pair.Value));
            }

            dir.Write("artlegacymul.uop", UopFixture.Build(uopEntries));
            using UltimaClient client = dir.OpenClient();

            // The UOP has no index, so the High Seas layouts apply.
            await Assert.That(client.Art.IsUOAHS()).IsTrue();
            await Assert.That(client.Art.IsValidLand(3)).IsTrue();
            await Assert.That(client.Art.IsValidLand(1)).IsFalse();
            await Assert.That(client.Art.IsValidStatic(7)).IsTrue();
            await Assert.That(client.Art.IsValidStatic(6)).IsFalse();

            Bitmap land = client.Art.GetLand(0x3FFF);
            Bitmap item = client.Art.GetStatic(7);
            await Assert.That(Pixels.Format(Pixels.Read(land)))
                .IsEqualTo(Pixels.Format(ArtFixture.LandPixels(ArtFixture.LandRaw(3))));
            await Assert.That(Pixels.Format(Pixels.Read(item)))
                .IsEqualTo(Pixels.Format(ArtFixture.StaticPixels(1)));

            client.Art.Save(dir.Output);

            (byte[] index, byte[] data) = ArtFixture.Build(ArtFixture.HighSeasSlots, entries);
            await Assert.That(Pixels.Diff(dir.ReadOutput("artidx.mul"), index)).IsEqualTo("identical");
            await Assert.That(Pixels.Diff(dir.ReadOutput("art.mul"), data)).IsEqualTo("identical");
        }

        [Test]
        public async Task Uop_art_ignores_entries_with_names_the_sdk_never_asks_for()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("artlegacymul.uop", UopFixture.Build(new[]
            {
                UopEntry.Stored("artlegacymul", ".tga", ArtFixture.StaticBase + 2,
                    ArtFixture.EncodeStatic(ArtFixture.StaticWidth, ArtFixture.StaticHeight, ArtFixture.StaticPixels(3))),
                UopEntry.Unknown("build/artlegacymul/00000002.png", new byte[] { 1, 2, 3 })
            }));
            using UltimaClient client = dir.OpenClient();

            await Assert.That(client.Art.IsValidStatic(2)).IsTrue();
            await Assert.That(client.Art.IsValidLand(2)).IsFalse();
        }

        [Test]
        public async Task Uop_art_without_the_uop_signature_fails_the_reload()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            // The art is loaded (with no files) before the bad file appears, so the reload reads it.
            using UltimaClient client = dir.OpenClient();
            _ = client.Art;
            dir.Write("artlegacymul.uop", new byte[64]);
            client.Files.Repoint(dir.Path);

            // Pins current behaviour: Art.Reload lets the exception through, where Gumps.Reload
            // swallows it and loads no gumps.
            await Assert.That(() => client.Art.Reload()).Throws<ArgumentException>();

            // The failed read closed the file.
            File.Delete(dir.FilePath("artlegacymul.uop"));
            await Assert.That(File.Exists(dir.FilePath("artlegacymul.uop"))).IsFalse();
        }
    }
}
