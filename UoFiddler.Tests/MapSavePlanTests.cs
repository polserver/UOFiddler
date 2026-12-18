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
using UoFiddler.Controls.Classes;

namespace UoFiddler.Tests
{
    /// <summary>The decisions of the Map tab's Save dialog: the confirm button's text and the files a choice writes.</summary>
    public class MapSavePlanTests
    {
        private static MapSaveRow Row(int mapId, int fileIndex, bool statics, bool map)
        {
            return new MapSaveRow(mapId, fileIndex, $"Map {mapId}") { Statics = statics, Map = map };
        }

        [Test]
        [Arguments(false, false, "Save", false)]
        [Arguments(true, false, "Save Statics", true)]
        [Arguments(false, true, "Save Map", true)]
        [Arguments(true, true, "Save Map + Statics", true)]
        public async Task Confirm_text_follows_the_ticks_of_one_map(bool statics, bool map, string text, bool enabled)
        {
            List<MapSaveRow> rows = new List<MapSaveRow> { Row(1, 1, statics, map) };

            await Assert.That(MapSavePlan.ConfirmText(rows)).IsEqualTo(text);
            await Assert.That(MapSavePlan.CanConfirm(rows)).IsEqualTo(enabled);
        }

        [Test]
        public async Task Confirm_text_across_maps()
        {
            List<MapSaveRow> staticsOnly = new List<MapSaveRow> { Row(0, 0, true, false), Row(1, 1, true, false) };
            List<MapSaveRow> mixed = new List<MapSaveRow> { Row(0, 0, true, false), Row(1, 1, false, true) };
            List<MapSaveRow> oneUnticked = new List<MapSaveRow> { Row(0, 0, false, false), Row(1, 1, false, true) };
            List<MapSaveRow> none = new List<MapSaveRow> { Row(0, 0, false, false), Row(1, 1, false, false) };

            await Assert.That(MapSavePlan.ConfirmText(staticsOnly)).IsEqualTo("Save Statics");
            await Assert.That(MapSavePlan.ConfirmText(mixed)).IsEqualTo("Save Map + Statics");
            await Assert.That(MapSavePlan.ConfirmText(oneUnticked)).IsEqualTo("Save Map");
            await Assert.That(MapSavePlan.ConfirmText(none)).IsEqualTo("Save");
            await Assert.That(MapSavePlan.CanConfirm(none)).IsFalse();
            await Assert.That(MapSavePlan.CanConfirm(oneUnticked)).IsTrue();
        }

        [Test]
        public async Task Files_list_the_statics_pair_then_the_map_of_each_ticked_map()
        {
            // Trammel of a client without map1 reads facet 0: its statics are staidx0/statics0, Rewrite Map File writes map1.
            List<MapSaveRow> rows = new List<MapSaveRow>
            {
                Row(0, 0, false, false),
                Row(1, 0, true, true),
                Row(3, 3, true, false),
                Row(4, 4, false, true)
            };

            IReadOnlyList<string> files = MapSavePlan.FileNames(rows);

            await Assert.That(string.Join(", ", files))
                .IsEqualTo("staidx0.mul, statics0.mul, map1.mul, staidx3.mul, statics3.mul, map4.mul");
        }

        [Test]
        public async Task A_map_saved_as_uop_is_listed_by_its_uop_name()
        {
            MapSaveRow row = Row(2, 2, true, true);
            row.MapUop = true;

            await Assert.That(string.Join(", ", MapSavePlan.FileNames(new[] { row })))
                .IsEqualTo("staidx2.mul, statics2.mul, map2LegacyMUL.uop");
        }

        [Test]
        public async Task A_shared_statics_file_is_listed_once()
        {
            List<MapSaveRow> rows = new List<MapSaveRow> { Row(0, 0, true, false), Row(1, 0, true, false) };

            await Assert.That(string.Join(", ", MapSavePlan.FileNames(rows))).IsEqualTo("staidx0.mul, statics0.mul");
        }

        [Test]
        public async Task Two_maps_sharing_a_statics_file_cannot_both_be_ticked()
        {
            List<MapSaveRow> rows = new List<MapSaveRow>
            {
                new MapSaveRow(0, 0, "Felucca") { Statics = true },
                new MapSaveRow(1, 0, "Trammel") { Statics = true },
                new MapSaveRow(3, 3, "Malas") { Statics = true }
            };

            IReadOnlyList<string> conflicts = MapSavePlan.SharedFileConflicts(rows);

            await Assert.That(conflicts.Count).IsEqualTo(1);
            await Assert.That(conflicts[0]).IsEqualTo("Felucca and Trammel share staidx0.mul and statics0.mul: tick Statics on one of them.");
            await Assert.That(MapSavePlan.CanConfirm(rows)).IsFalse();

            rows[1].Statics = false;
            await Assert.That(MapSavePlan.SharedFileConflicts(rows)).IsEmpty();
            await Assert.That(MapSavePlan.CanConfirm(rows)).IsTrue();

            // A Map tick on the second map writes map1.mul, no shared file.
            rows[1].Map = true;
            await Assert.That(MapSavePlan.SharedFileConflicts(rows)).IsEmpty();
        }

        [Test]
        public async Task Default_ticks_take_statics_of_the_first_map_of_a_shared_file_only()
        {
            List<MapSaveRow> rows = new List<MapSaveRow>
            {
                new MapSaveRow(0, 0, "Felucca"),
                new MapSaveRow(1, 0, "Trammel"),
                new MapSaveRow(3, 3, "Malas")
            };

            MapSavePlan.TickDefaults(rows);

            await Assert.That(rows[0].Statics).IsTrue();
            await Assert.That(rows[1].Statics).IsFalse();
            await Assert.That(rows[2].Statics).IsTrue();
            await Assert.That(rows.TrueForAll(row => !row.Map)).IsTrue();
        }

        [Test]
        public async Task A_map_without_its_file_cannot_be_ticked_for_map()
        {
            MapSaveRow row = new MapSaveRow(1, 0, "Trammel", canWriteMap: false) { Statics = true };
            row.Map = true;

            await Assert.That(row.CanWriteMap).IsFalse();
            await Assert.That(row.Map).IsFalse();
            await Assert.That(MapSavePlan.ConfirmText(new[] { row })).IsEqualTo("Save Statics");
            await Assert.That(MapSavePlan.FileNames(new[] { row })).DoesNotContain("map1.mul");
        }

        [Test]
        public async Task Notes_name_a_missing_map_file_an_override_pair_diff_patches_and_a_shared_file()
        {
            List<MapSaveRow> rows = new List<MapSaveRow>
            {
                new MapSaveRow(0, 0, "Felucca") { Statics = true, HasOverride = true, HasDiffPatches = true },
                new MapSaveRow(1, 0, "Trammel", canWriteMap: false),
                new MapSaveRow(3, 3, "Malas") { HasOverride = true }
            };

            IReadOnlyList<string> notes = MapSavePlan.Notes(rows);

            await Assert.That(string.Join("|", notes)).IsEqualTo(string.Join("|",
                "Felucca: staidx0x.mul is present; the client reads that pair instead, so the saved statics may not show in game.",
                "Felucca: Use Map Diff patches are drawn but not saved; Write Files > Diff to Map Copy... writes the same files, without these changes.",
                "Felucca and Trammel share staidx0.mul and statics0.mul: the one not saved stays unsaved, and saving it later overwrites the other's file.",
                "Trammel: no map1.mul or map1LegacyMUL.uop in this client, so Map cannot be written."));
        }

        [Test]
        public async Task A_map_on_a_shared_file_is_noted_even_when_it_is_the_only_row()
        {
            // A later Save of Trammel alone, after Felucca was saved: both read facet 0 of a client without map1.
            List<MapSaveRow> rows = new List<MapSaveRow>
            {
                new MapSaveRow(1, 0, "Trammel") { Statics = true, SharesFileWith = new[] { "Felucca" } }
            };

            IReadOnlyList<string> notes = MapSavePlan.Notes(rows);

            await Assert.That(string.Join("|", notes)).IsEqualTo(
                "Trammel reads staidx0.mul and statics0.mul with Felucca: this writes them from the client's files plus Trammel's changes only, replacing any earlier save of Felucca in the output folder.");

            rows[0].Statics = false;
            await Assert.That(MapSavePlan.Notes(rows)).IsEmpty();
        }

        [Test]
        public async Task A_map_on_a_file_of_its_own_has_no_shared_note()
        {
            List<MapSaveRow> rows = new List<MapSaveRow> { new MapSaveRow(3, 3, "Malas") { Statics = true } };

            await Assert.That(MapSavePlan.Notes(rows)).IsEmpty();
        }

        [Test]
        public async Task No_ticks_write_no_files()
        {
            List<MapSaveRow> rows = new List<MapSaveRow> { Row(2, 2, false, false) };

            await Assert.That(MapSavePlan.FileNames(rows)).IsEmpty();
        }

        [Test]
        public async Task Saved_message_names_the_files_and_the_folder()
        {
            string message = MapSavePlan.SavedMessage(new[] { "staidx1.mul", "statics1.mul" }, @"C:\out");

            await Assert.That(message).IsEqualTo(@"Saved staidx1.mul, statics1.mul to C:\out");
        }
    }
}
