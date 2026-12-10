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
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.UserControls;

namespace UoFiddler.Tests
{
    /// <summary>
    /// <see cref="MapOverlayStore"/>: markers survive a save and load in the AppData folder, a store that never read
    /// the file never writes it, and the file is byte for byte what the map tab wrote before the store existed
    /// (<c>Fixtures\MapOverlays_legacy.xml</c>, written by the former static <c>MapControl.SaveMapOverlays</c>).
    /// </summary>
    public class MapOverlayStoreTests
    {
        private static string LegacyFixture => Path.Combine(TestAppData.FixturesDirectory, "MapOverlays_legacy.xml");

        [Test]
        public async Task Added_markers_are_saved_and_loaded_again()
        {
            using TestAppData appData = new TestAppData();
            using (MapOverlayStore store = new MapOverlayStore(appData.Paths))
            {
                store.Add(100, 200, 0, Color.Red, "Britain bank");
                store.Add(5000, 3000, 1, Color.FromArgb(128, 10, 20, 30), "a <b> & \"c\"");
                OverlayCursor removed = store.Add(7, 8, 1, Color.Blue, "removed");
                store.Add(2560, 2048, 4, Color.White, "Zento é");
                await Assert.That(store.Remove(removed)).IsTrue();
                store.Save();
            }

            using MapOverlayStore loaded = new MapOverlayStore(appData.Paths);
            loaded.Load();

            await Assert.That(Describe(loaded, 0)).IsEquivalentTo(new[] { "100,200,0,-65536,Britain bank" });
            await Assert.That(Describe(loaded, 1)).IsEquivalentTo(new[] { $"5000,3000,1,{Color.FromArgb(128, 10, 20, 30).ToArgb()},a <b> & \"c\"" });
            await Assert.That(Describe(loaded, 2)).IsEmpty();
            await Assert.That(Describe(loaded, 4)).IsEquivalentTo(new[] { "2560,2048,4,-1,Zento é" });
        }

        [Test]
        public async Task Markers_of_the_last_facet_are_saved_too()
        {
            using TestAppData appData = new TestAppData();
            using (MapOverlayStore store = new MapOverlayStore(appData.Paths))
            {
                store.Add(900, 900, MapOverlayStore.MapCount - 1, Color.Yellow, "TerMur");
                store.Save();
            }

            using MapOverlayStore loaded = new MapOverlayStore(appData.Paths);
            loaded.Load();

            await Assert.That(Describe(loaded, MapOverlayStore.MapCount - 1)).IsEquivalentTo(new[] { "900,900,5,-256,TerMur" });
        }

        [Test]
        public async Task A_store_that_never_read_the_file_does_not_write_it()
        {
            using TestAppData appData = new TestAppData();
            string file = appData.AppDataFile(MapOverlayStore.FileName);

            // No file: saving and disposing an untouched store creates none.
            using (MapOverlayStore store = new MapOverlayStore(appData.Paths))
            {
                store.Save();
            }

            await Assert.That(File.Exists(file)).IsFalse();

            // An existing file: left exactly as it was.
            File.Copy(LegacyFixture, file);
            DateTime written = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(file, written);
            using (MapOverlayStore store = new MapOverlayStore(appData.Paths))
            {
                store.Save();
                await Assert.That(store.IsLoaded).IsFalse();
            }

            await Assert.That(File.ReadAllBytes(file).SequenceEqual(File.ReadAllBytes(LegacyFixture))).IsTrue();
            await Assert.That(File.GetLastWriteTimeUtc(file)).IsEqualTo(written);
        }

        [Test]
        public async Task Saving_without_markers_keeps_the_old_file()
        {
            using TestAppData appData = new TestAppData();
            string file = appData.AppDataFile(MapOverlayStore.FileName);
            File.Copy(LegacyFixture, file);

            using (MapOverlayStore store = new MapOverlayStore(appData.Paths))
            {
                store.Load();
                foreach (OverlayObject marker in Enumerable.Range(0, MapOverlayStore.MapCount).SelectMany(m => store.GetMarkers(m).ToList()))
                {
                    store.Remove(marker);
                }

                store.Save();
            }

            await Assert.That(File.ReadAllBytes(file).SequenceEqual(File.ReadAllBytes(LegacyFixture))).IsTrue();
        }

        [Test]
        public async Task The_file_matches_what_the_map_tab_wrote_before()
        {
            using TestAppData appData = new TestAppData();
            string file = appData.AppDataFile(MapOverlayStore.FileName);
            byte[] legacy = File.ReadAllBytes(LegacyFixture);

            // The same markers the fixture was written from.
            using (MapOverlayStore store = new MapOverlayStore(appData.Paths))
            {
                store.Add(100, 200, 0, Color.Red, "Britain bank");
                store.Add(1, 2, 0, Color.FromArgb(128, 10, 20, 30), "a <b> & \"c\" 'd'");
                store.Add(5000, 3000, 1, Color.Blue, "Trammel");
                store.Add(0, 0, 2, Color.Black, "");
                store.Add(2560, 2048, 3, Color.White, "Luna é中");
                store.Add(700, 800, 4, Color.Lime, "Zento");
                store.Save();
            }

            await Assert.That(File.ReadAllBytes(file).SequenceEqual(legacy)).IsTrue();

            // Reading the old file and saving it again gives the same bytes.
            File.Delete(file);
            File.Copy(LegacyFixture, file);
            using (MapOverlayStore store = new MapOverlayStore(appData.Paths))
            {
                store.Load();
                await Assert.That(store.GetMarkers(0).Count).IsEqualTo(2);
                store.Save();
            }

            await Assert.That(File.ReadAllBytes(file).SequenceEqual(legacy)).IsTrue();
        }

        private static List<string> Describe(MapOverlayStore store, int mapId)
        {
            XmlDocument dom = new XmlDocument();
            return store.GetMarkers(mapId).Select(marker =>
            {
                XmlElement element = dom.CreateElement("Marker");
                marker.Save(element);
                return string.Join(",", element.GetAttribute("x"), element.GetAttribute("y"), element.GetAttribute("map"),
                    element.GetAttribute("color"), element.GetAttribute("text"));
            }).ToList();
        }
    }
}
