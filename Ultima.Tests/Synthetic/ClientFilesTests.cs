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

using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Ultima.Imaging;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    public class ClientFilesTests
    {
        [Test]
        public async Task An_empty_table_finds_nothing()
        {
            ClientFiles files = new ClientFiles();

            await Assert.That(files.Paths.Count).IsEqualTo(0);
            await Assert.That(files.RootDirectory).IsEqualTo(string.Empty);
            await Assert.That(files.GetFilePath("art.mul")).IsNull();
        }

        [Test]
        public async Task From_directory_maps_every_known_file_to_an_absolute_path_or_empty()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("art.mul", new byte[] { 1 });
            dir.Write("hues.mul", new byte[] { 2 });

            ClientFiles files = ClientFiles.FromDirectory(dir.Path);

            await Assert.That(files.RootDirectory).IsEqualTo(dir.Path);
            await Assert.That(files.Paths.Count).IsEqualTo(ClientFiles.KnownFileNames.Count);
            await Assert.That(files.Paths["art.mul"]).IsEqualTo(dir.FilePath("art.mul"));
            await Assert.That(files.Paths["hues.mul"]).IsEqualTo(dir.FilePath("hues.mul"));
            await Assert.That(files.Paths["gumpart.mul"]).IsEqualTo(string.Empty);
            await Assert.That(files.GetFilePath("art.mul")).IsEqualTo(dir.FilePath("art.mul"));
        }

        [Test]
        public async Task Lookups_ignore_case()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("artidx.mul", new byte[] { 1 });

            ClientFiles files = ClientFiles.FromDirectory(dir.Path);

            await Assert.That(files.GetFilePath("ArtIdx.MUL")).IsEqualTo(dir.FilePath("artidx.mul"));
        }

        [Test]
        public async Task ClientFiles_FindsFilesIgnoringCase()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            (byte[] index, byte[] data) = ArtFixture.Build(ArtFixture.ClassicSlots, new Dictionary<int, byte[]>
            {
                [ArtFixture.StaticBase + 7] = ArtFixture.EncodeStatic(
                    ArtFixture.StaticWidth, ArtFixture.StaticHeight, ArtFixture.StaticPixels(1))
            });
            dir.Write("ARTIDX.MUL", index);
            dir.Write("Art.mul", data);

            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            UoImage item = client.Art.GetStatic(7);

            await Assert.That(item).IsNotNull();
            await Assert.That(Pixels.Format(Pixels.Read(item))).IsEqualTo(ArtStoreTests.StaticPixels(1));
        }

        [Test]
        public async Task An_exact_match_wins_over_other_casings()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("HUES.MUL", new byte[] { 1 });
            dir.Write("hues.mul", new byte[] { 2 });

            ClientFiles files = ClientFiles.FromDirectory(dir.Path);

            // Case-sensitive file system: two files, the exact name wins. Case-insensitive: one file, written last as 2.
            await Assert.That(File.ReadAllBytes(files.GetFilePath("hues.mul"))[0]).IsEqualTo((byte)2);
        }

        [Test]
        public async Task Load_mul_path_keeps_the_casing_found_on_disk()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("Hues.MUL", new byte[] { 1 });

            ClientFiles files = new ClientFiles();
            files.LoadMulPath(dir.Path);

            await Assert.That(files.Paths["hues.mul"]).IsEqualTo("Hues.MUL");
            await Assert.That(files.GetFilePath("hues.mul")).IsEqualTo(dir.FilePath("Hues.MUL"));
        }

        [Test]
        public async Task Load_mul_path_writes_bare_names_resolved_against_the_root()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("art.mul", new byte[] { 1 });

            ClientFiles files = new ClientFiles();
            files.LoadMulPath(dir.Path);

            await Assert.That(files.Paths["art.mul"]).IsEqualTo("art.mul");
            await Assert.That(files.Paths["hues.mul"]).IsEqualTo(string.Empty);
            await Assert.That(files.GetFilePath("art.mul")).IsEqualTo(dir.FilePath("art.mul"));
        }

        [Test]
        public async Task Load_mul_path_without_a_directory_gives_an_empty_root()
        {
            ClientFiles files = new ClientFiles();
            files.LoadMulPath(null);

            await Assert.That(files.RootDirectory).IsEqualTo(string.Empty);
            await Assert.That(files.Paths.Count).IsEqualTo(ClientFiles.KnownFileNames.Count);
        }

        [Test]
        public async Task A_relative_entry_follows_the_root_and_an_absolute_one_does_not()
        {
            using SyntheticDirectory first = new SyntheticDirectory();
            using SyntheticDirectory second = new SyntheticDirectory();
            first.Write("art.mul", new byte[] { 1 });
            second.Write("art.mul", new byte[] { 2 });
            second.Write("hues.mul", new byte[] { 3 });

            ClientFiles files = ClientFiles.FromDirectory(second.Path);
            files.SetMulPath("art.mul", "art.mul");
            files.SetMulPath(first.FilePath("art.mul"), "hues.mul");

            await Assert.That(files.GetFilePath("art.mul")).IsEqualTo(second.FilePath("art.mul"));
            await Assert.That(files.GetFilePath("hues.mul")).IsEqualTo(first.FilePath("art.mul"));
        }

        [Test]
        public async Task Get_file_path_is_null_for_missing_files()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("art.mul", new byte[] { 1 });

            ClientFiles files = ClientFiles.FromDirectory(dir.Path);
            files.SetMulPath(dir.FilePath("gone.mul"), "hues.mul");
            files.SetMulPath("gone.mul", "light.mul");

            // not on disk, mapped to a file that is not there (absolute and relative), not a known name
            await Assert.That(files.GetFilePath("gumpart.mul")).IsNull();
            await Assert.That(files.GetFilePath("hues.mul")).IsNull();
            await Assert.That(files.GetFilePath("light.mul")).IsNull();
            await Assert.That(files.GetFilePath("nothing.mul")).IsNull();
        }

        [Test]
        public async Task Legacy_set_mul_path_keeps_absolute_entries()
        {
            using SyntheticDirectory first = new SyntheticDirectory();
            using SyntheticDirectory second = new SyntheticDirectory();
            first.Write("art.mul", new byte[] { 1 });
            first.Write("hues.mul", new byte[] { 2 });
            second.Write("art.mul", new byte[] { 3 });
            second.Write("hues.mul", new byte[] { 4 });

            ClientFiles files = new ClientFiles();
            files.LoadMulPath(first.Path);
            files.SetMulPath(first.FilePath("hues.mul"), "hues.mul");

            files.SetMulPath(second.Path);

            await Assert.That(files.RootDirectory).IsEqualTo(second.Path);
            // The bare name moves to the new root and becomes absolute; the absolute entry stays.
            await Assert.That(files.Paths["art.mul"]).IsEqualTo(second.FilePath("art.mul"));
            await Assert.That(files.Paths["hues.mul"]).IsEqualTo(first.FilePath("hues.mul"));
        }

        [Test]
        public async Task Repoint_moves_every_entry()
        {
            using SyntheticDirectory first = new SyntheticDirectory();
            using SyntheticDirectory second = new SyntheticDirectory();
            first.Write("art.mul", new byte[] { 1 });
            first.Write("hues.mul", new byte[] { 2 });
            second.Write("hues.mul", new byte[] { 4 });

            ClientFiles files = ClientFiles.FromDirectory(first.Path);
            files.SetMulPath(first.FilePath("art.mul"), "cliloc.custom1");

            files.Repoint(second.Path);

            await Assert.That(files.RootDirectory).IsEqualTo(second.Path);
            await Assert.That(files.Paths["hues.mul"]).IsEqualTo(second.FilePath("hues.mul"));
            await Assert.That(files.Paths["art.mul"]).IsEqualTo(string.Empty);
            await Assert.That(files.Paths["cliloc.custom1"]).IsEqualTo(string.Empty);
            await Assert.That(files.GetFilePath("art.mul")).IsNull();
        }
    }
}
