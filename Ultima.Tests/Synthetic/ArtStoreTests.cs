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
    // Instance only, but SyntheticDirectory.Dispose re-points the statics.
    [NotInParallel(TestClient.StaticsKey)]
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

        private static (byte[] Index, byte[] Data) Write(SyntheticDirectory dir, int slotCount, int seed)
        {
            (byte[] index, byte[] data) = ArtFixture.Build(slotCount, Entries(seed));
            dir.Write("artidx.mul", index);
            dir.Write("art.mul", data);
            return (index, data);
        }

        private static string LandPixels(int seed)
        {
            return Pixels.Format(ArtFixture.LandPixels(ArtFixture.LandRaw(seed)));
        }

        private static string StaticPixels(int seed)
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

            using Bitmap replacement = Pixels.Create(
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
        public async Task The_static_save_reports_progress_through_the_file_save_event()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            Write(firstDir, ArtFixture.ClassicSlots, 1);

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            int events = 0;
            Files.FileSaveHandler handler = () => ++events;

            UltimaClient previous = UltimaClient.Default;
            Files.FileSaveEvent += handler;
            try
            {
                // The store alone raises nothing.
                first.Art.Save(firstDir.Output);
                await Assert.That(events).IsEqualTo(0);

                UltimaClient.SetDefault(first);
                Art.Save(firstDir.Output);
                await Assert.That(events).IsEqualTo(ArtFixture.ClassicSlots);
            }
            finally
            {
                Files.FileSaveEvent -= handler;
                UltimaClient.SetDefault(previous);
            }
        }

        [Test]
        public async Task Set_default_switches_what_art_returns_without_a_reload()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            Write(firstDir, ArtFixture.ClassicSlots, 1);
            Write(secondDir, ArtFixture.HighSeasSlots, 2);

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            UltimaClient previous = UltimaClient.Default;
            try
            {
                UltimaClient.SetDefault(first);
                await Assert.That(Art.IsUOAHS()).IsFalse();
                await Assert.That(Pixels.Format(Pixels.Read(Art.GetLand(3)))).IsEqualTo(LandPixels(1));
                Art.Modified = true;

                UltimaClient.SetDefault(second);
                await Assert.That(Art.IsUOAHS()).IsTrue();
                await Assert.That(Pixels.Format(Pixels.Read(Art.GetStatic(7)))).IsEqualTo(StaticPixels(2));
                await Assert.That(Art.Modified).IsFalse();
                await Assert.That(first.Art.Modified).IsTrue();
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }
        }

        [Test]
        public async Task The_cache_capacity_comes_from_the_clients_options()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, ArtFixture.ClassicSlots, 1);

            // A cache of one keeps a single bitmap: reading the static evicts the land tile.
            using UltimaClient client = new UltimaClient(
                ClientFiles.FromDirectory(dir.Path), new ClientOptions { CacheCapacityArt = 1 });
            Bitmap land = client.Art.GetLand(3);
            await Assert.That(client.Art.GetLand(3)).IsSameReferenceAs(land);
            _ = client.Art.GetStatic(7);
            await Assert.That(client.Art.GetLand(3)).IsNotSameReferenceAs(land);

            client.Art.SetCacheCapacity(8);
            Bitmap again = client.Art.GetLand(3);
            _ = client.Art.GetStatic(7);
            await Assert.That(client.Art.GetLand(3)).IsSameReferenceAs(again);
        }

        [Test]
        public async Task Disposing_a_client_releases_its_art_file()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Write(dir, ArtFixture.ClassicSlots, 1);

            UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            await Assert.That(client.Art.GetRawLand(3)).IsNotNull();
            await Assert.That(CanDelete(dir.FilePath("art.mul"))).IsFalse();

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
