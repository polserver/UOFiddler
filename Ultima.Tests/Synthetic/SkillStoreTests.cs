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
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    [NotInParallel(TestClient.StaticsKey)]
    public class SkillStoreTests
    {
        private static void WriteSkills(SyntheticDirectory dir, string first)
        {
            (byte[] index, byte[] data) = SkillsFixture.Build(new List<MulEntry>
            {
                SkillsFixture.Skill(first, true, 1),
                null,
                SkillsFixture.Skill("Anatomy", false, 2)
            });
            dir.Write("skills.idx", index);
            dir.Write("skills.mul", data);
        }

        [Test]
        public async Task Two_clients_read_their_own_skills()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            WriteSkills(firstDir, "Alchemy");
            WriteSkills(secondDir, "Archery");

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            await Assert.That(first.Skills.SkillEntries[0].Name).IsEqualTo("Alchemy");
            await Assert.That(second.Skills.SkillEntries[0].Name).IsEqualTo("Archery");
            await Assert.That(second.Skills.GetSkill(2).Name).IsEqualTo("Anatomy");
            await Assert.That(first.Skills.GetSkill(1)).IsNull();
        }

        [Test]
        public async Task Edits_and_saves_of_one_client_do_not_reach_the_other()
        {
            using SyntheticDirectory firstDir = new SyntheticDirectory();
            using SyntheticDirectory secondDir = new SyntheticDirectory();
            WriteSkills(firstDir, "Alchemy");
            WriteSkills(secondDir, "Archery");
            byte[] secondBefore = secondDir.Read("skills.mul");

            using UltimaClient first = new UltimaClient(ClientFiles.FromDirectory(firstDir.Path));
            using UltimaClient second = new UltimaClient(ClientFiles.FromDirectory(secondDir.Path));

            first.Skills.SkillEntries[0].Name = "Edited";
            first.Skills.Save(firstDir.Output);

            await Assert.That(second.Skills.SkillEntries[0].Name).IsEqualTo("Archery");
            await Assert.That(secondDir.Read("skills.mul")).IsEquivalentTo(secondBefore);

            using UltimaClient saved = new UltimaClient(ClientFiles.FromDirectory(firstDir.Output));
            await Assert.That(saved.Skills.SkillEntries[0].Name).IsEqualTo("Edited");
        }

        [Test]
        public async Task Set_default_switches_what_the_static_class_sees()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteSkills(dir, "Fencing");
            UltimaClient previous = UltimaClient.Default;
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            UltimaClient.SetDefault(client);
            try
            {
                await Assert.That(Skills.SkillEntries).IsSameReferenceAs(client.Skills.SkillEntries);
                await Assert.That(Skills.SkillEntries[0].Name).IsEqualTo("Fencing");
                List<SkillInfo> replacement = new List<SkillInfo>();
                Skills.SkillEntries = replacement;
                await Assert.That(client.Skills.SkillEntries).IsSameReferenceAs(replacement);
            }
            finally
            {
                UltimaClient.SetDefault(previous);
            }

            await Assert.That(Skills.SkillEntries).IsSameReferenceAs(previous.Skills.SkillEntries);
        }

        [Test]
        public async Task Disposing_a_client_releases_the_skill_files()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            WriteSkills(dir, "Alchemy");

            UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(dir.Path));
            await Assert.That(client.Skills.GetSkill(0)).IsNotNull();
            await Assert.That(FileHandles.CanDelete(dir.FilePath("skills.mul"))).IsFalse();

            client.Dispose();

            await Assert.That(FileHandles.CanDelete(dir.FilePath("skills.mul"))).IsTrue();
            await Assert.That(() => client.Skills.GetSkill(0)).Throws<ObjectDisposedException>();
            await Assert.That(() => client.Skills.Reload()).Throws<ObjectDisposedException>();
        }
    }
}
