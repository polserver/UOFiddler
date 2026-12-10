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
using UoFiddler.Controls.Classes;

namespace UoFiddler.Tests
{
    /// <summary>
    /// <see cref="GumpTable"/> and <see cref="EquipTable"/>: each load reads one file into a new table, so the
    /// Dress tab's reload starts from scratch instead of keeping the entries of the files it read before.
    /// </summary>
    public class DressTablesTests
    {
        [Test]
        public async Task A_gump_table_holds_only_the_entries_of_the_file_it_was_loaded_from()
        {
            using TestAppData appData = new TestAppData();
            string first = appData.AppDataFile("gump-first.def");
            string second = appData.AppDataFile("gump-second.def");
            File.WriteAllText(first, "# comment\r\n50000 {50100} 33\r\n50001 {50101} 0\r\n");
            File.WriteAllText(second, "50002 {50102} 7\r\n");

            GumpTable before = GumpTable.Load(first);
            GumpTable after = GumpTable.Load(second);

            await Assert.That(before.Entries.Count).IsEqualTo(2);
            await Assert.That(before.Entries[50000].NewId).IsEqualTo(50100);
            await Assert.That(before.Entries[50000].NewHue).IsEqualTo(33);

            await Assert.That(after.Entries.Count).IsEqualTo(1);
            await Assert.That(after.Entries.ContainsKey(50000)).IsFalse();
            await Assert.That(after.Entries[50002].NewHue).IsEqualTo(7);
        }

        [Test]
        public async Task An_equip_table_sorts_entries_by_body_and_holds_only_its_own_file()
        {
            using TestAppData appData = new TestAppData();
            string first = appData.AppDataFile("equip-first.def");
            string second = appData.AppDataFile("equip-second.def");
            File.WriteAllText(first, "#bodyType\t#equipmentID\t#convertToID\t#GumpIDToUse\t#hue\r\n"
                + "400\t512\t600\t0\t0\r\n"
                + "401\t512\t601\t-1\t5\r\n"
                + "605\t513\t602\t51000\t0\r\n"
                + "999\t514\t603\t0\t0\r\n");
            File.WriteAllText(second, "667\t515\t604\t0\t0\r\n");

            EquipTable before = EquipTable.Load(first);
            EquipTable after = EquipTable.Load(second);

            await Assert.That(before.HumanMale[512].NewId).IsEqualTo(512 + 50000);
            await Assert.That(before.HumanFemale[512].NewId).IsEqualTo(601 + 50000);
            await Assert.That(before.HumanFemale[512].NewHue).IsEqualTo(5);
            await Assert.That(before.ElvenMale[513].NewId).IsEqualTo(51000);
            await Assert.That(before.Misc[514][999].NewAnim).IsEqualTo(603);

            await Assert.That(after.HumanMale.Count).IsEqualTo(0);
            await Assert.That(after.Misc.Count).IsEqualTo(0);
            await Assert.That(after.GargoyleFemale[515].NewAnim).IsEqualTo(604);
        }

        [Test]
        public async Task A_missing_file_gives_empty_tables()
        {
            await Assert.That(GumpTable.Load((string)null).Entries.Count).IsEqualTo(0);
            await Assert.That(EquipTable.Load((string)null).HumanMale.Count).IsEqualTo(0);
        }
    }
}
