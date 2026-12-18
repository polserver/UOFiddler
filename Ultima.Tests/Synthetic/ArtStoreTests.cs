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
using Ultima.Art;
using Ultima.Imaging;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    public class ArtStoreTests
    {
        /// <summary>
        /// Land 3 and static 7 made of <paramref name="seed"/>.
        /// </summary>
        private static Dictionary<int, byte[]> Entries(int seed)
        {
            return new Dictionary<int, byte[]>
            {
                [3] = ArtFixture.EncodeLand(ArtFixture.LandRaw(seed)),
                [ArtFixture.StaticBase + 7] = ArtFixture.EncodeStatic(
                    ArtFixture.StaticWidth, ArtFixture.StaticHeight, ArtFixture.StaticPixels(seed))
            };
        }

        internal static (byte[] Index, byte[] Data) Write(SyntheticDirectory dir, int slotCount, int seed)
        {
            (byte[] index, byte[] data) = ArtFixture.Build(slotCount, Entries(seed));
            dir.Write("artidx.mul", index);
            dir.Write("art.mul", data);
            return (index, data);
        }

        internal static string LandPixels(int seed)
        {
            return Pixels.Format(ArtFixture.LandPixels(ArtFixture.LandRaw(seed)));
        }

        internal static string StaticPixels(int seed)
        {
            return Pixels.Format(ArtFixture.StaticPixels(seed));
        }

        private static bool CanDelete(string path)
        {
            try
            {
                File.Delete(path);
                return true;
            }
            catch (IOException)
            {
                return false;
            }
        }

        [Test]
        public async Task Two_clients_read_their_own_art_and_layout()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Write(firstDir, ArtFixture.ClassicSlots, 1);
            Write(secondDir, ArtFixture.HighSeasSlots, 2);

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            await Assert.That(first.Art.IsUOAHS()).IsFalse();
            await Assert.That(second.Art.IsUOAHS()).IsTrue();
            await Assert.That(first.Art.GetMaxItemId()).IsEqualTo(0x3FFF);
            await Assert.That(second.Art.GetMaxItemId()).IsEqualTo(0xFFDC);

            // Interleaved reads: each store seeks its own file.
            await Assert.That(Pixels.Format(Pixels.Read(first.Art.GetLand(3)))).IsEqualTo(LandPixels(1));
            await Assert.That(Pixels.Format(Pixels.Read(second.Art.GetLand(3)))).IsEqualTo(LandPixels(2));
            await Assert.That(Pixels.Format(Pixels.Read(first.Art.GetStatic(7)))).IsEqualTo(StaticPixels(1));
            await Assert.That(Pixels.Format(Pixels.Read(second.Art.GetStatic(7)))).IsEqualTo(StaticPixels(2));

            await Assert.That(first.Art.IsValidStatic(7)).IsTrue();
            await Assert.That(second.Art.IsValidStatic(8)).IsFalse();
        }

        [Test]
        public async Task An_edit_and_a_save_on_one_client_leave_the_other_alone()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Write(firstDir, ArtFixture.ClassicSlots, 1);
            (byte[] secondIndex, byte[] secondData) = Write(secondDir, ArtFixture.ClassicSlots, 2);

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            UoImage replacement = UoImage.FromArgb1555(
                ArtFixture.StaticWidth, ArtFixture.StaticHeight, ArtFixture.StaticPixels(5));
            first.Art.ReplaceStatic(7, replacement);
            first.Art.RemoveLand(3);

            await Assert.That(first.Art.Modified).IsTrue();
            await Assert.That(first.Art.ModifiedCount).IsEqualTo(2);
            await Assert.That(second.Art.Modified).IsFalse();
            await Assert.That(second.Art.ModifiedCount).IsEqualTo(0);
            await Assert.That(first.Art.GetLand(3)).IsNull();
            await Assert.That(Pixels.Format(Pixels.Read(second.Art.GetLand(3)))).IsEqualTo(LandPixels(2));
            await Assert.That(Pixels.Format(Pixels.Read(second.Art.GetStatic(7)))).IsEqualTo(StaticPixels(2));

            List<int> reports = new List<int>();
            first.Art.Save(firstDir.Output, new ListProgress(reports));

            await Assert.That(reports.Count).IsEqualTo(ArtFixture.ClassicSlots);
            await Assert.That(reports[0]).IsEqualTo(1);
            await Assert.That(reports[^1]).IsEqualTo(ArtFixture.ClassicSlots);
            await Assert.That(first.Art.ModifiedCount).IsEqualTo(0);

            (byte[] expectedIndex, byte[] expectedData) = ArtFixture.Build(ArtFixture.ClassicSlots, new Dictionary<int, byte[]>
            {
                [ArtFixture.StaticBase + 7] = ArtFixture.EncodeStatic(
                    ArtFixture.StaticWidth, ArtFixture.StaticHeight, ArtFixture.StaticPixels(5))
            });
            await Assert.That(Convert.ToHexString(firstDir.ReadOutput("artidx.mul"))).IsEqualTo(Convert.ToHexString(expectedIndex));
            await Assert.That(Convert.ToHexString(firstDir.ReadOutput("art.mul"))).IsEqualTo(Convert.ToHexString(expectedData));

            await Assert.That(File.Exists(Path.Combine(secondDir.Output, "art.mul"))).IsFalse();
            await Assert.That(Convert.ToHexString(secondDir.Read("artidx.mul"))).IsEqualTo(Convert.ToHexString(secondIndex));
            await Assert.That(Convert.ToHexString(secondDir.Read("art.mul"))).IsEqualTo(Convert.ToHexString(secondData));
        }

        [Test]
        [Arguments(true)]
        [Arguments(false)]
        public async Task GetStatic_ReturnsFrozen(bool cacheData)
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, ArtFixture.ClassicSlots, 1);
            using UltimaClient client = new UltimaClient(
                ClientFiles.FromDirectory(dir.Path), new ClientOptions { CacheData = cacheData });

            UoImage item = client.Art.GetStatic(7);
            UoImage land = client.Art.GetLand(3);
            await Assert.That(item.IsFrozen).IsTrue();
            await Assert.That(land.IsFrozen).IsTrue();
            await Assert.That(() => { item.GetWritablePixels16(); }).Throws<InvalidOperationException>();
            await Assert.That(() => { land.GetWritablePixels16(); }).Throws<InvalidOperationException>();

            // An editor works on a clone; handing it to the store freezes it.
            UoImage edited = item.Clone();
            edited.GetWritablePixels16()[0] = 0x801F;
            client.Art.ReplaceStatic(7, edited);

            await Assert.That(edited.IsFrozen).IsTrue();
            await Assert.That(client.Art.GetStatic(7)).IsSameReferenceAs(edited);
            await Assert.That(Pixels.Format(Pixels.Read(item))).IsEqualTo(StaticPixels(1));
        }

        [Test]
        public async Task Replace_refuses_images_that_are_not_Argb1555()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, ArtFixture.ClassicSlots, 1);
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            UoImage argb32 = new UoImage(44, 44, UoPixelFormat.Argb32);
            await Assert.That(() => client.Art.ReplaceStatic(7, argb32)).Throws<ArgumentException>();
            await Assert.That(() => client.Art.ReplaceLand(3, argb32)).Throws<ArgumentException>();
            await Assert.That(client.Art.ModifiedCount).IsEqualTo(0);
        }

        [Test]
        public async Task The_cache_capacity_comes_from_the_clients_options()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, ArtFixture.ClassicSlots, 1);

            // A cache of one keeps a single bitmap: reading the static evicts the land tile.
            using UltimaClient client = new UltimaClient(
                ClientFiles.FromDirectory(dir.Path), new ClientOptions { CacheCapacityArt = 1 });
            UoImage land = client.Art.GetLand(3);
            await Assert.That(client.Art.GetLand(3)).IsSameReferenceAs(land);
            _ = client.Art.GetStatic(7);
            await Assert.That(client.Art.GetLand(3)).IsNotSameReferenceAs(land);

            client.Art.SetCacheCapacity(8);
            UoImage again = client.Art.GetLand(3);
            _ = client.Art.GetStatic(7);
            await Assert.That(client.Art.GetLand(3)).IsSameReferenceAs(again);
        }

        [Test]
        public async Task Save_does_not_cache_the_entries_it_reads()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            (byte[] index, byte[] data) = Write(dir, ArtFixture.ClassicSlots, 1);

            // A cache of one: had the save cached land 3, the static read before it would be evicted.
            using UltimaClient client = new UltimaClient(
                ClientFiles.FromDirectory(dir.Path), new ClientOptions { CacheCapacityArt = 1 });
            UoImage read = client.Art.GetStatic(7);

            client.Art.Save(dir.Output);

            await Assert.That(client.Art.GetStatic(7)).IsSameReferenceAs(read);
            await Assert.That(Pixels.Format(Pixels.Read(read))).IsEqualTo(StaticPixels(1));
            await Assert.That(Convert.ToHexString(dir.ReadOutput("artidx.mul"))).IsEqualTo(Convert.ToHexString(index));
            await Assert.That(Convert.ToHexString(dir.ReadOutput("art.mul"))).IsEqualTo(Convert.ToHexString(data));
        }

        [Test]
        public async Task Save_keeps_cached_and_replaced_art_usable()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, ArtFixture.ClassicSlots, 1);

            using UltimaClient client = new UltimaClient(
                ClientFiles.FromDirectory(dir.Path), new ClientOptions { CacheCapacityArt = 1 });
            UoImage replacement = UoImage.FromArgb1555(
                ArtFixture.StaticWidth, ArtFixture.StaticHeight, ArtFixture.StaticPixels(5));
            client.Art.ReplaceStatic(7, replacement);
            UoImage land = client.Art.GetLand(3);

            client.Art.Save(dir.Output);

            await Assert.That(client.Art.GetLand(3)).IsSameReferenceAs(land);
            await Assert.That(client.Art.GetStatic(7)).IsSameReferenceAs(replacement);
            await Assert.That(Pixels.Format(Pixels.Read(land))).IsEqualTo(LandPixels(1));
            await Assert.That(Pixels.Format(Pixels.Read(replacement))).IsEqualTo(StaticPixels(5));

            (byte[] expectedIndex, byte[] expectedData) = ArtFixture.Build(ArtFixture.ClassicSlots, new Dictionary<int, byte[]>
            {
                [3] = ArtFixture.EncodeLand(ArtFixture.LandRaw(1)),
                [ArtFixture.StaticBase + 7] = ArtFixture.EncodeStatic(
                    ArtFixture.StaticWidth, ArtFixture.StaticHeight, ArtFixture.StaticPixels(5))
            });
            await Assert.That(Convert.ToHexString(dir.ReadOutput("artidx.mul"))).IsEqualTo(Convert.ToHexString(expectedIndex));
            await Assert.That(Convert.ToHexString(dir.ReadOutput("art.mul"))).IsEqualTo(Convert.ToHexString(expectedData));
        }

        [Test]
        public async Task Disposing_a_client_releases_its_art_file()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, ArtFixture.ClassicSlots, 1);

            UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            await Assert.That(client.Art.GetRawLand(3)).IsNotNull();
            // Only Windows refuses to delete a file that is open without a lock.
            if (OperatingSystem.IsWindows())
            {
                await Assert.That(CanDelete(dir.FilePath("art.mul"))).IsFalse();
            }

            client.Dispose();

            await Assert.That(CanDelete(dir.FilePath("art.mul"))).IsTrue();
            await Assert.That(CanDelete(dir.FilePath("artidx.mul"))).IsTrue();
            await Assert.That(() => client.Art.GetRawLand(3)).Throws<ObjectDisposedException>();
        }

        [Test]
        public async Task Reloading_releases_the_previous_art_file()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using SyntheticDirectory other = new SyntheticDirectory();
            Write(dir, ArtFixture.ClassicSlots, 1);
            Write(other, ArtFixture.ClassicSlots, 2);

            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            await Assert.That(client.Art.GetRawLand(3)).IsNotNull();

            client.Files.Repoint(other.Path);
            client.Art.Reload();

            await Assert.That(CanDelete(dir.FilePath("art.mul"))).IsTrue();
            await Assert.That(Pixels.Format(Pixels.Read(client.Art.GetLand(3)))).IsEqualTo(LandPixels(2));
        }

        /// <summary>
        /// An opaque static of the given size; either side may be 0.
        /// </summary>
        private static byte[] Static(int width, int height, int seed)
        {
            ushort[] pixels = new ushort[width * height];
            for (int i = 0; i < pixels.Length; ++i)
            {
                pixels[i] = (ushort)(0x8000 | ((i + seed) & 0x7FFF));
            }

            return ArtFixture.EncodeStatic(width, height, pixels);
        }

        /// <summary>
        /// Statics 1, 2, 4, 6, 8 and 9 are sized, 3 is 0 wide, 5 is 0 high, 7 is 0 by 0; land 3 is the
        /// first entry of the file.
        /// </summary>
        private static Dictionary<int, byte[]> ValidityEntries()
        {
            return new Dictionary<int, byte[]>
            {
                [3] = ArtFixture.EncodeLand(ArtFixture.LandRaw(1)),
                [ArtFixture.StaticBase + 1] = Static(5, 4, 1),
                [ArtFixture.StaticBase + 2] = Static(1, 1, 2),
                [ArtFixture.StaticBase + 3] = Static(0, 4, 3),
                [ArtFixture.StaticBase + 4] = Static(3, 2, 4),
                [ArtFixture.StaticBase + 5] = Static(4, 0, 5),
                [ArtFixture.StaticBase + 6] = Static(2, 7, 6),
                [ArtFixture.StaticBase + 7] = Static(0, 0, 7),
                [ArtFixture.StaticBase + 8] = Static(6, 6, 8),
                [ArtFixture.StaticBase + 9] = Static(1, 9, 9)
            };
        }

        private static async Task AssertBatchMatchesPerId(IArtStore art, params int[] expectedValid)
        {
            bool[] batch = art.GetValidStatics();

            await Assert.That(batch.Length).IsEqualTo(art.GetMaxItemId() + 1);

            List<int> batchValid = new List<int>();
            List<int> perIdValid = new List<int>();
            for (int id = 0; id < batch.Length; ++id)
            {
                if (batch[id])
                {
                    batchValid.Add(id);
                }

                if (art.IsValidStatic(id))
                {
                    perIdValid.Add(id);
                }
            }

            await Assert.That(string.Join(",", batchValid)).IsEqualTo(string.Join(",", perIdValid));
            await Assert.That(string.Join(",", batchValid)).IsEqualTo(string.Join(",", expectedValid));
        }

        [Test]
        public async Task Batch_validity_matches_the_per_id_check_on_a_mul()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            (byte[] index, byte[] data) = ArtFixture.Build(ArtFixture.ClassicSlots, ValidityEntries());

            // Static 9 points past the end of art.mul.
            BitConverter.GetBytes(data.Length + 100).CopyTo(index, (ArtFixture.StaticBase + 9) * 12);
            dir.Write("artidx.mul", index);
            dir.Write("art.mul", data);

            using UltimaClient client = dir.OpenClient();
            await AssertBatchMatchesPerId(client.Art, 1, 2, 4, 6, 8);

            // Removed, replaced (into a 0 wide slot and an unused one) and cached entries.
            UoImage replacement = UoImage.FromArgb1555(
                ArtFixture.StaticWidth, ArtFixture.StaticHeight, ArtFixture.StaticPixels(5));
            client.Art.RemoveStatic(2);
            client.Art.ReplaceStatic(3, replacement);
            client.Art.ReplaceStatic(0x100, replacement);
            _ = client.Art.GetStatic(4);
            await AssertBatchMatchesPerId(client.Art, 1, 3, 4, 6, 8, 0x100);
        }

        [Test]
        public async Task Batch_validity_matches_the_per_id_check_with_verdata_patches()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            (byte[] index, byte[] data) = ArtFixture.Build(ArtFixture.ClassicSlots, ValidityEntries());
            dir.Write("artidx.mul", index);
            dir.Write("art.mul", data);

            // Patches fill an unused slot, size a 0 wide static and empty a sized one.
            dir.Write("verdata.mul", VerdataFixture.Build(
                (VerdataFixture.ArtFile, ArtFixture.StaticBase + 20, 0, Static(2, 2, 20)),
                (VerdataFixture.ArtFile, ArtFixture.StaticBase + 3, 0, Static(2, 2, 3)),
                (VerdataFixture.ArtFile, ArtFixture.StaticBase + 6, 0, Static(0, 2, 6))));

            using UltimaClient client = dir.OpenClient();
            await AssertBatchMatchesPerId(client.Art, 1, 2, 3, 4, 8, 9, 20);
        }

        [Test]
        public async Task Batch_validity_matches_the_per_id_check_on_a_uop()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            List<UopEntry> uopEntries = new List<UopEntry>();
            foreach (KeyValuePair<int, byte[]> pair in ValidityEntries())
            {
                uopEntries.Add(UopEntry.Stored("artlegacymul", ".tga", pair.Key, pair.Value));
            }

            // A static at the top of the High Seas range.
            uopEntries.Add(UopEntry.Stored("artlegacymul", ".tga", ArtFixture.StaticBase + 0xFFDC, Static(3, 3, 11)));
            dir.Write("artlegacymul.uop", UopFixture.Build(uopEntries));

            using UltimaClient client = dir.OpenClient();
            await Assert.That(client.Art.IsUOAHS()).IsTrue();
            await AssertBatchMatchesPerId(client.Art, 1, 2, 4, 6, 8, 9, 0xFFDC);
        }

        [Test]
        public async Task In_memory_edits_are_reported_until_reload_even_after_a_save()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, ArtFixture.ClassicSlots, 1);

            using UltimaClient client = dir.OpenClient();
            _ = client.Art.GetStatic(7);
            _ = client.Art.GetLand(3);
            await Assert.That(client.Art.IsStaticEditedInMemory(7)).IsFalse();
            await Assert.That(client.Art.IsLandEditedInMemory(3)).IsFalse();

            UoImage replacement = UoImage.FromArgb1555(
                ArtFixture.StaticWidth, ArtFixture.StaticHeight, ArtFixture.StaticPixels(5));
            client.Art.ReplaceStatic(7, replacement);
            client.Art.RemoveStatic(8);
            client.Art.RemoveLand(3);

            await Assert.That(client.Art.IsStaticEditedInMemory(7)).IsTrue();
            await Assert.That(client.Art.IsStaticEditedInMemory(8)).IsTrue();
            await Assert.That(client.Art.IsStaticEditedInMemory(9)).IsFalse();
            await Assert.That(client.Art.IsLandEditedInMemory(3)).IsTrue();
            await Assert.That(client.Art.IsLandEditedInMemory(4)).IsFalse();

            // The modified marks go with the save; the edits stay in memory.
            client.Art.Save(dir.Output);
            await Assert.That(client.Art.IsStaticModified(7)).IsFalse();
            await Assert.That(client.Art.IsStaticEditedInMemory(7)).IsTrue();
            await Assert.That(client.Art.IsLandEditedInMemory(3)).IsTrue();

            client.Art.Reload();
            await Assert.That(client.Art.IsStaticEditedInMemory(7)).IsFalse();
            await Assert.That(client.Art.IsStaticEditedInMemory(8)).IsFalse();
            await Assert.That(client.Art.IsLandEditedInMemory(3)).IsFalse();
        }

        private sealed class ListProgress : IProgress<int>
        {
            private readonly List<int> _reports;

            public ListProgress(List<int> reports)
            {
                _reports = reports;
            }

            public void Report(int value)
            {
                _reports.Add(value);
            }
        }
    }
}
