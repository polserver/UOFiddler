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
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Security;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Events;
using UoFiddler.Classes;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Forms;

namespace UoFiddler.Tests
{
    /// <summary>
    /// <see cref="TabNavigator"/>: a jump before the tabs are attached fails loudly; the session's
    /// <see cref="MainFormTabs"/> attaches every jump target; each session's navigator points at its own controls.
    /// </summary>
    [NotInParallel(TestAppData.StaticsKey)]
    public class TabNavigatorTests
    {
        private const string FirstProfile = "Options_first.xml";
        private const string SecondProfile = "Options_second.xml";

        /// <summary>
        /// The navigator's target fields and the <see cref="MainFormTabs"/> property each must hold.
        /// </summary>
        private static readonly (string Field, Func<MainFormTabs, object> Control)[] _targets =
        {
            ("_items", t => t.Items),
            ("_landTiles", t => t.LandTiles),
            ("_gumps", t => t.Gumps),
            ("_tileData", t => t.TileData),
            ("_radarColor", t => t.RadarColor),
            ("_textures", t => t.Textures),
            ("_animData", t => t.AnimData),
        };

        [Test]
        public async Task A_jump_before_the_tabs_are_attached_throws()
        {
            TabNavigator navigator = new TabNavigator();
            Action[] jumps =
            {
                () => navigator.ShowItem(1),
                () => navigator.ShowLandTile(1),
                () => navigator.ShowGump(1),
                () => navigator.HasGump(1),
                () => navigator.ShowTileData(1, false),
                () => navigator.ShowTileData(new[] { 1, 2 }, true),
                () => navigator.ShowRadarColor(1, false),
                () => navigator.ShowTexture(1),
                () => navigator.ShowAnimData(1),
            };

            await Assert.That(navigator.IsAttached).IsFalse();
            foreach (Action jump in jumps)
            {
                await Assert.That(jump).Throws<InvalidOperationException>();
            }
        }

        [Test]
        public async Task The_sessions_tabs_attach_every_target_and_each_session_has_its_own()
        {
            using TestAppData appData = new TestAppData();
            CollectingSink sink = new CollectingSink();
            Facts facts = RunOnSta(() => OpenTwoSessions(appData, sink));

            // Resolving a tab control alone attaches nothing; MainFormTabs attaches all targets, once.
            await Assert.That(facts.AttachedBeforeTabs).IsFalse();
            await Assert.That(facts.FirstAttached).IsTrue();
            await Assert.That(facts.FirstTargetsAreFirstTabs).IsTrue();
            await Assert.That(facts.SecondAttachThrew).IsTrue();

            // The second session's navigator is another instance, pointing at the second session's controls.
            await Assert.That(facts.SameNavigator).IsFalse();
            await Assert.That(facts.SecondAttached).IsTrue();
            await Assert.That(facts.SecondTargetsAreSecondTabs).IsTrue();
            await Assert.That(facts.SecondTargetsInFirstTabs).IsEqualTo(0);

            await Assert.That(sink.GetEvents().Where(e => e.Level >= LogEventLevel.Warning).Select(e => e.RenderMessage()).ToList()).IsEmpty();
        }

        private static Facts OpenTwoSessions(TestAppData appData, CollectingSink sink)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            Serilog.Core.Logger serilog = new LoggerConfiguration().MinimumLevel.Information().WriteTo.Sink(sink).CreateLogger();

            ServiceCollection services = new ServiceCollection();
            Startup.ConfigureServices(services, serilog, appData.Paths);
            using ServiceProvider provider = Startup.BuildServiceProvider(services);

            Directory.CreateDirectory(Path.Combine(appData.Paths.StartupPath, "plugins"));
            WriteProfile(appData, FirstProfile, appData.CreateDirectory("client-first"));
            WriteProfile(appData, SecondProfile, appData.CreateDirectory("client-second"));

            ProfileSessionHost host = new ProfileSessionHost(provider, provider.GetRequiredService<IProfileStore>(),
                provider.GetRequiredService<AppSettings>(), provider.GetRequiredService<ILogger<ProfileSessionHost>>());

            Facts facts = new Facts();
            try
            {
                host.Open(new ProfileChoice(FirstProfile, FirstProfile));
                TabNavigator first = host.Services.GetRequiredService<TabNavigator>();
                host.Services.GetRequiredService<UoFiddler.Controls.UserControls.ItemsControl>();
                facts.AttachedBeforeTabs = first.IsAttached;

                MainFormTabs firstTabs = host.Services.GetRequiredService<MainFormTabs>();
                facts.FirstAttached = first.IsAttached;
                facts.FirstTargetsAreFirstTabs = _targets.All(t => ReferenceEquals(Target(first, t.Field), t.Control(firstTabs)));
                try
                {
                    first.Attach(firstTabs.Items, firstTabs.LandTiles, firstTabs.Gumps, firstTabs.TileData, firstTabs.RadarColor,
                        firstTabs.Textures, firstTabs.AnimData);
                }
                catch (InvalidOperationException)
                {
                    facts.SecondAttachThrew = true;
                }

                HashSet<object> firstControls = new HashSet<object>(_targets.Select(t => t.Control(firstTabs)), ReferenceEqualityComparer.Instance);

                host.Switch(() => new ProfileChoice(SecondProfile, SecondProfile));
                TabNavigator second = host.Services.GetRequiredService<TabNavigator>();
                MainFormTabs secondTabs = host.Services.GetRequiredService<MainFormTabs>();
                facts.SameNavigator = ReferenceEquals(first, second);
                facts.SecondAttached = second.IsAttached;
                facts.SecondTargetsAreSecondTabs = _targets.All(t => ReferenceEquals(Target(second, t.Field), t.Control(secondTabs)));
                facts.SecondTargetsInFirstTabs = _targets.Count(t => firstControls.Contains(Target(second, t.Field)));
            }
            finally
            {
                host.Close();
            }

            return facts;
        }

        private static object Target(TabNavigator navigator, string field)
        {
            return typeof(TabNavigator).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(navigator)
                ?? throw new MissingFieldException(nameof(TabNavigator), field);
        }

        private static void WriteProfile(TestAppData appData, string profileName, string root)
        {
            StringBuilder xml = new StringBuilder();
            xml.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
            xml.AppendLine("<Options>");
            xml.AppendLine($"  <RootPath path=\"{SecurityElement.Escape(root)}\" />");
            xml.AppendLine("</Options>");
            File.WriteAllText(appData.AppDataFile(profileName), xml.ToString());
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

        private sealed class Facts
        {
            public bool AttachedBeforeTabs { get; set; }
            public bool FirstAttached { get; set; }
            public bool FirstTargetsAreFirstTabs { get; set; }
            public bool SecondAttachThrew { get; set; }
            public bool SameNavigator { get; set; }
            public bool SecondAttached { get; set; }
            public bool SecondTargetsAreSecondTabs { get; set; }
            public int SecondTargetsInFirstTabs { get; set; }
        }
    }
}
