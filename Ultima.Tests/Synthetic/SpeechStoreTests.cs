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
using System.Threading.Tasks;
using Ultima.Tests.Fixtures;
using Ultima.Text;

namespace Ultima.Tests.Synthetic
{
    public class SpeechStoreTests
    {
        internal static void WriteSpeech(SyntheticDirectory dir, string first)
        {
            dir.Write("speech.mul", SpeechFixture.Build(new (short, string)[] { (1, first), (2, "bye"), (0x102, "café") }));
        }

        [Test]
        public async Task Entries_are_read_with_id_keyword_and_file_order()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteSpeech(dir, "hello");
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            await Assert.That(client.Speech.Entries.Count).IsEqualTo(3);
            await Assert.That(client.Speech.Entries[0].Id).IsEqualTo((short)1);
            await Assert.That(client.Speech.Entries[0].KeyWord).IsEqualTo("hello");
            await Assert.That(client.Speech.Entries[2].Id).IsEqualTo((short)0x102);
            await Assert.That(client.Speech.Entries[2].KeyWord).IsEqualTo("café");
            await Assert.That(client.Speech.Entries[2].Order).IsEqualTo(2);
        }

        [Test]
        public async Task A_client_without_a_speech_file_has_no_entries()
        {
            using UltimaClient client = new UltimaClient(new ClientFiles());

            await Assert.That(client.Speech.Entries.Count).IsEqualTo(0);
        }

        [Test]
        public async Task Two_clients_hold_their_own_entries()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            WriteSpeech(firstDir, "hello");
            WriteSpeech(secondDir, "greetings");
            byte[] secondBefore = secondDir.Read("speech.mul");

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            await Assert.That(second.Speech.Entries[0].KeyWord).IsEqualTo("greetings");

            first.Speech.Entries[0].KeyWord = "edited";
            first.Speech.Entries.Add(new SpeechEntry(9, "extra", 3));
            string saved = Path.Combine(firstDir.Output, "speech.mul");
            first.Speech.SaveSpeechList(saved);

            await Assert.That(second.Speech.Entries[0].KeyWord).IsEqualTo("greetings");
            await Assert.That(second.Speech.Entries.Count).IsEqualTo(3);
            await Assert.That(secondDir.Read("speech.mul")).IsEquivalentTo(secondBefore);

            using UltimaClient reread = new UltimaClient(ClientFiles.FromDirectory(firstDir.Output));
            await Assert.That(reread.Speech.Entries.Count).IsEqualTo(4);
            await Assert.That(reread.Speech.Entries[0].KeyWord).IsEqualTo("edited");
            await Assert.That(reread.Speech.Entries[3].KeyWord).IsEqualTo("extra");
        }

        [Test]
        public async Task Csv_export_and_import_round_trip_per_client()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            WriteSpeech(firstDir, "hello");
            WriteSpeech(secondDir, "greetings");
            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));
            string csv = firstDir.FilePath("speech.csv");

            first.Speech.ExportToCsv(csv);
            first.Speech.Entries.Clear();
            first.Speech.ImportFromCsv(csv);

            await Assert.That(first.Speech.Entries.Count).IsEqualTo(3);
            await Assert.That(first.Speech.Entries[0].KeyWord).IsEqualTo("hello");
            await Assert.That(second.Speech.Entries[0].KeyWord).IsEqualTo("greetings");
        }

        [Test]
        public async Task Initialize_rereads_the_clients_file()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteSpeech(dir, "hello");
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            client.Speech.Entries[0].KeyWord = "edited";

            client.Speech.Initialize();

            await Assert.That(client.Speech.Entries[0].KeyWord).IsEqualTo("hello");
        }

        [Test]
        public async Task A_keyword_cut_short_by_the_end_of_the_file_keeps_what_is_there()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            byte[] file = SpeechFixture.Build(new (short, string)[] { (1, "hello"), (2, "goodbye") });
            dir.Write("speech.mul", file[..^3]);

            SpeechStore speech = new SpeechStore(ClientFiles.FromDirectory(dir.Path));

            await Assert.That(speech.Entries.Count).IsEqualTo(2);
            await Assert.That(speech.Entries[1].KeyWord).IsEqualTo("good");
        }

        [Test]
        public async Task A_file_that_ends_inside_an_entry_header_throws_end_of_stream()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            byte[] file = SpeechFixture.Build(new (short, string)[] { (1, "hello") });
            dir.Write("speech.mul", [.. file, 0x00]);

            await Assert.That(() => new SpeechStore(ClientFiles.FromDirectory(dir.Path))).Throws<EndOfStreamException>();
        }

        [Test]
        public async Task Loading_leaves_no_file_handle()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteSpeech(dir, "hello");

            UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            await Assert.That(client.Speech.Entries.Count).IsEqualTo(3);
            client.Dispose();

            await Assert.That(FileHandles.CanDelete(dir.FilePath("speech.mul"))).IsTrue();
        }
    }
}
