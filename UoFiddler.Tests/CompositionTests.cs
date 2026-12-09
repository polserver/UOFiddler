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
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Security;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Serilog.Events;
using Ultima;
using UoFiddler.Classes;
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
        private const string ProfileName = "Options_composition.xml";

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

        /// <summary>
        /// The app's build output of the same configuration as this test assembly; its plugins folder is what the
        /// app loads.
        /// </summary>
        private static string AppOutputDirectory
        {
            get
            {
                DirectoryInfo testOutput = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
                string configuration = testOutput.Parent!.Name;
                DirectoryInfo repository = testOutput.Parent.Parent!.Parent!.Parent!;
                return Path.Combine(repository.FullName, "UoFiddler", "bin", configuration);
            }
        }

        [Test]
        public async Task Session_builds_main_form_with_every_tab_and_plugin()
        {
            using TestAppData appData = new TestAppData();
            AppPaths paths = new AppPaths(appData.Paths.AppDataPath, AppOutputDirectory);
            string clientDirectory = appData.CreateDirectory("client");

            CollectingSink sink = new CollectingSink();
            SessionFacts facts = RunOnSta(() => BuildSession(paths, clientDirectory, sink));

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

            // A file change, also one made through the Options bridge with the Radar Colors tab's old key, marks
            // the tab as unsaved.
            await Assert.That(facts.RadarColorChanged).IsTrue();
            await Assert.That(facts.RadarColorTabText).StartsWith("* ");
            await Assert.That(facts.ArtTabText).StartsWith("* ");

            await Assert.That(Problems(sink)).IsEmpty();
        }

        [Test]
        public async Task Second_session_starts_from_fresh_settings_and_client()
        {
            using TestAppData appData = new TestAppData();
            AppPaths paths = new AppPaths(appData.Paths.AppDataPath, AppOutputDirectory);
            string clientDirectory = appData.CreateDirectory("client");

            CollectingSink sink = new CollectingSink();
            List<SessionSnapshot> sessions = RunOnSta(() => BuildTwoSessions(paths, clientDirectory, sink));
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

            // While open, the Options bridge forwards to its session.
            await Assert.That(first.BridgeOutputPath).IsEqualTo("first");
            await Assert.That(second.BridgeOutputPath).IsEqualTo(second.Settings.OutputPath);

            await Assert.That(first.ClientDisposed).IsTrue();
            await Assert.That(second.ClientDisposed).IsTrue();
            await Assert.That(Problems(sink)).IsEmpty();
        }

        private static List<string> Problems(CollectingSink sink)
        {
            return sink.Events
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
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            Serilog.Core.Logger serilog = new LoggerConfiguration().MinimumLevel.Information().WriteTo.Sink(sink).CreateLogger();

            ServiceCollection services = new ServiceCollection();
            Startup.ConfigureServices(services, serilog, paths);
            using ServiceProvider provider = Startup.BuildServiceProvider(services);

            provider.GetRequiredService<AppDataBootstrapper>().Run();
            List<string> available = provider.GetRequiredService<PluginCatalog>().Plugins.Select(p => p.TypeName).ToList();
            WriteProfile(paths, clientDirectory, available);

            List<SessionSnapshot> sessions = new List<SessionSnapshot>();
            for (int i = 0; i < 2; i++)
            {
                SessionSnapshot snapshot = new SessionSnapshot { AvailablePlugins = available };
                using (IServiceScope scope = provider.CreateScope())
                {
                    ProfileData data = provider.GetRequiredService<IProfileStore>().Load(ProfileName);
                    scope.ServiceProvider.GetRequiredService<ProfileSession>().Open(ProfileName, data);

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
                        Options.OutputPath = "first";
                    }

                    snapshot.BridgeOutputPath = Options.OutputPath;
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
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            Serilog.Core.Logger serilog = new LoggerConfiguration().MinimumLevel.Information().WriteTo.Sink(sink).CreateLogger();

            ServiceCollection services = new ServiceCollection();
            Startup.ConfigureServices(services, serilog, paths);
            using ServiceProvider provider = Startup.BuildServiceProvider(services);

            // The profile enables every plugin found, as a user would in Manage Plugins.
            provider.GetRequiredService<AppDataBootstrapper>().Run();
            List<string> available = provider.GetRequiredService<PluginCatalog>().Plugins.Select(p => p.TypeName).ToList();
            WriteProfile(paths, clientDirectory, available);

            ProfileData data = provider.GetRequiredService<IProfileStore>().Load(ProfileName);

            SessionFacts facts = new SessionFacts { AvailablePlugins = available };

            IServiceScope scope = provider.CreateScope();
            UltimaClient client;
            MainForm form;
            try
            {
                scope.ServiceProvider.GetRequiredService<ProfileSession>().Open(ProfileName, data);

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

                facts.ExampleInitializedCount = sink.Events.Count(e => e.MessageTemplate.Text == "{Plugin} initialized");

                FileChangeTracker changes = scope.ServiceProvider.GetRequiredService<FileChangeTracker>();
                Options.ChangedUltimaClass["RadarCol"] = true;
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

        private static void WriteProfile(AppPaths paths, string clientDirectory, IEnumerable<string> plugins)
        {
            StringBuilder xml = new StringBuilder();
            xml.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
            xml.AppendLine("<Options>");
            foreach (string plugin in plugins)
            {
                xml.AppendLine($"  <Plugin name=\"{SecurityElement.Escape(plugin)}\" />");
            }
            xml.AppendLine($"  <RootPath path=\"{SecurityElement.Escape(clientDirectory)}\" />");
            xml.AppendLine("</Options>");
            File.WriteAllText(Path.Combine(paths.AppDataPath, ProfileName), xml.ToString());
        }

        /// <summary>
        /// Runs <paramref name="action"/> on a new STA thread, as WinForms needs, and rethrows what it threw.
        /// </summary>
        private static T RunOnSta<T>(Func<T> action)
        {
            T result = default;
            ExceptionDispatchInfo error = null;
            Thread thread = new Thread(() =>
            {
                try
                {
                    result = action();
                }
                catch (Exception ex)
                {
                    error = ExceptionDispatchInfo.Capture(ex);
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            error?.Throw();
            return result;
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
            public string BridgeOutputPath { get; set; }
            public bool ClientDisposed { get; set; }
        }
    }
}
