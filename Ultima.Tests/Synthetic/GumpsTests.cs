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
using Ultima.Hues;
using Ultima.Imaging;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    public class GumpsTests
    {
        private const string UopPattern = "gumpartlegacymul";

        private static UltimaClient WriteMul(SyntheticDirectory dir, int slotCount, params (int Slot, ushort[] Pixels)[] gumps)
        {
            (byte[] index, byte[] data) = GumpFixture.Build(slotCount, gumps);
            dir.Write("gumpidx.mul", index);
            dir.Write("gumpart.mul", data);
            return dir.OpenClient();
        }

        [Test]
        public async Task Gump_decodes_runs_and_transparent_pixels()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = WriteMul(dir, 0x10000, (1, GumpFixture.Pixels6x3(0)), (5, GumpFixture.Pixels6x3(2)));

            UoImage bmp = client.Gumps.GetGump(5);
            await Assert.That(bmp.Width).IsEqualTo(GumpFixture.Width);
            await Assert.That(bmp.Height).IsEqualTo(GumpFixture.Height);
            await Assert.That(Pixels.Format(Pixels.Read(bmp))).IsEqualTo(Pixels.Format(GumpFixture.Pixels6x3(2)));
            await Assert.That(client.Gumps.IsValidIndex(5)).IsTrue();
            await Assert.That(client.Gumps.IsValidIndex(1)).IsTrue();
        }

        [Test]
        public async Task Hand_written_gump_bytes_decode_to_the_expected_pixels()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            // Row offsets 2 and 4 (in int32 units), then (color, run) pairs: row 0 is red, a gap;
            // row 1 is a gap, green. Colors are stored with bit 15 flipped.
            byte[] payload =
            {
                2, 0, 0, 0, 4, 0, 0, 0,
                0x00, 0x7C, 1, 0, 0, 0, 1, 0,
                0, 0, 1, 0, 0xE0, 0x03, 1, 0
            };
            (byte[] index, byte[] data) = MulFixture.Build(
                new[] { new MulEntry(payload, GumpFixture.Extra(2, 2)) }, -1, 0, 0);
            dir.Write("gumpidx.mul", index);
            dir.Write("gumpart.mul", data);
            using UltimaClient client = dir.OpenClient();

            UoImage bmp = client.Gumps.GetGump(0);
            await Assert.That(Pixels.Format(Pixels.Read(bmp)))
                .IsEqualTo(Pixels.Format(new ushort[] { 0xFC00, 0x0000, 0x0000, 0x83E0 }));
        }

        [Test]
        public async Task Unused_out_of_range_and_empty_gumps_are_invalid()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            (byte[] index, byte[] data) = MulFixture.Build(new[]
            {
                null,
                new MulEntry(new byte[8], GumpFixture.Extra(0, 3)),
                new MulEntry(new byte[4], GumpFixture.Extra(6, 3))
            }, -1, 0, 0);
            dir.Write("gumpidx.mul", index);
            dir.Write("gumpart.mul", data);
            using UltimaClient client = dir.OpenClient();

            // Gumps.GetCount is the id space (0x12000), not the number of idx rows.
            await Assert.That(client.Gumps.GetCount()).IsEqualTo(0x12000);
            await Assert.That(client.Gumps.IsValidIndex(0)).IsFalse();
            await Assert.That(client.Gumps.GetGump(0)).IsNull();
            // width 0 in the idx extra
            await Assert.That(client.Gumps.IsValidIndex(1)).IsFalse();
            // an idx row whose row offsets cannot be read
            await Assert.That(client.Gumps.GetGump(2)).IsNull();
            foreach (int id in new[] { -1, 0x12000, int.MaxValue })
            {
                await Assert.That(client.Gumps.IsValidIndex(id)).IsFalse();
                await Assert.That(client.Gumps.GetGump(id)).IsNull();
            }
        }

        [Test]
        public async Task Raw_gump_returns_the_payload_and_its_size()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = WriteMul(dir, 0x10000, (3, GumpFixture.Pixels6x3(1)));

            byte[] raw = client.Gumps.GetRawGump(3, out int width, out int height);

            await Assert.That(width).IsEqualTo(6);
            await Assert.That(height).IsEqualTo(3);
            await Assert.That(Convert.ToHexString(raw))
                .IsEqualTo(Convert.ToHexString(GumpFixture.Encode(6, 3, GumpFixture.Pixels6x3(1))));
        }

        [Test]
        public async Task Hue_is_applied_to_a_copy_and_not_to_the_cached_gump()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = WriteMul(dir, 0x10000, (3, GumpFixture.Pixels6x3(0)));

            Hue hue = new Hue(1);
            for (int i = 0; i < 32; ++i)
            {
                hue.Colors[i] = (ushort)(0x0100 + i);
            }

            UoImage hued = client.Gumps.GetGump(3, hue, false, out bool _);
            ushort[] expected = GumpFixture.Pixels6x3(0);
            for (int i = 0; i < expected.Length; ++i)
            {
                if (expected[i] != 0)
                {
                    expected[i] = (ushort)(hue.Colors[(expected[i] >> 10) & 0x1F] | 0x8000);
                }
            }

            await Assert.That(Pixels.Format(Pixels.Read(hued))).IsEqualTo(Pixels.Format(expected));
            await Assert.That(Pixels.Format(Pixels.Read(client.Gumps.GetGump(3))))
                .IsEqualTo(Pixels.Format(GumpFixture.Pixels6x3(0)));
        }

        [Test]
        public async Task Unmodified_gumps_save_back_to_the_same_bytes()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = WriteMul(dir, 0x10000, (1, GumpFixture.Pixels6x3(0)), (5, GumpFixture.Pixels6x3(2)), (0xFFFF, GumpFixture.Pixels6x3(4)));

            client.Gumps.Save(dir.Output);

            (byte[] index, byte[] data) = GumpFixture.Build(
                0x10000, (1, GumpFixture.Pixels6x3(0)), (5, GumpFixture.Pixels6x3(2)), (0xFFFF, GumpFixture.Pixels6x3(4)));
            await Assert.That(Pixels.Diff(dir.ReadOutput("gumpidx.mul"), index)).IsEqualTo("identical");
            await Assert.That(Pixels.Diff(dir.ReadOutput("gumpart.mul"), data)).IsEqualTo("identical");
        }

        [Test]
        public async Task Save_keeps_index_rows_up_to_a_gump_above_the_usual_count()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = WriteMul(dir, 0x11001, (0x11000, GumpFixture.Pixels6x3(1)));

            client.Gumps.Save(dir.Output);

            (byte[] index, byte[] data) = GumpFixture.Build(0x11001, (0x11000, GumpFixture.Pixels6x3(1)));
            await Assert.That(Pixels.Diff(dir.ReadOutput("gumpidx.mul"), index)).IsEqualTo("identical");
            await Assert.That(Pixels.Diff(dir.ReadOutput("gumpart.mul"), data)).IsEqualTo("identical");
        }

        [Test]
        public async Task Replaced_and_removed_gumps_are_what_a_save_writes()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = WriteMul(dir, 0x10000, (1, GumpFixture.Pixels6x3(0)), (2, GumpFixture.Pixels6x3(1)));

            ushort[] replacement = GumpFixture.Pixels6x3(7);
            client.Gumps.ReplaceGump(1, Pixels.Image(6, 3, replacement));
            client.Gumps.RemoveGump(2);
            await Assert.That(client.Gumps.IsModified(1)).IsTrue();
            await Assert.That(client.Gumps.IsModified(2)).IsTrue();
            await Assert.That(client.Gumps.IsModified(3)).IsFalse();
            client.Gumps.Save(dir.Output);

            using UltimaClient saved = dir.OpenOutputClient();
            await Assert.That(saved.Gumps.IsValidIndex(2)).IsFalse();
            await Assert.That(Pixels.Format(Pixels.Read(saved.Gumps.GetGump(1)))).IsEqualTo(Pixels.Format(replacement));
        }

        [Test]
        public async Task Uop_gumps_read_stored_and_compressed_entries_and_save_as_the_same_mul()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            byte[] stored = GumpFixture.Encode(6, 3, GumpFixture.Pixels6x3(1));
            byte[] zlib = GumpFixture.Encode(6, 3, GumpFixture.Pixels6x3(2));
            dir.Write("gumpartlegacymul.uop", UopFixture.Build(new[]
            {
                UopEntry.Stored(UopPattern, ".tga", 5, UopFixture.WithExtra(6, 3, stored)),
                // compressed entries carry the width and height inside the compressed bytes
                UopEntry.Zlib(UopPattern, ".tga", 9, UopFixture.WithExtra(6, 3, zlib)),
                // a 0x0 placeholder like the ones the shipped files have
                UopEntry.Zlib(UopPattern, ".tga", 11, UopFixture.WithExtra(0, 0, Array.Empty<byte>()))
            }));
            using UltimaClient client = dir.OpenClient();

            await Assert.That(client.Gumps.IsValidIndex(5)).IsTrue();
            await Assert.That(client.Gumps.IsValidIndex(9)).IsTrue();
            await Assert.That(client.Gumps.IsValidIndex(11)).IsFalse();
            await Assert.That(client.Gumps.IsValidIndex(6)).IsFalse();
            await Assert.That(client.Gumps.GetGump(11)).IsNull();
            await Assert.That(Pixels.Format(Pixels.Read(client.Gumps.GetGump(5)))).IsEqualTo(Pixels.Format(GumpFixture.Pixels6x3(1)));
            await Assert.That(Pixels.Format(Pixels.Read(client.Gumps.GetGump(9)))).IsEqualTo(Pixels.Format(GumpFixture.Pixels6x3(2)));

            byte[] raw = client.Gumps.GetRawGump(9, out int width, out int height);
            await Assert.That(width).IsEqualTo(6);
            await Assert.That(height).IsEqualTo(3);
            await Assert.That(Convert.ToHexString(raw)).IsEqualTo(Convert.ToHexString(zlib));

            client.Gumps.Save(dir.Output);

            (byte[] index, byte[] data) = GumpFixture.Build(
                0x10000, (5, GumpFixture.Pixels6x3(1)), (9, GumpFixture.Pixels6x3(2)));
            await Assert.That(Pixels.Diff(dir.ReadOutput("gumpidx.mul"), index)).IsEqualTo("identical");
            await Assert.That(Pixels.Diff(dir.ReadOutput("gumpart.mul"), data)).IsEqualTo("identical");
        }

        [Test]
        public async Task Uop_gump_reads_width_and_height_from_the_extra_in_the_right_order()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            // 6 wide and 3 high, not square, so a swap would show.
            dir.Write("gumpartlegacymul.uop", UopFixture.Build(new[]
            {
                UopEntry.Stored(UopPattern, ".tga", 2,
                    UopFixture.WithExtra(6, 3, GumpFixture.Encode(6, 3, GumpFixture.Pixels6x3(0))))
            }));
            using UltimaClient client = dir.OpenClient();

            UoImage bmp = client.Gumps.GetGump(2);
            await Assert.That(bmp.Width).IsEqualTo(6);
            await Assert.That(bmp.Height).IsEqualTo(3);
            client.Gumps.TryGetGumpDimensions(2, out int width, out int height);
            await Assert.That(width).IsEqualTo(6);
            await Assert.That(height).IsEqualTo(3);
        }

        [Test]
        public async Task Uop_with_a_bad_signature_loads_no_gumps()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("gumpartlegacymul.uop", new byte[64]);
            using UltimaClient client = dir.OpenClient();

            // Unlike Art.Reload, an unreadable file is swallowed and every gump reads as missing.
            client.Gumps.Reload();

            await Assert.That(client.Gumps.IsValidIndex(0)).IsFalse();
            await Assert.That(client.Gumps.GetGump(0)).IsNull();
        }
    }
}
