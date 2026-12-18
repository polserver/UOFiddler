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
    public class GumpStoreTests
    {
        internal static void WriteGumps(SyntheticDirectory dir, int seed)
        {
            (byte[] index, byte[] data) = GumpFixture.Build(
                0x10000, (1, GumpFixture.Pixels6x3(seed)), (5, GumpFixture.Pixels6x3(seed + 1)));
            dir.Write("gumpidx.mul", index);
            dir.Write("gumpart.mul", data);
        }

        internal static string Format(UoImage bmp)
        {
            return Pixels.Format(Pixels.Read(bmp));
        }

        internal static string Expected(int seed)
        {
            return Pixels.Format(GumpFixture.Pixels6x3(seed));
        }

        [Test]
        public async Task Two_clients_read_their_own_gumps()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            WriteGumps(firstDir, 0);
            WriteGumps(secondDir, 10);

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            await Assert.That(first.Gumps).IsNotSameReferenceAs(second.Gumps);
            await Assert.That(first.Gumps).IsSameReferenceAs(first.Gumps);
            await Assert.That(Format(first.Gumps.GetGump(5))).IsEqualTo(Expected(1));
            await Assert.That(Format(second.Gumps.GetGump(5))).IsEqualTo(Expected(11));
            await Assert.That(first.Gumps.GetCount()).IsEqualTo(0x12000);
            await Assert.That(second.Gumps.IsValidIndex(1)).IsTrue();
            await Assert.That(second.Gumps.IsValidIndex(2)).IsFalse();
            await Assert.That(second.Gumps.TryGetGumpDimensions(5, out int width, out int height)).IsTrue();
            await Assert.That(width).IsEqualTo(GumpFixture.Width);
            await Assert.That(height).IsEqualTo(GumpFixture.Height);
        }

        [Test]
        public async Task Edits_and_saves_of_one_client_do_not_reach_the_other()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            WriteGumps(firstDir, 0);
            WriteGumps(secondDir, 10);
            byte[] secondBefore = secondDir.Read("gumpart.mul");

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            ushort[] replacement = GumpFixture.Pixels6x3(7);
            first.Gumps.ReplaceGump(1, Pixels.Image(6, 3, replacement));
            first.Gumps.RemoveGump(5);

            await Assert.That(first.Gumps.IsModified(1)).IsTrue();
            await Assert.That(first.Gumps.ModifiedCount).IsEqualTo(2);
            await Assert.That(first.Gumps.IsEditedInMemory(5)).IsTrue();
            await Assert.That(first.Gumps.IsValidIndex(5)).IsFalse();
            await Assert.That(Format(first.Gumps.GetGump(1))).IsEqualTo(Pixels.Format(replacement));
            await Assert.That(second.Gumps.ModifiedCount).IsEqualTo(0);
            await Assert.That(second.Gumps.IsEditedInMemory(5)).IsFalse();
            await Assert.That(second.Gumps.IsValidIndex(5)).IsTrue();
            await Assert.That(Format(second.Gumps.GetGump(1))).IsEqualTo(Expected(10));

            List<int> reports = new List<int>();
            first.Gumps.Save(firstDir.Output, new Progress(reports));

            await Assert.That(reports.Count).IsEqualTo(0x12000);
            await Assert.That(reports[^1]).IsEqualTo(0x12000);
            await Assert.That(first.Gumps.ModifiedCount).IsEqualTo(0);
            await Assert.That(secondDir.Read("gumpart.mul")).IsEquivalentTo(secondBefore);
            await Assert.That(second.Gumps.IsValidIndex(5)).IsTrue();

            (byte[] index, byte[] data) = GumpFixture.Build(0x10000, (1, replacement));
            await Assert.That(Pixels.Diff(firstDir.ReadOutput("gumpidx.mul"), index)).IsEqualTo("identical");
            await Assert.That(Pixels.Diff(firstDir.ReadOutput("gumpart.mul"), data)).IsEqualTo("identical");
        }

        [Test]
        public async Task Save_does_not_cache_the_gumps_it_reads()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteGumps(dir, 0);

            // A cache of one: had the save cached gump 1, the gump read before it would be evicted.
            using UltimaClient client = new UltimaClient(
                ClientFiles.FromDirectory(dir.Path), new ClientOptions { CacheCapacityGumps = 1 });
            UoImage read = client.Gumps.GetGump(5);

            client.Gumps.Save(dir.Output);

            await Assert.That(client.Gumps.GetGump(5)).IsSameReferenceAs(read);
            await Assert.That(Format(read)).IsEqualTo(Expected(1));

            (byte[] index, byte[] data) = GumpFixture.Build(
                0x10000, (1, GumpFixture.Pixels6x3(0)), (5, GumpFixture.Pixels6x3(1)));
            await Assert.That(Pixels.Diff(dir.ReadOutput("gumpidx.mul"), index)).IsEqualTo("identical");
            await Assert.That(Pixels.Diff(dir.ReadOutput("gumpart.mul"), data)).IsEqualTo("identical");
        }

        [Test]
        public async Task Save_keeps_cached_and_replaced_gumps_usable()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteGumps(dir, 0);

            using UltimaClient client = new UltimaClient(
                ClientFiles.FromDirectory(dir.Path), new ClientOptions { CacheCapacityGumps = 1 });
            ushort[] pixels = GumpFixture.Pixels6x3(7);
            UoImage replacement = Pixels.Image(GumpFixture.Width, GumpFixture.Height, pixels);
            client.Gumps.ReplaceGump(1, replacement);
            UoImage read = client.Gumps.GetGump(5);

            client.Gumps.Save(dir.Output);

            await Assert.That(client.Gumps.GetGump(1)).IsSameReferenceAs(replacement);
            await Assert.That(client.Gumps.GetGump(5)).IsSameReferenceAs(read);
            await Assert.That(Format(replacement)).IsEqualTo(Pixels.Format(pixels));
            await Assert.That(Format(read)).IsEqualTo(Expected(1));

            (byte[] index, byte[] data) = GumpFixture.Build(0x10000, (1, pixels), (5, GumpFixture.Pixels6x3(1)));
            await Assert.That(Pixels.Diff(dir.ReadOutput("gumpidx.mul"), index)).IsEqualTo("identical");
            await Assert.That(Pixels.Diff(dir.ReadOutput("gumpart.mul"), data)).IsEqualTo("identical");
        }

        [Test]
        public async Task GetGumpHued_DoesNotTouchCachedImage()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteGumps(dir, 0);
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            Hue hue = new Hue(1);
            for (int i = 0; i < 32; ++i)
            {
                hue.Colors[i] = (ushort)(0x0100 + i);
            }

            UoImage plain = client.Gumps.GetGump(5);
            string before = Format(plain);
            UoImage hued = client.Gumps.GetGump(5, hue, false, out bool _);

            await Assert.That(plain.IsFrozen).IsTrue();
            await Assert.That(hued.IsFrozen).IsFalse();
            await Assert.That(hued).IsNotSameReferenceAs(plain);
            await Assert.That(Format(hued)).IsNotEqualTo(before);
            await Assert.That(Format(client.Gumps.GetGump(5))).IsEqualTo(before);
            await Assert.That(client.Gumps.GetGump(5)).IsSameReferenceAs(plain);
        }

        [Test]
        public async Task ReplaceGump_Freezes_And_RejectsOtherFormats()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteGumps(dir, 0);
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            UoImage replacement = Pixels.Image(6, 3, GumpFixture.Pixels6x3(4));
            client.Gumps.ReplaceGump(1, replacement);

            await Assert.That(replacement.IsFrozen).IsTrue();
            await Assert.That(client.Gumps.GetGump(1)).IsSameReferenceAs(replacement);
            await Assert.That(() => client.Gumps.ReplaceGump(2, new UoImage(2, 2, UoPixelFormat.Argb32)))
                .Throws<ArgumentException>();
        }

        [Test]
        public async Task Reload_drops_the_edits_of_that_client_only()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            WriteGumps(firstDir, 0);
            WriteGumps(secondDir, 10);

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            first.Gumps.RemoveGump(1);
            second.Gumps.RemoveGump(1);
            first.Gumps.Reload();

            await Assert.That(first.Gumps.IsValidIndex(1)).IsTrue();
            await Assert.That(first.Gumps.ModifiedCount).IsEqualTo(0);
            await Assert.That(second.Gumps.IsValidIndex(1)).IsFalse();
            await Assert.That(second.Gumps.ModifiedCount).IsEqualTo(1);
        }

        [Test]
        public async Task A_bad_uop_file_loads_no_gumps_into_the_store()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("gumpartlegacymul.uop", new byte[64]);

            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            await Assert.That(client.Gumps.IsValidIndex(0)).IsFalse();
            await Assert.That(client.Gumps.GetGump(0)).IsNull();
        }

        [Test]
        public async Task Disposing_a_client_releases_the_gump_files()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteGumps(dir, 0);

            UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            await Assert.That(client.Gumps.GetGump(1)).IsNotNull();
            await Assert.That(FileHandles.CanDelete(dir.FilePath("gumpart.mul"))).IsFalse();

            client.Dispose();

            await Assert.That(FileHandles.CanDelete(dir.FilePath("gumpart.mul"))).IsTrue();
            await Assert.That(FileHandles.CanDelete(dir.FilePath("gumpidx.mul"))).IsTrue();
            await Assert.That(() => client.Gumps.GetGump(1)).Throws<ObjectDisposedException>();
            await Assert.That(() => client.Gumps.GetRawGump(1, out _, out _)).Throws<ObjectDisposedException>();
            await Assert.That(() => client.Gumps.IsValidIndex(1)).Throws<ObjectDisposedException>();
            await Assert.That(() => client.Gumps.Reload()).Throws<ObjectDisposedException>();
        }

        private sealed class Progress : IProgress<int>
        {
            private readonly List<int> _reports;

            public Progress(List<int> reports)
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
