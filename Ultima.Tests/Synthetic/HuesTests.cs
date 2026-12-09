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
using System.IO;
using System.Threading.Tasks;
using Ultima.Helpers;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    [NotInParallel(TestClient.StaticsKey)]
    public class HuesTests
    {
        private static void Write(SyntheticDirectory dir, byte[] hues)
        {
            dir.Write("hues.mul", hues);
            dir.Activate();
            Hues.Initialize();
        }

        // transparent, gray 10, red, opaque black, white, green
        private static ushort[] SamplePixels()
        {
            return new ushort[] { 0x0000, 0xA94A, 0xFC00, 0x8000, 0xFFFF, 0x83E0 };
        }

        private static Hue SampleHue()
        {
            Hue hue = new Hue(1);
            for (int i = 0; i < 32; ++i)
            {
                hue.Colors[i] = (ushort)(0x0100 + i);
            }

            return hue;
        }

        [Test]
        public async Task Hues_are_read_with_colors_table_range_and_name()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, HueFixture.Build(2));

            await Assert.That(Hues.List.Length).IsEqualTo(3000);
            HueSpec expected = HueFixture.Default(11);
            Hue hue = Hues.List[11];
            await Assert.That(hue.Index).IsEqualTo(11);
            await Assert.That(hue.Name).IsEqualTo("Hue 11");
            await Assert.That(hue.TableStart).IsEqualTo(expected.TableStart);
            await Assert.That(hue.TableEnd).IsEqualTo(expected.TableEnd);
            await Assert.That(string.Join(",", hue.Colors)).IsEqualTo(string.Join(",", expected.Colors));

            // past the end of the file the slots are placeholders
            await Assert.That(Hues.List[16].Name).IsEqualTo("Null");
            await Assert.That(Hues.List[16].Colors[5]).IsEqualTo((ushort)0);
            await Assert.That(Hues.List[2999].Name).IsEqualTo("Null");
        }

        [Test]
        public async Task Missing_file_leaves_only_placeholders()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Activate();
            Hues.Initialize();

            await Assert.That(Hues.List.Length).IsEqualTo(3000);
            await Assert.That(Hues.List[0].Name).IsEqualTo("Null");
        }

        [Test]
        public async Task Colors_outside_the_valid_range_are_clamped_to_one_and_names_are_cleaned()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, HueFixture.Build(1, index =>
            {
                HueSpec spec = HueFixture.Default(index);
                if (index == 0)
                {
                    spec.Colors[0] = 0;
                    spec.Colors[1] = 0x8001;
                    spec.Name = "line\nbreak";
                }
                else if (index == 1)
                {
                    spec.Name = "exactly twenty chars";
                }
                else if (index == 2)
                {
                    spec.Name = "cut\0hidden";
                }

                return spec;
            }));

            // Pins current behaviour: the loader treats 0 and anything with bit 15 set as the color 1.
            await Assert.That(Hues.List[0].Colors[0]).IsEqualTo((ushort)1);
            await Assert.That(Hues.List[0].Colors[1]).IsEqualTo((ushort)1);
            await Assert.That(Hues.List[0].Name).IsEqualTo("line break");
            await Assert.That(Hues.List[1].Name).IsEqualTo("exactly twenty chars");
            await Assert.That(Hues.List[2].Name).IsEqualTo("cut");
        }

        [Test]
        public async Task GetHue_masks_the_id_and_falls_back_to_hue_zero()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, HueFixture.Build(2));

            await Assert.That(Hues.GetHue(3).Index).IsEqualTo(3);
            // the client sets 0x8000 on an item hue to mean "partial hue"; the mask drops it
            await Assert.That(Hues.GetHue(0x4000 | 3).Index).IsEqualTo(3);
            await Assert.That(Hues.GetHue(3000).Index).IsEqualTo(0);
            await Assert.That(Hues.GetHue(-1).Index).IsEqualTo(0);
        }

        [Test]
        public async Task Hue_color_expands_five_bit_channels()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, HueFixture.Build(1, index =>
            {
                HueSpec spec = HueFixture.Default(index);
                spec.Colors[0] = 0x7C00;
                spec.Colors[1] = 0x03E0;
                spec.Colors[2] = 0x001F;
                return spec;
            }));

            Hue hue = Hues.List[0];
            await Assert.That(hue.GetColor(0)).IsEqualTo(Color.FromArgb(248, 0, 0));
            await Assert.That(hue.GetColor(1)).IsEqualTo(Color.FromArgb(0, 248, 0));
            await Assert.That(hue.GetColor(2)).IsEqualTo(Color.FromArgb(0, 0, 248));
        }

        [Test]
        public async Task Hue_applied_to_a_bitmap_recolors_every_opaque_pixel_by_its_red_level()
        {
            Bitmap bmp = Pixels.Create(3, 2, SamplePixels());

            SampleHue().ApplyTo(bmp, false);

            // Colors[i] = 0x0100 + i, chosen by the 5 bit red channel, bit 15 set; transparent stays.
            await Assert.That(Pixels.Format(Pixels.Read(bmp)))
                .IsEqualTo(Pixels.Format(new ushort[] { 0x0000, 0x810A, 0x811F, 0x8100, 0x811F, 0x8100 }));
        }

        [Test]
        public async Task Hue_applied_to_gray_pixels_only_leaves_colored_pixels_alone()
        {
            Bitmap bmp = Pixels.Create(3, 2, SamplePixels());

            SampleHue().ApplyTo(bmp, true);

            await Assert.That(Pixels.Format(Pixels.Read(bmp)))
                .IsEqualTo(Pixels.Format(new ushort[] { 0x0000, 0x810A, 0xFC00, 0x8100, 0x811F, 0x83E0 }));
        }

        [Test]
        public async Task Static_apply_with_a_color_table_matches_the_instance_apply()
        {
            Hue hue = SampleHue();

            foreach (bool grayOnly in new[] { false, true })
            {
                Bitmap viaInstance = Pixels.Create(3, 2, SamplePixels());
                Bitmap viaTable = Pixels.Create(3, 2, SamplePixels());

                hue.ApplyTo(viaInstance, grayOnly);
                HueHelpers.ApplyTo(viaTable, hue.Colors, grayOnly);

                await Assert.That(Pixels.Format(Pixels.Read(viaTable)))
                    .IsEqualTo(Pixels.Format(Pixels.Read(viaInstance)));
            }
        }

        [Test]
        public async Task Unmodified_hues_save_back_to_the_same_bytes()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            byte[] file = HueFixture.Build(3);
            Write(dir, file);

            Hues.Save(dir.Output);

            await Assert.That(Pixels.Diff(dir.ReadOutput("hues.mul"), file)).IsEqualTo("identical");
        }

        [Test]
        public async Task Edited_hue_is_saved_and_read_back()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, HueFixture.Build(2));

            Hues.List[5].Name = "Renamed";
            Hues.List[5].Colors[3] = 0x1234;
            Hues.List[5].TableStart = 7;
            Hues.Save(dir.Output);

            TestClient.PointAt(dir.Output);
            Hues.Initialize();
            await Assert.That(Hues.List[5].Name).IsEqualTo("Renamed");
            await Assert.That(Hues.List[5].Colors[3]).IsEqualTo((ushort)0x1234);
            await Assert.That(Hues.List[5].TableStart).IsEqualTo((ushort)7);
            await Assert.That(Hues.List[6].Name).IsEqualTo("Hue 6");
        }

        [Test]
        public async Task Hue_survives_an_export_and_import()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, HueFixture.Build(1));
            string file = dir.FilePath("hue.txt");

            Hues.List[4].Export(file);
            Hue copy = new Hue(0);
            copy.Import(file);

            await Assert.That(copy.Name).IsEqualTo("Hue 4");
            await Assert.That(copy.TableStart).IsEqualTo(Hues.List[4].TableStart);
            await Assert.That(copy.TableEnd).IsEqualTo(Hues.List[4].TableEnd);
            await Assert.That(string.Join(",", copy.Colors)).IsEqualTo(string.Join(",", Hues.List[4].Colors));
            await Assert.That(File.Exists(file)).IsTrue();
        }
    }
}
