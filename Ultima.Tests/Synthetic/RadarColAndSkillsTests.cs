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
using Ultima.Tests.Fixtures;

namespace Ultima.Tests.Synthetic
{
    [NotInParallel(TestClient.StaticsKey)]
    public class RadarColTests
    {
        private const int Count = 0x4000 + 0x100;

        private static void Load(SyntheticDirectory dir, byte[] file)
        {
            dir.Write("radarcol.mul", file);
            dir.Activate();
            RadarCol.Initialize();
        }

        [Test]
        public async Task Land_and_item_colors_are_read_from_their_halves()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Load(dir, RadarColFixture.Build(Count));

            await Assert.That(RadarCol.Colors.Length).IsEqualTo(Count);
            await Assert.That(RadarCol.GetLandColor(5)).IsEqualTo(RadarColFixture.Color(5));
            await Assert.That(RadarCol.GetLandColor(0x3FFF)).IsEqualTo(RadarColFixture.Color(0x3FFF));
            await Assert.That(RadarCol.GetItemColor(3)).IsEqualTo(RadarColFixture.Color(0x4003));
            await Assert.That(RadarCol.GetItemColor(0xFF)).IsEqualTo(RadarColFixture.Color(0x40FF));
        }

        [Test]
        public async Task Ids_past_the_end_of_the_file_read_as_zero()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Load(dir, RadarColFixture.Build(Count));

            await Assert.That(RadarCol.GetItemColor(0x100)).IsEqualTo((ushort)0);
            await Assert.That(RadarCol.GetItemColor(0xFFFF)).IsEqualTo((ushort)0);
            await Assert.That(RadarCol.GetLandColor(Count)).IsEqualTo((ushort)0);
        }

        [Test]
        public async Task Missing_file_gives_a_zeroed_table_of_the_usual_size()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Activate();
            RadarCol.Initialize();

            await Assert.That(RadarCol.Colors.Length).IsEqualTo(0x8000);
            await Assert.That(RadarCol.GetLandColor(5)).IsEqualTo((ushort)0);
        }

        [Test]
        public async Task Unmodified_radar_colors_save_back_to_the_same_bytes()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            byte[] file = RadarColFixture.Build(Count);
            Load(dir, file);

            string output = Path.Combine(dir.Output, "radarcol.mul");
            RadarCol.Save(output);

            await Assert.That(Pixels.Diff(File.ReadAllBytes(output), file)).IsEqualTo("identical");
        }

        [Test]
        public async Task Edited_colors_are_saved()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Load(dir, RadarColFixture.Build(Count));

            RadarCol.SetLandColor(5, 0x1111);
            RadarCol.SetItemColor(3, 0x2222);
            string output = Path.Combine(dir.Output, "radarcol.mul");
            RadarCol.Save(output);

            byte[] saved = File.ReadAllBytes(output);
            await Assert.That(saved.Length).IsEqualTo(Count * 2);
            await Assert.That(System.BitConverter.ToUInt16(saved, 5 * 2)).IsEqualTo((ushort)0x1111);
            await Assert.That(System.BitConverter.ToUInt16(saved, 0x4003 * 2)).IsEqualTo((ushort)0x2222);
            await Assert.That(System.BitConverter.ToUInt16(saved, 6 * 2)).IsEqualTo(RadarColFixture.Color(6));
        }

        [Test]
        public async Task Csv_export_and_import_restore_the_table_and_import_grows_it()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Load(dir, RadarColFixture.Build(Count));
            string csv = dir.FilePath("radarcol.csv");

            RadarCol.ExportToCSV(csv);
            RadarCol.SetLandColor(5, 0);
            await Assert.That(RadarCol.GetLandColor(5)).IsEqualTo((ushort)0);
            RadarCol.ImportFromCSV(csv);
            await Assert.That(RadarCol.GetLandColor(5)).IsEqualTo(RadarColFixture.Color(5));
            await Assert.That(RadarCol.Colors.Length).IsEqualTo(Count);

            File.WriteAllText(csv, "ID;Color\n0x5000;77\n0x20000;1\n");
            RadarCol.ImportFromCSV(csv);
            await Assert.That(RadarCol.Colors.Length).IsEqualTo(0x5001);
            await Assert.That(RadarCol.Colors[0x5000]).IsEqualTo((ushort)77);
        }
    }

    [NotInParallel(TestClient.StaticsKey)]
    public class SkillsTests
    {
        // 0 Alchemy (action), 1 unused, 2 Anatomy, 3 a Latin-1 name, 4 unused at the end
        private static List<MulEntry> Slots()
        {
            return new List<MulEntry>
            {
                SkillsFixture.Skill("Alchemy", true, 11),
                null,
                SkillsFixture.Skill("Anatomy", false, 5),
                SkillsFixture.Skill("Café", false, 0),
                null
            };
        }

        private static void Load(SyntheticDirectory dir, List<MulEntry> slots)
        {
            (byte[] index, byte[] data) = SkillsFixture.Build(slots);
            dir.Write("skills.idx", index);
            dir.Write("skills.mul", data);
            dir.Activate();
            Skills.Reload();
        }

        [Test]
        public async Task Skills_are_read_with_name_action_flag_and_extra()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Load(dir, Slots());

            // the unused slot in the middle keeps its position, the unused one at the end is dropped
            await Assert.That(Skills.SkillEntries.Count).IsEqualTo(4);

            SkillInfo alchemy = Skills.SkillEntries[0];
            await Assert.That(alchemy.Name).IsEqualTo("Alchemy");
            await Assert.That(alchemy.IsAction).IsTrue();
            await Assert.That(alchemy.Extra).IsEqualTo(11);
            await Assert.That(alchemy.Index).IsEqualTo(0);

            await Assert.That(Skills.SkillEntries[1].IsEmpty).IsTrue();
            await Assert.That(Skills.SkillEntries[2].Name).IsEqualTo("Anatomy");
            await Assert.That(Skills.SkillEntries[2].IsAction).IsFalse();
            await Assert.That(Skills.SkillEntries[2].Index).IsEqualTo(2);
            await Assert.That(Skills.SkillEntries[3].Name).IsEqualTo("Café");
        }

        [Test]
        public async Task GetSkill_returns_null_for_unused_and_missing_slots()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Load(dir, Slots());

            await Assert.That(Skills.GetSkill(0).Name).IsEqualTo("Alchemy");
            await Assert.That(Skills.GetSkill(1)).IsNull();
            await Assert.That(Skills.GetSkill(4)).IsNull();
            await Assert.That(Skills.GetSkill(99)).IsNull();
            await Assert.That(Skills.GetSkill(-1)).IsNull();
        }

        [Test]
        public async Task Missing_files_give_no_skills()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            dir.Activate();
            Skills.Reload();

            await Assert.That(Skills.SkillEntries.Count).IsEqualTo(0);
        }

        [Test]
        public async Task Unmodified_skills_save_back_to_the_same_bytes()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Load(dir, Slots());

            Skills.Save(dir.Output);

            (byte[] index, byte[] data) = SkillsFixture.Build(Slots());
            await Assert.That(Pixels.Diff(dir.ReadOutput("skills.idx"), index)).IsEqualTo("identical");
            await Assert.That(Pixels.Diff(dir.ReadOutput("skills.mul"), data)).IsEqualTo("identical");
        }

        [Test]
        public async Task Edited_skills_are_saved_and_read_back()
        {
            using SyntheticDirectory dir = new SyntheticDirectory();
            Load(dir, Slots());

            Skills.SkillEntries[2].Name = "Anatomie";
            Skills.SkillEntries[2].IsAction = true;
            Skills.SkillEntries[0].Name = string.Empty;
            Skills.Save(dir.Output);

            TestClient.PointAt(dir.Output);
            Skills.Reload();
            await Assert.That(Skills.SkillEntries[0].IsEmpty).IsTrue();
            await Assert.That(Skills.SkillEntries[2].Name).IsEqualTo("Anatomie");
            await Assert.That(Skills.SkillEntries[2].IsAction).IsTrue();
            await Assert.That(Skills.SkillEntries[3].Name).IsEqualTo("Café");
        }
    }
}
