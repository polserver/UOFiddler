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

using System.Linq;
using System.Threading.Tasks;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    /// <summary>
    /// <see cref="BodyConverterStore"/>, <see cref="BodyTableStore"/> and <see cref="MobTypeStore"/>.
    /// </summary>
    [NotInParallel(TestClient.StaticsKey)]
    public class BodyStoreTests
    {
        private static void WriteFirst(SyntheticDirectory dir)
        {
            BodyDefFixture.WriteBodyConv(dir,
                BodyDefFixture.BodyConvLine(10, anim2: 3),
                BodyDefFixture.BodyConvLine(11, anim3: 3),
                BodyDefFixture.BodyConvLine(12, anim4: 5),
                BodyDefFixture.BodyConvLine(13, anim5: 6),
                BodyDefFixture.BodyConvLine(14, anim6: 7),
                BodyDefFixture.BodyConvLine(15, anim2: 68),
                BodyDefFixture.BodyConvLine(16, anim2: 3));
            BodyDefFixture.WriteBody(dir, BodyDefFixture.BodyLine(20, 4, 33));
            BodyDefFixture.WriteMobTypes(dir,
                BodyDefFixture.MobTypeLine(1, "MONSTER", 0x10000),
                BodyDefFixture.MobTypeLine(400, "HUMAN", 0x2),
                "# a comment line",
                "bad line");
        }

        private static void WriteSecond(SyntheticDirectory dir)
        {
            BodyDefFixture.WriteBodyConv(dir, BodyDefFixture.BodyConvLine(10, anim3: 8));
            BodyDefFixture.WriteBody(dir, BodyDefFixture.BodyLine(21, 5, 7));
            BodyDefFixture.WriteMobTypes(dir, BodyDefFixture.MobTypeLine(1, "SEA_MONSTER", 0x4));
        }

        [Test]
        public async Task Bodyconv_def_converts_into_each_anim_file()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteFirst(dir);
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            BodyConverterStore conv = client.BodyConverter;

            int[] bodies = { 10, 11, 12, 13, 14, 15, 9 };
            int[] fileTypes = { 2, 3, 4, 5, 6, 2, 1 };
            int[] converted = { 3, 3, 5, 6, 7, 122, 9 };
            for (int i = 0; i < bodies.Length; ++i)
            {
                int body = bodies[i];
                await Assert.That(conv.Convert(ref body)).IsEqualTo(fileTypes[i]);
                await Assert.That(body).IsEqualTo(converted[i]);
            }

            await Assert.That(conv.Contains(10)).IsTrue();
            await Assert.That(conv.Contains(9)).IsFalse();
            await Assert.That(conv.Table1.Length).IsEqualTo(17);
            await Assert.That(conv.Table1[9]).IsEqualTo(-1);

            // anim2 id 3 is claimed by 10 and 16: the first row wins
            await Assert.That(conv.GetTrueBody(2, 3)).IsEqualTo(10);
            await Assert.That(conv.GetTrueBody(3, 3)).IsEqualTo(11);
            await Assert.That(conv.GetTrueBody(6, 7)).IsEqualTo(14);
            await Assert.That(conv.GetTrueBody(1, 123)).IsEqualTo(123);
            await Assert.That(conv.GetTrueBody(4, 99)).IsEqualTo(-1);
            await Assert.That(conv.GetTrueBody(2, -1)).IsEqualTo(-1);
        }

        [Test]
        public async Task Body_def_and_mobtypes_are_read()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteFirst(dir);
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            BodyTableEntry entry = client.BodyTable.Entries[20];
            await Assert.That(entry.OldId).IsEqualTo(4);
            await Assert.That(entry.NewId).IsEqualTo(20);
            await Assert.That(entry.NewHue).IsEqualTo(33);
            await Assert.That(client.BodyTable.Entries.Count).IsEqualTo(1);

            MobTypeStore mobTypes = client.MobTypes;
            await Assert.That(mobTypes.IsLoaded).IsTrue();
            await Assert.That(mobTypes.TryGet(400, out MobType type, out uint flags)).IsTrue();
            await Assert.That(type).IsEqualTo(MobType.Human);
            await Assert.That(flags).IsEqualTo(0x2u);
            await Assert.That(mobTypes.GetFlags(1)).IsEqualTo(0x10000u);
            await Assert.That(mobTypes.GetTypeOrDefault(2)).IsEqualTo(MobType.Monster);
            await Assert.That(mobTypes.GetDefinedBodies().OrderBy(b => b).ToArray()).IsEquivalentTo(new[] { 1, 400 });
        }

        [Test]
        public async Task A_client_without_the_files_has_no_tables()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            await Assert.That(client.BodyConverter.Table1).IsNull();
            int body = 10;
            await Assert.That(client.BodyConverter.Convert(ref body)).IsEqualTo(1);
            await Assert.That(client.BodyTable.Entries.Count).IsEqualTo(0);
            await Assert.That(client.MobTypes.IsLoaded).IsFalse();
        }

        [Test]
        public async Task Two_clients_read_their_own_tables()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            WriteFirst(firstDir);
            WriteSecond(secondDir);
            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            int firstBody = 10;
            int secondBody = 10;
            await Assert.That(first.BodyConverter.Convert(ref firstBody)).IsEqualTo(2);
            await Assert.That(second.BodyConverter.Convert(ref secondBody)).IsEqualTo(3);
            await Assert.That(firstBody).IsEqualTo(3);
            await Assert.That(secondBody).IsEqualTo(8);

            await Assert.That(first.BodyTable.Entries.ContainsKey(20)).IsTrue();
            await Assert.That(second.BodyTable.Entries.ContainsKey(20)).IsFalse();
            await Assert.That(second.BodyTable.Entries[21].OldId).IsEqualTo(5);

            await Assert.That(first.MobTypes.GetTypeOrDefault(1)).IsEqualTo(MobType.Monster);
            await Assert.That(second.MobTypes.GetTypeOrDefault(1)).IsEqualTo(MobType.Sea);
            await Assert.That(second.MobTypes.GetFlags(400)).IsEqualTo(0u);
        }

        [Test]
        public async Task Reloading_one_client_leaves_the_other_alone()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            WriteFirst(firstDir);
            WriteFirst(secondDir);
            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));
            await Assert.That(second.MobTypes.IsLoaded).IsTrue();
            await Assert.That(second.BodyConverter.Contains(10)).IsTrue();
            await Assert.That(second.BodyTable.Entries.Count).IsEqualTo(1);

            WriteSecond(firstDir);
            WriteSecond(secondDir);
            first.MobTypes.Reload();
            first.BodyConverter.Initialize();
            first.BodyTable.Initialize();

            await Assert.That(first.MobTypes.GetTypeOrDefault(1)).IsEqualTo(MobType.Sea);
            await Assert.That(second.MobTypes.GetTypeOrDefault(1)).IsEqualTo(MobType.Monster);
            await Assert.That(first.BodyConverter.Contains(11)).IsFalse();
            await Assert.That(second.BodyConverter.Contains(11)).IsTrue();
            await Assert.That(first.BodyTable.Entries.ContainsKey(21)).IsTrue();
            await Assert.That(second.BodyTable.Entries.ContainsKey(21)).IsFalse();
        }

        [Test]
        public async Task Set_default_switches_what_the_static_classes_see()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteSecond(dir);
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            await Assert.That(client.MobTypes.IsLoaded).IsTrue();

            UltimaClient.SetDefault(client);
            try
            {
                int body = 10;
                await Assert.That(BodyConverter.Convert(ref body)).IsEqualTo(3);
                await Assert.That(BodyConverter.Table2).IsSameReferenceAs(client.BodyConverter.Table2);
                await Assert.That(BodyConverter.GetTrueBody(3, 8)).IsEqualTo(10);
                await Assert.That(BodyTable.Entries).IsSameReferenceAs(client.BodyTable.Entries);
                await Assert.That(MobTypes.GetTypeOrDefault(1)).IsEqualTo(MobType.Sea);
                await Assert.That(MobTypes.TryGet(1, out MobType _, out uint flags)).IsTrue();
                await Assert.That(flags).IsEqualTo(0x4u);
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            await Assert.That(BodyTable.Entries).IsSameReferenceAs(previous.BodyTable.Entries);
        }

        [Test]
        public async Task Reading_the_tables_keeps_no_file_open()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteFirst(dir);
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            await Assert.That(client.BodyConverter.Contains(10)).IsTrue();
            await Assert.That(client.BodyTable.Entries.Count).IsEqualTo(1);
            await Assert.That(client.MobTypes.IsLoaded).IsTrue();

            await Assert.That(FileHandles.CanDelete(dir.FilePath("bodyconv.def"))).IsTrue();
            await Assert.That(FileHandles.CanDelete(dir.FilePath("body.def"))).IsTrue();
            await Assert.That(FileHandles.CanDelete(dir.FilePath("mobtypes.txt"))).IsTrue();
        }
    }
}
