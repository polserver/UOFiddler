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

namespace Ultima.Tests.Synthetic
{
    [NotInParallel(TestClient.StaticsKey)]
    public class SpeechStoreTests
    {
        private static void WriteSpeech(SyntheticDirectory dir, string first)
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
        public async Task Set_default_switches_what_the_static_class_sees()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteSpeech(dir, "default");
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            UltimaClient.SetDefault(client);
            try
            {
                await Assert.That(SpeechList.Entries).IsSameReferenceAs(client.Speech.Entries);
                await Assert.That(SpeechList.Entries[0].KeyWord).IsEqualTo("default");
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            await Assert.That(SpeechList.Entries).IsSameReferenceAs(previous.Speech.Entries);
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
