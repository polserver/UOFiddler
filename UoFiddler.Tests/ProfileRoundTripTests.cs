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
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml;
using Microsoft.Extensions.Logging.Abstractions;
using Ultima;
using UoFiddler.Classes;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;

namespace UoFiddler.Tests
{
    /// <summary>
    /// The profile XML written by <see cref="ProfileStore.Save"/> loads back through <see cref="ProfileStore.Load"/>
    /// to the same settings, for the bundled default profile and for a synthetic profile that sets everything the
    /// loader reads.
    /// </summary>
    public class ProfileRoundTripTests
    {
        private const string DefaultProfile = "Options_default.xml";
        private const string FullProfile = "Options_full.xml";

        private static ProfileStore CreateStore(TestAppData appData)
        {
            return new ProfileStore(appData.Paths, NullLogger<ProfileStore>.Instance);
        }

        /// <summary>
        /// Loads <paramref name="source"/> from the AppData folder with a fresh client, captures the result, and
        /// saves it again as <paramref name="target"/>.
        /// </summary>
        private static List<string> LoadAndSave(TestAppData appData, string source, string target)
        {
            ProfileStore store = CreateStore(appData);
            ProfileData data = store.Load(source);
            using UltimaClient client = OpenClient(appData, data);
            List<string> state = ProfileState.Capture(data.Settings, client);

            store.Save(target, data.Settings, client);
            return state;
        }

        /// <summary>
        /// Opens the client a loaded profile describes, as a session does. A profile without a root gets an empty
        /// "install" folder next to the AppData folder.
        /// </summary>
        private static UltimaClient OpenClient(TestAppData appData, ProfileData data)
        {
            string install = Path.Combine(appData.Root, "install");
            Directory.CreateDirectory(install);
            return FixedClientLocator.CreateClient(data.Client, install);
        }

        private static void CopyDefaultProfile(TestAppData appData)
        {
            File.Copy(Path.Combine(TestAppData.BundledDirectory, DefaultProfile), appData.AppDataFile(DefaultProfile));
        }

        /// <summary>
        /// Writes the full fixture into the AppData folder with its folders pointed into the temp folder.
        /// </summary>
        private static FullFixtureFolders WriteFullProfile(TestAppData appData)
        {
            FullFixtureFolders folders = new FullFixtureFolders(appData.CreateDirectory("output"), appData.CreateDirectory("client"));
            string xml = File.ReadAllText(Path.Combine(TestAppData.FixturesDirectory, FullProfile))
                .Replace("$OUTPUT$", folders.Output, StringComparison.Ordinal)
                .Replace("$ROOT$", folders.Root, StringComparison.Ordinal);
            File.WriteAllText(appData.AppDataFile(FullProfile), xml);
            return folders;
        }

        private static async Task AssertSameSettings(List<string> actual, List<string> expected)
        {
            Dictionary<string, string> actualByName = ByName(actual);
            Dictionary<string, string> expectedByName = ByName(expected);

            foreach (KeyValuePair<string, string> setting in expectedByName)
            {
                string actualLine = actualByName.TryGetValue(setting.Key, out string value) ? $"{setting.Key}={value}" : $"{setting.Key} missing";
                await Assert.That(actualLine).IsEqualTo($"{setting.Key}={setting.Value}");
            }

            foreach (string name in actualByName.Keys)
            {
                await Assert.That(expectedByName.ContainsKey(name) ? name : $"{name} unexpected").IsEqualTo(name);
            }
        }

        private static Dictionary<string, string> ByName(List<string> lines)
        {
            Dictionary<string, string> byName = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string line in lines)
            {
                int split = line.IndexOf('=', StringComparison.Ordinal);
                byName.Add(line[..split], line[(split + 1)..]);
            }
            return byName;
        }

        [Test]
        public async Task Default_profile_loads_the_values_it_lists()
        {
            using TestAppData appData = new TestAppData();
            CopyDefaultProfile(appData);

            ProfileData data = CreateStore(appData).Load(DefaultProfile);
            ProfileSettings settings = data.Settings;
            using UltimaClient client = OpenClient(appData, data);

            // No OutputPath element: the AppData folder is used.
            await Assert.That(settings.OutputPath).IsEqualTo(appData.Paths.AppDataPath);
            await Assert.That(settings.ArtItemSizeWidth).IsEqualTo(48);
            await Assert.That(settings.ArtItemClip).IsTrue();
            await Assert.That(client.Options.CacheData).IsTrue();
            await Assert.That(settings.SaveFormat).IsEqualTo(ClientFileSaveFormat.FollowSource);
            await Assert.That(client.Maps.Felucca.Width).IsEqualTo(6144);
            await Assert.That(client.Maps.UseDiff).IsTrue();
            await Assert.That(settings.MapCmd).IsEqualTo(".goforce");
            await Assert.That(settings.MapNames[5]).IsEqualTo("Ter Mur");
            await Assert.That(settings.ExternTools.Count).IsEqualTo(0);
            await Assert.That(settings.PluginsToLoad.Count).IsEqualTo(0);
        }

        [Test]
        public async Task Default_profile_survives_save_and_reload()
        {
            using TestAppData appData = new TestAppData();
            CopyDefaultProfile(appData);

            List<string> loaded = LoadAndSave(appData, DefaultProfile, "Options_saved.xml");
            List<string> reloaded = LoadAndSave(appData, "Options_saved.xml", "Options_saved_again.xml");

            await AssertSameSettings(reloaded, loaded);
        }

        [Test]
        public async Task Default_profile_save_load_save_is_byte_identical()
        {
            using TestAppData appData = new TestAppData();
            CopyDefaultProfile(appData);

            LoadAndSave(appData, DefaultProfile, "Options_saved.xml");
            LoadAndSave(appData, "Options_saved.xml", "Options_saved_again.xml");

            byte[] first = File.ReadAllBytes(appData.AppDataFile("Options_saved.xml"));
            byte[] second = File.ReadAllBytes(appData.AppDataFile("Options_saved_again.xml"));
            await Assert.That(Convert.ToHexString(second)).IsEqualTo(Convert.ToHexString(first));
        }

        [Test]
        public async Task Full_profile_loads_every_setting()
        {
            using TestAppData appData = new TestAppData();
            FullFixtureFolders folders = WriteFullProfile(appData);

            ProfileData data = CreateStore(appData).Load(FullProfile);
            ProfileSettings settings = data.Settings;
            using UltimaClient client = OpenClient(appData, data);

            await Assert.That(settings.OutputPath).IsEqualTo(folders.Output);
            await Assert.That(settings.ArtItemSizeWidth).IsEqualTo(64);
            await Assert.That(settings.ArtItemSizeHeight).IsEqualTo(80);
            await Assert.That(settings.ArtItemClip).IsFalse();
            await Assert.That(client.Options.CacheData).IsFalse();
            await Assert.That(settings.SaveFormat).IsEqualTo(ClientFileSaveFormat.Uop);
            await Assert.That(settings.TileFocusColor.ToArgb()).IsEqualTo(Color.FromArgb(0x12, 0x34, 0x56).ToArgb());
            await Assert.That(settings.TileSelectionColor.ToArgb()).IsEqualTo(Color.Orange.ToArgb());
            await Assert.That(settings.RemoveTileBorder).IsTrue();
            await Assert.That(settings.PreviewBackgroundColor.ToArgb()).IsEqualTo(Color.FromArgb(0x0A, 0x0B, 0x0C).ToArgb());
            await Assert.That(settings.HueEditorPreviewPreset).IsEqualTo("Custom");
            await Assert.That(settings.HueEditorPreviewItemId).IsEqualTo(4660);
            await Assert.That(settings.HueEditorPreviewGumpId).IsEqualTo(50);
            await Assert.That(settings.HueEditorPreviewBodyId).IsEqualTo(987);
            await Assert.That(settings.HueEditorPreviewFacing).IsEqualTo(5);
            await Assert.That(client.Maps.Felucca.Width).IsEqualTo(7168);
            await Assert.That(client.Maps.Trammel.Width).IsEqualTo(7168);
            await Assert.That(client.Maps.UseDiff).IsTrue();
            await Assert.That(settings.PolSoundIdOffset).IsTrue();
            await Assert.That(settings.UpdateCheckOnStart).IsTrue();
            await Assert.That(settings.MapCmd).IsEqualTo("[go");
            await Assert.That(settings.MapArgs).IsEqualTo("{4} {1},{2},{3} \"{5}\" & done");
            await Assert.That(string.Join("|", settings.MapNames)).IsEqualTo("Facet Zero|Facet One|Facet Two|Facet Three|Facet Four|Facet Fünf");

            await Assert.That(settings.ExternTools.Count).IsEqualTo(2);
            ExternTool toolA = settings.ExternTools[0];
            await Assert.That(toolA.Name).IsEqualTo("Tool A");
            await Assert.That(toolA.FileName).IsEqualTo(@"C:\Tools\a.exe");
            await Assert.That(string.Join("|", toolA.ArgsName)).IsEqualTo("First arg|Second arg");
            await Assert.That(string.Join("|", toolA.Args)).IsEqualTo("--alpha|--beta \"x y\"");
            await Assert.That(settings.ExternTools[1].FileName).IsEqualTo(@"D:\Other Tools\b.exe");
            await Assert.That(settings.ExternTools[1].Args.Count).IsEqualTo(0);

            await Assert.That(string.Join("|", settings.PluginsToLoad)).IsEqualTo("UoFiddler.Plugin.Compare.dll|UoFiddler.Plugin.SendItem.dll");
            await Assert.That(settings.PluginSettings.Count).IsEqualTo(3);
            await Assert.That(settings.PluginSettings["Sample.Alpha"]).IsEqualTo("1;2;3");
            await Assert.That(settings.PluginSettings["Sample.Empty"]).IsEqualTo(string.Empty);
            await Assert.That(settings.PluginSettings["Sample.Zeta"]).IsEqualTo("last");

            await Assert.That(client.Files.RootDirectory).IsEqualTo(folders.Root);
            await Assert.That(client.Files.Paths["art.mul"]).IsEqualTo("art.mul");
            await Assert.That(client.Files.Paths["artidx.mul"]).IsEqualTo(Path.Combine(folders.Root, "custom", "artidx.mul"));
            await Assert.That(client.Files.Paths["hues.mul"]).IsEqualTo(string.Empty);

            await Assert.That(settings.TabViewStates[2]).IsFalse();
            await Assert.That(settings.TabViewStates[9]).IsFalse();
            await Assert.That(settings.TabViewStates[22]).IsFalse();
            await Assert.That(settings.TabViewStates[3]).IsTrue();

            await Assert.That(settings.StoreFormState).IsTrue();
            await Assert.That(settings.MaximisedForm).IsTrue();
            await Assert.That(settings.FormPosition).IsEqualTo(new Point(120, 45));
            await Assert.That(settings.FormSize).IsEqualTo(new Size(1100, 700));
            await Assert.That(settings.TileDataDirectlySaveOnChange).IsTrue();
        }

        [Test]
        public async Task Full_profile_survives_save_and_reload()
        {
            using TestAppData appData = new TestAppData();
            WriteFullProfile(appData);

            List<string> loaded = LoadAndSave(appData, FullProfile, "Options_saved.xml");
            List<string> reloaded = LoadAndSave(appData, "Options_saved.xml", "Options_saved_again.xml");

            await AssertSameSettings(reloaded, loaded);
        }

        [Test]
        public async Task Full_profile_save_load_save_is_byte_identical()
        {
            using TestAppData appData = new TestAppData();
            WriteFullProfile(appData);

            LoadAndSave(appData, FullProfile, "Options_saved.xml");
            LoadAndSave(appData, "Options_saved.xml", "Options_saved_again.xml");

            byte[] first = File.ReadAllBytes(appData.AppDataFile("Options_saved.xml"));
            byte[] second = File.ReadAllBytes(appData.AppDataFile("Options_saved_again.xml"));
            await Assert.That(Convert.ToHexString(second)).IsEqualTo(Convert.ToHexString(first));
        }

        // Each load gives new settings, so a second load no longer appends the plugin list to the first one's.
        [Test]
        public async Task Loading_twice_gives_each_load_its_own_plugin_list()
        {
            using TestAppData appData = new TestAppData();
            WriteFullProfile(appData);
            ProfileStore store = CreateStore(appData);

            ProfileSettings first = store.Load(FullProfile).Settings;
            ProfileSettings second = store.Load(FullProfile).Settings;

            await Assert.That(ReferenceEquals(first, second)).IsFalse();
            await Assert.That(first.PluginsToLoad.Count).IsEqualTo(2);
            await Assert.That(second.PluginsToLoad.Count).IsEqualTo(2);
        }

        // Each load gives new settings, so tabs a previous profile hid are shown for a profile that hides none.
        [Test]
        public async Task A_later_load_does_not_keep_the_tabs_an_earlier_one_hid()
        {
            using TestAppData appData = new TestAppData();
            WriteFullProfile(appData);
            CopyDefaultProfile(appData);
            ProfileStore store = CreateStore(appData);

            ProfileSettings full = store.Load(FullProfile).Settings;
            ProfileSettings defaults = store.Load(DefaultProfile).Settings;

            await Assert.That(full.TabViewStates.Count(tab => !tab.Value)).IsEqualTo(3);
            await Assert.That(defaults.TabViewStates.Count).IsEqualTo(23);
            await Assert.That(defaults.TabViewStates.Values.All(shown => shown)).IsTrue();
        }

        // Current behaviour: an output folder that no longer exists falls back to the AppData folder.
        [Test]
        public async Task Missing_output_folder_falls_back_to_app_data()
        {
            using TestAppData appData = new TestAppData();
            FullFixtureFolders folders = WriteFullProfile(appData);
            Directory.Delete(folders.Output);

            ProfileSettings settings = CreateStore(appData).Load(FullProfile).Settings;

            await Assert.That(settings.OutputPath).IsEqualTo(appData.Paths.AppDataPath);
        }

        // The window position is written with the invariant culture, as it is read, so under a culture whose minus
        // is not '-' a negative position (a window on a monitor left of the primary) survives a reload.
        [Test]
        public async Task Negative_window_position_survives_a_culture_with_another_minus_sign()
        {
            using TestAppData appData = new TestAppData();
            WriteFullProfile(appData);
            ProfileStore store = CreateStore(appData);

            CultureInfo previous = CultureInfo.CurrentCulture;
            CultureInfo unicodeMinus = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            unicodeMinus.NumberFormat.NegativeSign = "\u2212";
            ProfileSettings reloaded;
            try
            {
                CultureInfo.CurrentCulture = unicodeMinus;

                ProfileData data = store.Load(FullProfile);
                using (UltimaClient client = OpenClient(appData, data))
                {
                    data.Settings.FormPosition = new Point(-1500, -40);
                    store.Save("Options_saved.xml", data.Settings, client);
                }

                reloaded = store.Load("Options_saved.xml").Settings;
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }

            await Assert.That(File.ReadAllText(appData.AppDataFile("Options_saved.xml"))).Contains("PositionX=\"-1500\" PositionY=\"-40\"");
            await Assert.That(reloaded.FormPosition).IsEqualTo(new Point(-1500, -40));
        }

        // The hue editor preview ids are written with the invariant culture too: "-1" (no id) stays "-1" under a
        // culture with another minus sign.
        [Test]
        public async Task Hue_editor_preview_ids_are_written_with_the_invariant_culture()
        {
            using TestAppData appData = new TestAppData();
            WriteFullProfile(appData);
            ProfileStore store = CreateStore(appData);

            ProfileSettings reloaded;
            using (new CurrentCultureScope(UnicodeMinusCulture()))
            {
                ProfileData data = store.Load(FullProfile);
                using (UltimaClient client = OpenClient(appData, data))
                {
                    data.Settings.HueEditorPreviewItemId = -1;
                    data.Settings.HueEditorPreviewGumpId = -25;
                    store.Save("Options_saved.xml", data.Settings, client);
                }

                reloaded = store.Load("Options_saved.xml").Settings;
            }

            await Assert.That(File.ReadAllText(appData.AppDataFile("Options_saved.xml"))).Contains("item=\"-1\" gump=\"-25\" body=\"987\" facing=\"5\"");
            await Assert.That(reloaded.HueEditorPreviewItemId).IsEqualTo(-1);
            await Assert.That(reloaded.HueEditorPreviewGumpId).IsEqualTo(-25);
            await Assert.That(reloaded.HueEditorPreviewBodyId).IsEqualTo(987);
            await Assert.That(reloaded.HueEditorPreviewFacing).IsEqualTo(5);
        }

        // Older versions wrote the ids with the current culture; such a file still loads under that culture.
        [Test]
        public async Task Hue_editor_preview_ids_written_with_the_current_culture_still_load()
        {
            using TestAppData appData = new TestAppData();
            File.WriteAllText(appData.AppDataFile("Options_old.xml"),
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<Options>\r\n" +
                "  <HueEditorPreview preset=\"Custom\" item=\"−1\" gump=\"−12\" body=\"400\" facing=\"2\" />\r\n" +
                "</Options>\r\n");

            ProfileSettings settings;
            using (new CurrentCultureScope(UnicodeMinusCulture()))
            {
                settings = CreateStore(appData).Load("Options_old.xml").Settings;
            }

            await Assert.That(settings.HueEditorPreviewPreset).IsEqualTo("Custom");
            await Assert.That(settings.HueEditorPreviewItemId).IsEqualTo(-1);
            await Assert.That(settings.HueEditorPreviewGumpId).IsEqualTo(-12);
            await Assert.That(settings.HueEditorPreviewBodyId).IsEqualTo(400);
            await Assert.That(settings.HueEditorPreviewFacing).IsEqualTo(2);
        }

        // Only a named colour can carry alpha in the app (Color.Transparent in the Options combo boxes). It is
        // written by name, so its alpha survives; every other colour there is opaque and written as #RRGGBB.
        [Test]
        public async Task Transparent_tile_colours_survive_save_and_reload()
        {
            using TestAppData appData = new TestAppData();
            WriteFullProfile(appData);
            ProfileStore store = CreateStore(appData);

            ProfileData data = store.Load(FullProfile);
            using (UltimaClient client = OpenClient(appData, data))
            {
                data.Settings.TileFocusColor = Color.Transparent;
                data.Settings.TileSelectionColor = Color.Transparent;
                store.Save("Options_saved.xml", data.Settings, client);
            }

            ProfileSettings reloaded = store.Load("Options_saved.xml").Settings;

            await Assert.That(reloaded.TileFocusColor.A).IsEqualTo((byte)0);
            await Assert.That(reloaded.TileFocusColor).IsEqualTo(Color.Transparent);
            await Assert.That(reloaded.TileSelectionColor).IsEqualTo(Color.Transparent);
            await Assert.That(reloaded.PreviewBackgroundColor.ToArgb()).IsEqualTo(Color.FromArgb(0x0A, 0x0B, 0x0C).ToArgb());
        }

        // The bundled profile describes PolSoundIdOffset as a saved profile does.
        [Test]
        public async Task Default_profile_comments_PolSoundIdOffset_as_a_saved_profile_does()
        {
            using TestAppData appData = new TestAppData();
            CopyDefaultProfile(appData);

            LoadAndSave(appData, DefaultProfile, "Options_saved.xml");

            string bundled = CommentBefore(appData.AppDataFile(DefaultProfile), "PolSoundIdOffset");
            await Assert.That(bundled).IsEqualTo(CommentBefore(appData.AppDataFile("Options_saved.xml"), "PolSoundIdOffset"));
            await Assert.That(bundled).Contains("Offset Sound Ids by 1");
        }

        private static string CommentBefore(string fileName, string element)
        {
            XmlDocument dom = new XmlDocument();
            dom.Load(fileName);
            XmlNode node = dom.DocumentElement!.SelectSingleNode(element)!.PreviousSibling;
            return node is XmlComment comment ? comment.Value : null;
        }

        private static CultureInfo UnicodeMinusCulture()
        {
            CultureInfo culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NegativeSign = "−";
            return culture;
        }

        [Test]
        public async Task Lists_the_profiles_of_the_app_data_folder()
        {
            using TestAppData appData = new TestAppData();
            CopyDefaultProfile(appData);
            WriteFullProfile(appData);
            File.WriteAllText(appData.AppDataFile("app_settings.xml"), "<AppSettings />");

            IReadOnlyList<string> profiles = CreateStore(appData).ListProfiles();

            await Assert.That(profiles.OrderBy(p => p, StringComparer.Ordinal).ToList()).IsEquivalentTo(new[] { DefaultProfile, FullProfile });
        }

        private sealed record FullFixtureFolders(string Output, string Root);

        /// <summary>
        /// Sets the current culture until disposed.
        /// </summary>
        private sealed class CurrentCultureScope : IDisposable
        {
            private readonly CultureInfo _previous = CultureInfo.CurrentCulture;

            public CurrentCultureScope(CultureInfo culture)
            {
                CultureInfo.CurrentCulture = culture;
            }

            public void Dispose()
            {
                CultureInfo.CurrentCulture = _previous;
            }
        }
    }
}
