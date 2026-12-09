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

using System.Threading.Tasks;
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    [NotInParallel(TestClient.StaticsKey)]
    public class SkillGroupStoreTests
    {
        private static void WriteGroups(SyntheticDirectory dir, string name, bool unicode = false)
        {
            dir.Write("skillgrp.mul", SkillGroupFixture.Build(new[] { name, "Crafting" }, new[] { 0, 1, 2 }, unicode));
        }

        [Test]
        public async Task Groups_are_read_with_misc_first_and_a_group_id_per_skill()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteGroups(dir, "Combat");
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));

            await Assert.That(client.SkillGroups.List.Count).IsEqualTo(3);
            await Assert.That(client.SkillGroups.List[0].Name).IsEqualTo("Misc");
            await Assert.That(client.SkillGroups.List[1].Name).IsEqualTo("Combat");
            await Assert.That(client.SkillGroups.List[2].Name).IsEqualTo("Crafting");
            await Assert.That(client.SkillGroups.SkillList.Count).IsEqualTo(3);
            await Assert.That(client.SkillGroups.SkillList[2]).IsEqualTo(2);
            await Assert.That(client.SkillGroups.Unicode).IsFalse();
        }

        [Test]
        public async Task Two_clients_read_their_own_groups()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            WriteGroups(firstDir, "Combat");
            WriteGroups(secondDir, "Magic", unicode: true);

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            await Assert.That(first.SkillGroups.List[1].Name).IsEqualTo("Combat");
            await Assert.That(second.SkillGroups.List[1].Name).IsEqualTo("Magic");
            await Assert.That(first.SkillGroups.Unicode).IsFalse();
            await Assert.That(second.SkillGroups.Unicode).IsTrue();
        }

        [Test]
        public async Task Edits_and_saves_of_one_client_do_not_reach_the_other()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            WriteGroups(firstDir, "Combat");
            WriteGroups(secondDir, "Magic");
            byte[] secondBefore = secondDir.Read("skillgrp.mul");

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            first.SkillGroups.List.Add(new SkillGroup("Extra"));
            first.SkillGroups.SkillList[0] = 3;
            first.SkillGroups.Save(firstDir.Output);

            await Assert.That(second.SkillGroups.List.Count).IsEqualTo(3);
            await Assert.That(second.SkillGroups.SkillList[0]).IsEqualTo(0);
            await Assert.That(secondDir.Read("skillgrp.mul")).IsEquivalentTo(secondBefore);

            using UltimaClient saved = new UltimaClient(ClientFiles.FromDirectory(firstDir.Output));
            await Assert.That(saved.SkillGroups.List.Count).IsEqualTo(4);
            await Assert.That(saved.SkillGroups.List[3].Name).IsEqualTo("Extra");
            await Assert.That(saved.SkillGroups.SkillList[0]).IsEqualTo(3);
        }

        [Test]
        public async Task Initialize_rereads_the_clients_file()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteGroups(dir, "Combat");
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            await Assert.That(client.SkillGroups.List[1].Name).IsEqualTo("Combat");

            WriteGroups(dir, "Changed");
            client.SkillGroups.Initialize();

            await Assert.That(client.SkillGroups.List[1].Name).IsEqualTo("Changed");
        }

        [Test]
        public async Task Set_default_switches_what_the_static_class_sees()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteGroups(dir, "Combat", unicode: true);
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            UltimaClient.SetDefault(client);
            try
            {
                await Assert.That(SkillGroups.List).IsSameReferenceAs(client.SkillGroups.List);
                await Assert.That(SkillGroups.List[1].Name).IsEqualTo("Combat");
                await Assert.That(SkillGroups.SkillList.Count).IsEqualTo(3);
                await Assert.That(SkillGroups.Unicode).IsTrue();
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            await Assert.That(SkillGroups.List).IsSameReferenceAs(previous.SkillGroups.List);
        }

        [Test]
        public async Task A_client_with_no_skillgrp_file_has_only_misc_and_leaves_no_handle()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteGroups(dir, "Combat");
            UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            await Assert.That(client.SkillGroups.List.Count).IsEqualTo(3);
            await Assert.That(FileHandles.CanDelete(dir.FilePath("skillgrp.mul"))).IsTrue();
            client.Dispose();

            using UltimaClient empty = new UltimaClient(new ClientFiles());
            await Assert.That(empty.SkillGroups.List.Count).IsEqualTo(1);
            await Assert.That(empty.SkillGroups.SkillList.Count).IsEqualTo(0);
        }
    }
}
