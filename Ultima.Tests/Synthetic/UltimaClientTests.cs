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
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Ultima.Art;
using Ultima.Hues;
using Ultima.IO;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    public class UltimaClientTests
    {
        // The light files stand in for any plain idx/mul pair.
        internal const string IdxName = "lightidx.mul";
        internal const string MulName = "light.mul";
        internal const int PatchFile = 77;

        /// <summary>
        /// Two light entries made of <paramref name="seed"/>, and a verdata patch of entry 1 made of
        /// <paramref name="seed"/> + 100.
        /// </summary>
        internal static void WriteClient(SyntheticDirectory dir, byte seed)
        {
            MulFixture.Write(dir, IdxName, MulName, new[]
            {
                new MulEntry(new byte[] { seed, seed }, seed),
                new MulEntry(new byte[] { seed, seed, seed }, seed)
            });
            byte patched = (byte)(seed + 100);
            dir.Write("verdata.mul", VerdataFixture.Build((PatchFile, 1, seed, new byte[] { patched, patched })));
        }

        internal static byte[] ReadEntry(FileIndex index, int id)
        {
            Stream stream = index.Seek(id, out int length, out int _, out bool _);
            byte[] buffer = new byte[length];
            stream.ReadExactly(buffer, 0, length);
            return buffer;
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
        public async Task Two_clients_read_their_own_files_and_patches_at_once()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            WriteClient(firstDir, 1);
            WriteClient(secondDir, 2);

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));
            using FileIndex firstIndex = new FileIndex(first.Files, () => first.Verdata, IdxName, MulName, 2, PatchFile);
            using FileIndex secondIndex = new FileIndex(second.Files, () => second.Verdata, IdxName, MulName, 2, PatchFile);

            await Assert.That(firstIndex.MulPath).IsEqualTo(firstDir.FilePath(MulName));
            await Assert.That(secondIndex.MulPath).IsEqualTo(secondDir.FilePath(MulName));

            await Assert.That(Convert.ToHexString(ReadEntry(firstIndex, 0))).IsEqualTo("0101");
            await Assert.That(Convert.ToHexString(ReadEntry(secondIndex, 0))).IsEqualTo("0202");

            // Interleaved patch reads: each index goes to its own client's verdata.
            await Assert.That(Convert.ToHexString(ReadEntry(firstIndex, 1))).IsEqualTo("6565");
            await Assert.That(Convert.ToHexString(ReadEntry(secondIndex, 1))).IsEqualTo("6666");
            await Assert.That(Convert.ToHexString(ReadEntry(firstIndex, 1))).IsEqualTo("6565");

            await Assert.That(firstIndex.Valid(1, out int _, out int firstExtra, out bool firstPatched)).IsTrue();
            await Assert.That(firstPatched).IsTrue();
            await Assert.That(firstExtra).IsEqualTo(1);
            await Assert.That(secondIndex.Valid(1, out int _, out int secondExtra, out bool _)).IsTrue();
            await Assert.That(secondExtra).IsEqualTo(2);
        }

        [Test]
        public async Task The_whole_file_constructor_reads_the_clients_files_too()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            WriteClient(firstDir, 1);
            WriteClient(secondDir, 2);

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));
            using FileIndex firstIndex = new FileIndex(first.Files, () => first.Verdata, IdxName, MulName, PatchFile);
            using FileIndex secondIndex = new FileIndex(second.Files, () => second.Verdata, IdxName, MulName, PatchFile);

            await Assert.That(Convert.ToHexString(ReadEntry(firstIndex, 1))).IsEqualTo("6565");
            await Assert.That(Convert.ToHexString(ReadEntry(secondIndex, 1))).IsEqualTo("6666");
        }

        [Test]
        public async Task A_client_with_no_files_gives_an_empty_index()
        {
            using UltimaClient client = new UltimaClient(new ClientFiles());
            using FileIndex index = new FileIndex(client.Files, () => client.Verdata, IdxName, MulName, 2, PatchFile);

            await Assert.That(index.FileAccessor).IsNull();
            await Assert.That(index.MulPath).IsNull();
        }

        [Test]
        public async Task Verdata_is_read_on_first_use()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteClient(dir, 1);

            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            File.Delete(dir.FilePath("verdata.mul"));

            await Assert.That(client.Verdata.Patches.Length).IsEqualTo(0);
            await Assert.That(client.Verdata).IsSameReferenceAs(client.Verdata);
        }

        [Test]
        public async Task Options_default_to_the_old_values()
        {
            using UltimaClient client = new UltimaClient(new ClientFiles());

            await Assert.That(client.Options.CacheData).IsTrue();
            await Assert.That(client.Options.CacheCapacityArt).IsEqualTo(4096);
            await Assert.That(client.Options.CacheCapacityGumps).IsEqualTo(2048);
            await Assert.That(client.Options.CacheCapacityAnimations).IsEqualTo(1024);
        }

        [Test]
        public async Task Disposing_a_client_releases_verdata()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteClient(dir, 1);

            UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            using (FileIndex index = new FileIndex(client.Files, () => client.Verdata, IdxName, MulName, 2, PatchFile))
            {
                // Opens the long-lived verdata stream.
                await Assert.That(Convert.ToHexString(ReadEntry(index, 1))).IsEqualTo("6565");
            }

            // Only Windows refuses to delete a file that is open without a lock.
            if (OperatingSystem.IsWindows())
            {
                await Assert.That(CanDelete(dir.FilePath("verdata.mul"))).IsFalse();
            }

            client.Dispose();

            await Assert.That(CanDelete(dir.FilePath("verdata.mul"))).IsTrue();
            await Assert.That(() => client.Verdata.Seek(0)).Throws<ObjectDisposedException>();
        }

        [Test]
        public async Task Reloading_verdata_releases_the_previous_file()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using SyntheticDirectory empty = new SyntheticDirectory();
            WriteClient(dir, 1);
            using UltimaClient client = dir.OpenClient();

            using (Stream payload = client.Verdata.ReadPatch(client.Verdata.Patches[0].Lookup, 2))
            {
                await Assert.That(payload.ReadByte()).IsEqualTo(101);
            }

            client.Files.Repoint(empty.Path);
            client.Verdata.Reload();

            await Assert.That(client.Verdata.Patches.Length).IsEqualTo(0);
            await Assert.That(CanDelete(dir.FilePath("verdata.mul"))).IsTrue();
        }

        [Test]
        public async Task A_part_whose_creation_failed_is_created_on_the_next_use()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("artlegacymul.uop", new byte[64]);
            using UltimaClient client = dir.OpenClient();

            await Assert.That(() => client.Art).Throws<ArgumentException>();

            File.Delete(dir.FilePath("artlegacymul.uop"));
            client.Files.Repoint(dir.Path);

            ArtStore art = client.Art;
            await Assert.That(art).IsNotNull();
            await Assert.That(client.Art).IsSameReferenceAs(art);
        }

        [Test]
        public async Task Threads_touching_a_part_first_at_once_get_one_instance()
        {
            const int threads = 8;

            for (int round = 0; round < 25; ++round)
            {
                using UltimaClient client = new UltimaClient(new ClientFiles());
                using Barrier barrier = new Barrier(threads);
                ArtStore[] seen = new ArtStore[threads];
                Thread[] workers = new Thread[threads];

                for (int i = 0; i < threads; ++i)
                {
                    int slot = i;
                    workers[i] = new Thread(() =>
                    {
                        barrier.SignalAndWait();
                        seen[slot] = client.Art;
                    });
                    workers[i].Start();
                }

                foreach (Thread worker in workers)
                {
                    worker.Join();
                }

                foreach (ArtStore art in seen)
                {
                    await Assert.That(art).IsSameReferenceAs(seen[0]);
                }
            }
        }

        [Test]
        public async Task A_disposed_client_keeps_its_parts_and_refuses_new_ones()
        {
            UltimaClient client = new UltimaClient(new ClientFiles());
            HueStore hues = client.Hues;

            client.Dispose();

            await Assert.That(client.Hues).IsSameReferenceAs(hues);
            await Assert.That(() => client.Art).Throws<ObjectDisposedException>();
        }

        [Test]
        public async Task A_bad_uop_file_is_not_left_open()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("artlegacymul.uop", new byte[64]);

            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            await Assert.That(() => new FileIndex(client.Files, () => client.Verdata, "artidx.mul", "art.mul", "artlegacymul.uop", 0x14000, 4,
                ".tga", 0x13FDC, false)).Throws<ArgumentException>();
            await Assert.That(CanDelete(dir.FilePath("artlegacymul.uop"))).IsTrue();
        }
    }
}
