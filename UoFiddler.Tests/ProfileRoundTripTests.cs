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
using System.Threading.Tasks;
using Ultima;
using UoFiddler.Classes;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Tests
{
    /// <summary>
    /// The profile XML written by <see cref="FiddlerOptions.SaveProfile"/> loads back through
    /// <see cref="FiddlerOptions.LoadProfile"/> to the same settings, for the bundled default profile and
    /// for a synthetic profile that sets everything the loader reads.
    /// </summary>
    [NotInParallel(TestAppData.StaticsKey)]
    public class ProfileRoundTripTests
    {
        private const string DefaultProfile = "Options_default.xml";
        private const string FullProfile = "Options_full.xml";

        /// <summary>
        /// Loads <paramref name="source"/> from the AppData folder into fresh statics and a fresh client,
        /// captures the result, and saves it again as <paramref name="target"/>.
        /// </summary>
        private static List<string> LoadAndSave(string source, string target)
        {
            ProfileState.Reset();
            using UltimaClient client = new UltimaClient(new ClientFiles());
            FiddlerOptions.LoadProfile(client, source);
            List<string> state = ProfileState.Capture(client);

            Options.ProfileName = target;
            FiddlerOptions.SaveProfile(client);
            return state;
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

        [After(Test)]
        public void ResetStatics()
        {
            ProfileState.Reset();
        }

        [Test]
        public async Task Default_profile_loads_the_values_it_lists()
        {
            using TestAppData appData = new TestAppData();
            CopyDefaultProfile(appData);

            ProfileState.Reset();
            using UltimaClient client = new UltimaClient(new ClientFiles());
            FiddlerOptions.LoadProfile(client, DefaultProfile);

            // No OutputPath element: the AppData folder is used.
            await Assert.That(Options.OutputPath).IsEqualTo(appData.Paths.AppDataPath);
            await Assert.That(Options.ArtItemSizeWidth).IsEqualTo(48);
            await Assert.That(Options.ArtItemClip).IsTrue();
            await Assert.That(client.Options.CacheData).IsTrue();
            await Assert.That(Options.SaveFormat).IsEqualTo(ClientFileSaveFormat.FollowSource);
            await Assert.That(client.Maps.Felucca.Width).IsEqualTo(6144);
            await Assert.That(client.Maps.UseDiff).IsTrue();
            await Assert.That(Options.MapCmd).IsEqualTo(".goforce");
            await Assert.That(Options.MapNames[5]).IsEqualTo("Ter Mur");
            await Assert.That(FiddlerOptions.ExternTools.Count).IsEqualTo(0);
            await Assert.That(Options.PluginsToLoad.Count).IsEqualTo(0);
        }

        [Test]
        public async Task Default_profile_survives_save_and_reload()
        {
            using TestAppData appData = new TestAppData();
            CopyDefaultProfile(appData);

            List<string> loaded = LoadAndSave(DefaultProfile, "Options_saved.xml");
            List<string> reloaded = LoadAndSave("Options_saved.xml", "Options_saved_again.xml");

            await AssertSameSettings(reloaded, loaded);
        }

        [Test]
        public async Task Default_profile_save_load_save_is_byte_identical()
        {
            using TestAppData appData = new TestAppData();
            CopyDefaultProfile(appData);

            LoadAndSave(DefaultProfile, "Options_saved.xml");
            LoadAndSave("Options_saved.xml", "Options_saved_again.xml");

            byte[] first = File.ReadAllBytes(appData.AppDataFile("Options_saved.xml"));
            byte[] second = File.ReadAllBytes(appData.AppDataFile("Options_saved_again.xml"));
            await Assert.That(Convert.ToHexString(second)).IsEqualTo(Convert.ToHexString(first));
        }

        [Test]
        public async Task Full_profile_loads_every_setting()
        {
            using TestAppData appData = new TestAppData();
            FullFixtureFolders folders = WriteFullProfile(appData);

            ProfileState.Reset();
            using UltimaClient client = new UltimaClient(new ClientFiles());
            FiddlerOptions.LoadProfile(client, FullProfile);

            await Assert.That(Options.OutputPath).IsEqualTo(folders.Output);
            await Assert.That(Options.ArtItemSizeWidth).IsEqualTo(64);
            await Assert.That(Options.ArtItemSizeHeight).IsEqualTo(80);
            await Assert.That(Options.ArtItemClip).IsFalse();
            await Assert.That(client.Options.CacheData).IsFalse();
            await Assert.That(Options.SaveFormat).IsEqualTo(ClientFileSaveFormat.Uop);
            await Assert.That(Options.TileFocusColor.ToArgb()).IsEqualTo(Color.FromArgb(0x12, 0x34, 0x56).ToArgb());
            await Assert.That(Options.TileSelectionColor.ToArgb()).IsEqualTo(Color.Orange.ToArgb());
            await Assert.That(Options.RemoveTileBorder).IsTrue();
            await Assert.That(Options.PreviewBackgroundColor.ToArgb()).IsEqualTo(Color.FromArgb(0x0A, 0x0B, 0x0C).ToArgb());
            await Assert.That(Options.HueEditorPreviewPreset).IsEqualTo("Custom");
            await Assert.That(Options.HueEditorPreviewItemId).IsEqualTo(4660);
            await Assert.That(Options.HueEditorPreviewGumpId).IsEqualTo(50);
            await Assert.That(Options.HueEditorPreviewBodyId).IsEqualTo(987);
            await Assert.That(Options.HueEditorPreviewFacing).IsEqualTo(5);
            await Assert.That(client.Maps.Felucca.Width).IsEqualTo(7168);
            await Assert.That(client.Maps.Trammel.Width).IsEqualTo(7168);
            await Assert.That(client.Maps.UseDiff).IsTrue();
            await Assert.That(Options.PolSoundIdOffset).IsTrue();
            await Assert.That(FiddlerOptions.UpdateCheckOnStart).IsTrue();
            await Assert.That(Options.MapCmd).IsEqualTo("[go");
            await Assert.That(Options.MapArgs).IsEqualTo("{4} {1},{2},{3} \"{5}\" & done");
            await Assert.That(string.Join("|", Options.MapNames)).IsEqualTo("Facet Zero|Facet One|Facet Two|Facet Three|Facet Four|Facet Fünf");

            await Assert.That(FiddlerOptions.ExternTools.Count).IsEqualTo(2);
            ExternTool toolA = FiddlerOptions.ExternTools[0];
            await Assert.That(toolA.Name).IsEqualTo("Tool A");
            await Assert.That(toolA.FileName).IsEqualTo(@"C:\Tools\a.exe");
            await Assert.That(string.Join("|", toolA.ArgsName)).IsEqualTo("First arg|Second arg");
            await Assert.That(string.Join("|", toolA.Args)).IsEqualTo("--alpha|--beta \"x y\"");
            await Assert.That(FiddlerOptions.ExternTools[1].FileName).IsEqualTo(@"D:\Other Tools\b.exe");
            await Assert.That(FiddlerOptions.ExternTools[1].Args.Count).IsEqualTo(0);

            await Assert.That(string.Join("|", Options.PluginsToLoad)).IsEqualTo("UoFiddler.Plugin.Compare.dll|UoFiddler.Plugin.SendItem.dll");
            await Assert.That(Options.PluginSettings.Count).IsEqualTo(3);
            await Assert.That(Options.PluginSettings["Sample.Alpha"]).IsEqualTo("1;2;3");
            await Assert.That(Options.PluginSettings["Sample.Empty"]).IsEqualTo(string.Empty);
            await Assert.That(Options.PluginSettings["Sample.Zeta"]).IsEqualTo("last");

            await Assert.That(client.Files.RootDirectory).IsEqualTo(folders.Root);
            await Assert.That(client.Files.Paths["art.mul"]).IsEqualTo("art.mul");
            await Assert.That(client.Files.Paths["artidx.mul"]).IsEqualTo(Path.Combine(folders.Root, "custom", "artidx.mul"));
            await Assert.That(client.Files.Paths["hues.mul"]).IsEqualTo(string.Empty);

            await Assert.That(Options.ChangedViewState[2]).IsFalse();
            await Assert.That(Options.ChangedViewState[9]).IsFalse();
            await Assert.That(Options.ChangedViewState[22]).IsFalse();
            await Assert.That(Options.ChangedViewState[3]).IsTrue();

            await Assert.That(FiddlerOptions.StoreFormState).IsTrue();
            await Assert.That(FiddlerOptions.MaximisedForm).IsTrue();
            await Assert.That(FiddlerOptions.FormPosition).IsEqualTo(new Point(120, 45));
            await Assert.That(FiddlerOptions.FormSize).IsEqualTo(new Size(1100, 700));
            await Assert.That(Options.TileDataDirectlySaveOnChange).IsTrue();
        }

        [Test]
        public async Task Full_profile_survives_save_and_reload()
        {
            using TestAppData appData = new TestAppData();
            WriteFullProfile(appData);

            List<string> loaded = LoadAndSave(FullProfile, "Options_saved.xml");
            List<string> reloaded = LoadAndSave("Options_saved.xml", "Options_saved_again.xml");

            await AssertSameSettings(reloaded, loaded);
        }

        [Test]
        public async Task Full_profile_save_load_save_is_byte_identical()
        {
            using TestAppData appData = new TestAppData();
            WriteFullProfile(appData);

            LoadAndSave(FullProfile, "Options_saved.xml");
            LoadAndSave("Options_saved.xml", "Options_saved_again.xml");

            byte[] first = File.ReadAllBytes(appData.AppDataFile("Options_saved.xml"));
            byte[] second = File.ReadAllBytes(appData.AppDataFile("Options_saved_again.xml"));
            await Assert.That(Convert.ToHexString(second)).IsEqualTo(Convert.ToHexString(first));
        }

        // Current behaviour, documented rather than endorsed: the loader appends to the plugin list
        // without clearing it, so a second load in the same process lists every plugin twice.
        [Test]
        public async Task Loading_twice_appends_the_plugin_list_again()
        {
            using TestAppData appData = new TestAppData();
            WriteFullProfile(appData);

            ProfileState.Reset();
            using UltimaClient client = new UltimaClient(new ClientFiles());
            FiddlerOptions.LoadProfile(client, FullProfile);
            FiddlerOptions.LoadProfile(client, FullProfile);

            await Assert.That(Options.PluginsToLoad.Count).IsEqualTo(4);
        }

        // Current behaviour: an output folder that no longer exists falls back to the AppData folder.
        [Test]
        public async Task Missing_output_folder_falls_back_to_app_data()
        {
            using TestAppData appData = new TestAppData();
            FullFixtureFolders folders = WriteFullProfile(appData);
            Directory.Delete(folders.Output);

            ProfileState.Reset();
            using UltimaClient client = new UltimaClient(new ClientFiles());
            FiddlerOptions.LoadProfile(client, FullProfile);

            await Assert.That(Options.OutputPath).IsEqualTo(appData.Paths.AppDataPath);
        }

        // Current behaviour: the window position is written with the current culture's negative sign but
        // read with the invariant one, so under a culture whose minus is not '-' a negative position
        // (a window on a monitor left of the primary) is lost on reload.
        [Test]
        public async Task Negative_window_position_is_lost_under_a_culture_with_another_minus_sign()
        {
            using TestAppData appData = new TestAppData();
            WriteFullProfile(appData);

            CultureInfo previous = CultureInfo.CurrentCulture;
            CultureInfo unicodeMinus = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            unicodeMinus.NumberFormat.NegativeSign = "\u2212";
            try
            {
                CultureInfo.CurrentCulture = unicodeMinus;

                ProfileState.Reset();
                using (UltimaClient client = new UltimaClient(new ClientFiles()))
                {
                    FiddlerOptions.LoadProfile(client, FullProfile);
                    FiddlerOptions.FormPosition = new Point(-1500, 40);
                    Options.ProfileName = "Options_saved.xml";
                    FiddlerOptions.SaveProfile(client);
                }

                ProfileState.Reset();
                using (UltimaClient client = new UltimaClient(new ClientFiles()))
                {
                    FiddlerOptions.LoadProfile(client, "Options_saved.xml");
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }

            await Assert.That(File.ReadAllText(appData.AppDataFile("Options_saved.xml"))).Contains("PositionX=\"\u22121500\"");
            await Assert.That(FiddlerOptions.FormPosition).IsEqualTo(new Point(0, 40));
        }

        private sealed record FullFixtureFolders(string Output, string Root);
    }
}
