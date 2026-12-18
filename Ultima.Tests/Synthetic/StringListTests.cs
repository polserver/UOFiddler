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
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Ultima.IO;
using Ultima.Tests.Fixtures;
using Ultima.Text;

namespace Ultima.Tests.Synthetic
{
    public class StringListTests
    {
        /// <summary>
        /// An uncompressed cliloc: a six byte header, then (number, flag, length, utf8 text) per entry.
        /// </summary>
        internal static byte[] Cliloc(params (int Number, byte Flag, string Text)[] entries)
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

            StringList firstList = new StringList(first.Files, "enu", false);
            StringList secondList = new StringList(second.Files, "enu", false);
            StringList secondGerman = new StringList(second.Files, "deu", false);
            StringList firstGerman = new StringList(first.Files, "deu", false);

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

            StringList list = new StringList(client.Files, "enu", false);
            string saved = Path.Combine(dir.Output, "cliloc.enu");
            list.SaveStringList(saved);

            await Assert.That(Pixels.Diff(File.ReadAllBytes(saved), source)).IsEqualTo("identical");
        }

        [Test]
        public async Task A_cliloc_cut_short_keeps_the_entries_before_the_cut_and_warns()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            byte[] source = Cliloc((1000, 0, "one"), (1001, 2, "two"), (1002, 1, "three"));
            dir.Write("cliloc.enu", source[..^2]);

            StringList list = new StringList("enu", dir.FilePath("cliloc.enu"), false);

            await Assert.That(list.Entries.Count).IsEqualTo(2);
            await Assert.That(list.GetString(1001)).IsEqualTo("two");
            await Assert.That(list.GetString(1002)).IsNull();
            await Assert.That(list.LoadWarning).Contains("parsed partially as uncompressed");
        }

        [Test]
        public async Task A_large_compressed_cliloc_reads_the_same_entries_as_its_plain_file()
        {
            (int, byte, string)[] entries = new (int, byte, string)[5000];
            for (int i = 0; i < entries.Length; ++i)
            {
                entries[i] = (500000 + (i * 3), (byte)(i % 3), $"Entry {i} \u00e4 {new string('x', i % 50)}");
            }

            byte[] plain = Cliloc(entries);
            byte[] compressed = BitConverter.GetBytes((uint)plain.Length ^ 0x8E2C9A3D).Concat(MythicDecompress.Transform(plain)).ToArray();
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("cliloc.enu", plain);
            dir.Write("cliloc.deu", compressed);

            StringList fromPlain = new StringList("enu", dir.FilePath("cliloc.enu"), false);
            StringList fromCompressed = new StringList("deu", dir.FilePath("cliloc.deu"), false);

            await Assert.That(fromCompressed.LoadWarning).IsNull();
            await Assert.That(fromCompressed.Entries.Count).IsEqualTo(entries.Length);
            await Assert.That(string.Join("|", fromCompressed.Entries.Select(e => $"{e.Number}:{(int)e.Flag}:{e.Text}")))
                .IsEqualTo(string.Join("|", fromPlain.Entries.Select(e => $"{e.Number}:{(int)e.Flag}:{e.Text}")));
            await Assert.That(fromCompressed.GetString(500000 + (4999 * 3))).IsEqualTo(entries[4999].Item3);
        }

        [Test]
        public async Task The_cliloc_file_is_not_held_open()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Write("cliloc.enu", Cliloc((1, 0, "a")));
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            StringList list = new StringList(client.Files, "enu", false);

            await Assert.That(list.Entries.Count).IsEqualTo(1);
            await Assert.That(FileHandles.CanDelete(dir.FilePath("cliloc.enu"))).IsTrue();
        }
    }
}
