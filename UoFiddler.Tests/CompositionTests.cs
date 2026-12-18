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
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Events;
using Ultima;
using Ultima.Windows;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Plugin;
using UoFiddler.Forms;

namespace UoFiddler.Tests
{
    /// <summary>
    /// The app's real container (<see cref="Startup.ConfigureServices"/>) opens a profile session on an empty
    /// client folder and builds <see cref="MainForm"/> without showing it: every tab control exists once, docked
    /// in its tab page and holding the session's client; every plugin of the build output loads and adds its
    /// tabs; disposing the session disposes the client. A second session in the same process starts from fresh
    /// settings, change flags and client.
    /// </summary>
    [NotInParallel(TestAppData.StaticsKey)]
    public class CompositionTests
    {
        /// <summary>
        /// The plugin types the solution builds into the app's plugins folder.
        /// </summary>
        private static readonly string[] _solutionPlugins =
        {
            "UoFiddler.Plugin.Compare.ComparePluginBase",
            "UoFiddler.Plugin.ExamplePlugin.ExamplePluginBase",
            "UoFiddler.Plugin.MapPreview.MapPreviewPluginBase",
            "UoFiddler.Plugin.MassImport.MassImportPluginBase",
            "UoFiddler.Plugin.MultiEditor.MultiEditorPluginBase",
            "UoFiddler.Plugin.SendItem.SendItemPluginBase",
            "UoFiddler.Plugin.UopPacker.UopPacker"
        };

        /// <summary>
        /// The tab pages plugins add, by text.
        /// </summary>
        private static readonly string[] _pluginTabs = { "Compare", "PluginTest", "Multi Editor", "UOP Packer" };

        [Test]
        public async Task Session_builds_main_form_with_every_tab_and_plugin()
        {
            using TestAppData appData = new TestAppData();
            AppPaths paths = new AppPaths(appData.Paths.AppDataPath, TestSession.AppOutputDirectory);
            string clientDirectory = appData.CreateDirectory("client");

            CollectingSink sink = new CollectingSink();
            SessionFacts facts = TestSession.RunOnSta(() => BuildSession(paths, clientDirectory, sink));

            // Every tab control once, in the tab page with its tag, reading the session's client.
            await Assert.That(facts.TabErrors).IsEmpty();
            await Assert.That(facts.TabCount).IsEqualTo(22);

            // The client was built from the profile.
            await Assert.That(facts.ClientRoot).IsEqualTo(clientDirectory);

            // Every plugin of the build output loaded and added its tabs.
            foreach (string plugin in _solutionPlugins)
            {
                await Assert.That(facts.AvailablePlugins).Contains(plugin);
            }
            await Assert.That(facts.LoadedPlugins).IsEquivalentTo(facts.AvailablePlugins);
            foreach (string tab in _pluginTabs)
            {
                await Assert.That(facts.TabTexts).Contains(tab);
            }

            // Plugins made only to show their details are not initialized.
            await Assert.That(facts.PreviewNames.Count).IsEqualTo(facts.AvailablePlugins.Count);
            await Assert.That(facts.ExampleInitializedCount).IsEqualTo(1);

            // Disposing the session disposes the form, the plugins and the client.
            await Assert.That(facts.FormDisposed).IsTrue();
            await Assert.That(facts.ClientDisposed).IsTrue();

            // A file change on the session's change tracker marks the tab as unsaved.
            await Assert.That(facts.RadarColorChanged).IsTrue();
            await Assert.That(facts.RadarColorTabText).StartsWith("* ");
            await Assert.That(facts.ArtTabText).StartsWith("* ");

            await Assert.That(Problems(sink)).IsEmpty();
        }

        [Test]
        public async Task Second_session_starts_from_fresh_settings_and_client()
        {
            using TestAppData appData = new TestAppData();
            AppPaths paths = new AppPaths(appData.Paths.AppDataPath, TestSession.AppOutputDirectory);
            string clientDirectory = appData.CreateDirectory("client");

            CollectingSink sink = new CollectingSink();
            List<SessionSnapshot> sessions = TestSession.RunOnSta(() => BuildTwoSessions(paths, clientDirectory, sink));
            SessionSnapshot first = sessions[0];
            SessionSnapshot second = sessions[1];

            await Assert.That(ReferenceEquals(first.Settings, second.Settings)).IsFalse();
            await Assert.That(ReferenceEquals(first.Changes, second.Changes)).IsFalse();
            await Assert.That(ReferenceEquals(first.Client, second.Client)).IsFalse();

            // The first session's edits, never saved, do not reach the second one.
            await Assert.That(first.Settings.TabViewStates[5]).IsFalse();
            await Assert.That(second.Settings.TabViewStates.Values.All(shown => shown)).IsTrue();
            await Assert.That(second.Changes.AnyChanged).IsFalse();
            await Assert.That(second.Settings.PluginsToLoad).IsEquivalentTo(second.AvailablePlugins);
            await Assert.That(second.LoadedPlugins).IsEquivalentTo(second.AvailablePlugins);
            await Assert.That(second.Settings.PluginSettings.ContainsKey("First.Only")).IsFalse();
            await Assert.That(first.Settings.OutputPath).IsEqualTo("first");
            await Assert.That(second.Settings.OutputPath).IsNotEqualTo("first");

            await Assert.That(first.ClientDisposed).IsTrue();
            await Assert.That(second.ClientDisposed).IsTrue();
            await Assert.That(Problems(sink)).IsEmpty();
        }

        private static List<string> Problems(CollectingSink sink)
        {
            return sink.GetEvents()
                .Where(e => e.Level >= LogEventLevel.Warning)
                .Select(e => $"{e.Level}: {e.RenderMessage()} {e.Exception}")
                .ToList();
        }

        /// <summary>
        /// Opens two sessions on the same profile one after the other, changing the first one's settings and
        /// change flags without saving them.
        /// </summary>
        private static List<SessionSnapshot> BuildTwoSessions(AppPaths paths, string clientDirectory, CollectingSink sink)
        {
            using ServiceProvider provider = TestSession.CreateProvider(paths, clientDirectory, sink, out List<string> available);

            List<SessionSnapshot> sessions = new List<SessionSnapshot>();
            for (int i = 0; i < 2; i++)
            {
                SessionSnapshot snapshot = new SessionSnapshot { AvailablePlugins = available };
                using (IServiceScope scope = provider.CreateScope())
                {
                    TestSession.Open(provider, scope);

                    scope.ServiceProvider.GetRequiredService<MainForm>();
                    snapshot.Settings = scope.ServiceProvider.GetRequiredService<ProfileSettings>();
                    snapshot.Changes = scope.ServiceProvider.GetRequiredService<FileChangeTracker>();
                    snapshot.Client = scope.ServiceProvider.GetRequiredService<UltimaClient>();
                    PluginManager plugins = scope.ServiceProvider.GetRequiredService<PluginManager>();
                    snapshot.LoadedPlugins = plugins.Available.Where(p => plugins.GetLoaded(p) != null).Select(p => p.TypeName).ToList();

                    if (i == 0)
                    {
                        snapshot.Settings.TabViewStates[5] = false;
                        snapshot.Settings.PluginSettings["First.Only"] = "1";
                        snapshot.Changes.SetChanged(FileChangeTracker.Art, true);
                        snapshot.Settings.OutputPath = "first";
                    }
                }

                try
                {
                    _ = snapshot.Client.Speech;
                }
                catch (ObjectDisposedException)
                {
                    snapshot.ClientDisposed = true;
                }

                sessions.Add(snapshot);
            }

            return sessions;
        }

        private static SessionFacts BuildSession(AppPaths paths, string clientDirectory, CollectingSink sink)
        {
            // The profile enables every plugin found, as a user would in Manage Plugins.
            using ServiceProvider provider = TestSession.CreateProvider(paths, clientDirectory, sink, out List<string> available);

            SessionFacts facts = new SessionFacts { AvailablePlugins = available };

            IServiceScope scope = provider.CreateScope();
            UltimaClient client;
            MainForm form;
            try
            {
                TestSession.Open(provider, scope);

                form = scope.ServiceProvider.GetRequiredService<MainForm>();
                client = scope.ServiceProvider.GetRequiredService<UltimaClient>();
                facts.ClientRoot = client.Files.RootDirectory;

                CheckTabs(form, client, scope.ServiceProvider.GetRequiredService<IGameClientProcess>(),
                    scope.ServiceProvider.GetRequiredService<MainFormTabs>(), facts);

                PluginManager plugins = scope.ServiceProvider.GetRequiredService<PluginManager>();
                facts.LoadedPlugins = plugins.Available.Where(p => plugins.GetLoaded(p) != null).Select(p => p.TypeName).ToList();
                foreach (PluginDescriptor plugin in plugins.Available)
                {
                    facts.PreviewNames.Add(plugins.CreatePreview(plugin).Name);
                }

                facts.ExampleInitializedCount = sink.GetEvents().Count(e => e.MessageTemplate.Text == "{Plugin} initialized");

                FileChangeTracker changes = scope.ServiceProvider.GetRequiredService<FileChangeTracker>();
                changes.SetChanged(FileChangeTracker.RadarColor, true);
                changes.SetChanged(FileChangeTracker.Art, true);
                facts.RadarColorChanged = changes.IsChanged(FileChangeTracker.RadarColor);
                TabControl tabPanel = form.Controls.OfType<TabControl>().Single();
                facts.RadarColorTabText = tabPanel.TabPages.Cast<TabPage>().Single(page => page.Tag is 19).Text;
                facts.ArtTabText = tabPanel.TabPages.Cast<TabPage>().Single(page => page.Tag is 3).Text;
            }
            finally
            {
                scope.Dispose();
            }

            facts.FormDisposed = form.IsDisposed;
            try
            {
                _ = client.Speech;
            }
            catch (ObjectDisposedException)
            {
                facts.ClientDisposed = true;
            }

            return facts;
        }

        private static void CheckTabs(MainForm form, UltimaClient client, IGameClientProcess gameClient, MainFormTabs tabs,
            SessionFacts facts)
        {
            TabControl tabPanel = form.Controls.OfType<TabControl>().Single();
            facts.TabTexts = tabPanel.TabPages.Cast<TabPage>().Select(page => page.Text).ToList();

            (Control Control, int Tag)[] expected =
            {
                (tabs.Multis, 1), (tabs.Animations, 2), (tabs.Items, 3), (tabs.LandTiles, 4), (tabs.Textures, 5),
                (tabs.Gumps, 6), (tabs.Sounds, 7), (tabs.Hues, 8), (tabs.Fonts, 9), (tabs.Cliloc, 10), (tabs.Map, 11),
                (tabs.Light, 12), (tabs.Speech, 13), (tabs.Skills, 14), (tabs.AnimData, 15), (tabs.MultiMap, 16),
                (tabs.Dress, 17), (tabs.TileData, 18), (tabs.RadarColor, 19), (tabs.SkillGroups, 20), (tabs.Verdata, 21),
                (tabs.TileGroups, 22)
            };
            facts.TabCount = expected.Select(e => e.Control).Distinct().Count();

            List<Control> all = Descendants(form).ToList();
            foreach ((Control control, int tag) in expected)
            {
                string name = control.GetType().Name;
                int count = all.Count(c => c.GetType() == control.GetType());
                if (count != 1)
                {
                    facts.TabErrors.Add($"{name}: {count} in the form");
                }

                if (control.Parent is not TabPage page || page.Tag is not int pageTag || pageTag != tag
                    || !ReferenceEquals(page.Parent, tabPanel))
                {
                    facts.TabErrors.Add($"{name}: not docked in tab page {tag}");
                }

                if (control.Dock != DockStyle.Fill)
                {
                    facts.TabErrors.Add($"{name}: dock {control.Dock}");
                }

                object controlClient = control.GetType().GetProperty("Client")?.GetValue(control);
                if (!ReferenceEquals(controlClient, client))
                {
                    facts.TabErrors.Add($"{name}: another client");
                }
            }

            if (!ReferenceEquals(tabs.Map.GameClient, gameClient))
            {
                facts.TabErrors.Add("MapControl: no game client");
            }
        }

        private static IEnumerable<Control> Descendants(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                yield return child;
                foreach (Control descendant in Descendants(child))
                {
                    yield return descendant;
                }
            }
        }

        private sealed class SessionFacts
        {
            public List<string> AvailablePlugins { get; set; } = new List<string>();
            public List<string> LoadedPlugins { get; set; } = new List<string>();
            public List<string> PreviewNames { get; } = new List<string>();
            public List<string> TabTexts { get; set; } = new List<string>();
            public List<string> TabErrors { get; } = new List<string>();
            public int TabCount { get; set; }
            public int ExampleInitializedCount { get; set; }
            public string ClientRoot { get; set; }
            public bool FormDisposed { get; set; }
            public bool ClientDisposed { get; set; }
            public bool RadarColorChanged { get; set; }
            public string RadarColorTabText { get; set; }
            public string ArtTabText { get; set; }
        }

        private sealed class SessionSnapshot
        {
            public List<string> AvailablePlugins { get; set; } = new List<string>();
            public List<string> LoadedPlugins { get; set; } = new List<string>();
            public ProfileSettings Settings { get; set; }
            public FileChangeTracker Changes { get; set; }
            public UltimaClient Client { get; set; }
            public bool ClientDisposed { get; set; }
        }
    }
}
