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
using System.Threading.Tasks;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    [NotInParallel(TestClient.StaticsKey)]
    public class AnimdataStoreTests
    {
        private static void WriteAnimdata(SyntheticDirectory dir, int seed)
        {
            List<byte[]> records = new List<byte[]>();
            for (int i = 0; i < 8; ++i)
            {
                records.Add(AnimdataFixture.Record(seed + i, (byte)(i == 1 ? 0 : 3)));
            }

            dir.Write("animdata.mul", AnimdataFixture.Build(records, new[] { 1234 + seed }));
        }

        [Test]
        public async Task Two_clients_read_their_own_animdata()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            WriteAnimdata(firstDir, 1);
            WriteAnimdata(secondDir, 50);

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            await Assert.That(first.Animdata.SlotCount).IsEqualTo(8);
            await Assert.That(first.Animdata.AnimData.Count).IsEqualTo(7);
            await Assert.That(first.Animdata.GetAnimData(0).Unknown).IsEqualTo((byte)2);
            await Assert.That(second.Animdata.GetAnimData(0).Unknown).IsEqualTo((byte)51);
            await Assert.That(first.Animdata.GetAnimData(1)).IsNull();
        }

        [Test]
        public async Task Edits_and_saves_of_one_client_do_not_reach_the_other()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            WriteAnimdata(firstDir, 1);
            WriteAnimdata(secondDir, 50);
            byte[] secondBefore = secondDir.Read("animdata.mul");

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            first.Animdata.GetAnimData(0).Unknown = 99;
            first.Animdata.AnimData.Remove(2);
            first.Animdata.Save(firstDir.Output);

            await Assert.That(second.Animdata.GetAnimData(0).Unknown).IsEqualTo((byte)51);
            await Assert.That(second.Animdata.GetAnimData(2)).IsNotNull();
            await Assert.That(secondDir.Read("animdata.mul")).IsEquivalentTo(secondBefore);

            using UltimaClient saved = new UltimaClient(ClientFiles.FromDirectory(firstDir.Output));
            await Assert.That(saved.Animdata.GetAnimData(0).Unknown).IsEqualTo((byte)99);
            await Assert.That(saved.Animdata.GetAnimData(2)).IsNull();
        }

        [Test]
        public async Task A_saved_header_comes_from_the_clients_own_file()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            WriteAnimdata(firstDir, 1);
            WriteAnimdata(secondDir, 50);
            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            first.Animdata.Save(firstDir.Output);
            second.Animdata.Save(secondDir.Output);

            await Assert.That(System.BitConverter.ToInt32(firstDir.ReadOutput("animdata.mul"), 0)).IsEqualTo(1235);
            await Assert.That(System.BitConverter.ToInt32(secondDir.ReadOutput("animdata.mul"), 0)).IsEqualTo(1284);
        }

        [Test]
        public async Task Initialize_rereads_the_clients_file()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteAnimdata(dir, 1);
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            client.Animdata.AnimData.Clear();

            client.Animdata.Initialize();

            await Assert.That(client.Animdata.AnimData.Count).IsEqualTo(7);
        }

        [Test]
        public async Task Set_default_switches_what_the_static_class_sees()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteAnimdata(dir, 70);
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            UltimaClient.SetDefault(client);
            try
            {
                await Assert.That(Animdata.AnimData).IsSameReferenceAs(client.Animdata.AnimData);
                await Assert.That(Animdata.SlotCount).IsEqualTo(8);
                await Assert.That(Animdata.GetAnimData(0).Unknown).IsEqualTo((byte)71);

                Dictionary<int, Animdata.AnimdataEntry> replacement = new Dictionary<int, Animdata.AnimdataEntry>();
                Animdata.AnimData = replacement;
                await Assert.That(client.Animdata.AnimData).IsSameReferenceAs(replacement);
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            await Assert.That(Animdata.AnimData).IsSameReferenceAs(previous.Animdata.AnimData);
        }

        [Test]
        public async Task Loading_leaves_no_file_handle()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteAnimdata(dir, 1);

            UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            await Assert.That(client.Animdata.SlotCount).IsEqualTo(8);
            client.Dispose();

            await Assert.That(FileHandles.CanDelete(dir.FilePath("animdata.mul"))).IsTrue();
        }
    }
}
