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

using System.IO;
using System.Text;
using System.Threading.Tasks;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    // Instance only, but SyntheticDirectory.Dispose re-points the statics.
    [NotInParallel(TestClient.StaticsKey)]
    public class StringListTests
    {
        /// <summary>
        /// An uncompressed cliloc: a six byte header, then (number, flag, length, utf8 text) per entry.
        /// </summary>
        private static byte[] Cliloc(params (int Number, byte Flag, string Text)[] entries)
        {
            MemoryStream ms = new MemoryStream();
            using (BinaryWriter w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
            {
                w.Write(2);
                w.Write((short)1);
                foreach ((int number, byte flag, string text) in entries)
                {
                    byte[] utf8 = Encoding.UTF8.GetBytes(text);
                    w.Write(number);
                    w.Write(flag);
                    w.Write((ushort)utf8.Length);
                    w.Write(utf8);
                }
            }

            return ms.ToArray();
        }

        [Test]
        public async Task Two_clients_read_their_own_cliloc_files()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            firstDir.Write("cliloc.enu", Cliloc((500000, 0, "Welcome"), (500002, 1, "Bye")));
            secondDir.Write("cliloc.enu", Cliloc((500000, 0, "Hello")));
            secondDir.Write("cliloc.deu", Cliloc((500000, 0, "Willkommen")));

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            StringList firstList = new StringList(first, "enu", false);
            StringList secondList = new StringList(second, "enu", false);
            StringList secondGerman = new StringList(second, "deu", false);
            StringList firstGerman = new StringList(first, "deu", false);

            await Assert.That(firstList.Language).IsEqualTo("enu");
            await Assert.That(firstList.Entries.Count).IsEqualTo(2);
            await Assert.That(firstList.GetString(500000)).IsEqualTo("Welcome");
            await Assert.That(firstList.GetEntry(500002).Text).IsEqualTo("Bye");
            await Assert.That(secondList.Entries.Count).IsEqualTo(1);
            await Assert.That(secondList.GetString(500000)).IsEqualTo("Hello");
            await Assert.That(secondList.GetString(500002)).IsNull();
            await Assert.That(secondGerman.GetString(500000)).IsEqualTo("Willkommen");
            await Assert.That(firstGerman.Entries.Count).IsEqualTo(0);
        }

        [Test]
        public async Task A_list_saves_back_to_the_bytes_it_was_read_from()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            byte[] source = Cliloc((1000, 0, "one"), (1001, 2, "zwei ä"), (1500000, 1, "three"));
            dir.Write("cliloc.enu", source);
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            StringList list = new StringList(client, "enu", false);
            string saved = Path.Combine(dir.Output, "cliloc.enu");
            list.SaveStringList(saved);

            await Assert.That(Pixels.Diff(File.ReadAllBytes(saved), source)).IsEqualTo("identical");
        }

        [Test]
        public async Task The_constructor_without_a_client_follows_the_default_client()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("cliloc.enu", Cliloc((42, 0, "from the default")));
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            UltimaClient.SetDefault(client);
            try
            {
                StringList list = new StringList("enu", false);
                await Assert.That(list.GetString(42)).IsEqualTo("from the default");
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            await Assert.That(new StringList("enu", false).GetString(42)).IsNull();
        }

        [Test]
        public async Task The_cliloc_file_is_not_held_open()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("cliloc.enu", Cliloc((1, 0, "a")));
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            StringList list = new StringList(client, "enu", false);

            await Assert.That(list.Entries.Count).IsEqualTo(1);
            await Assert.That(FileHandles.CanDelete(dir.FilePath("cliloc.enu"))).IsTrue();
        }
    }
}
