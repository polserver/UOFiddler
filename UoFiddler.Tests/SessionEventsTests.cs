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
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Events;
using UoFiddler.Classes;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Plugin;
using UoFiddler.Forms;

namespace UoFiddler.Tests
{
    /// <summary>
    /// Each profile session has its own <see cref="AppEvents"/> and <see cref="PluginMenus"/>: after a switch the
    /// new session's events reach only the new session's controls, the closed session's events hold none of them,
    /// and the static bridge the plugins still use forwards to the open session only. Short-lived subscribers
    /// detach when disposed.
    /// </summary>
    [NotInParallel(TestAppData.StaticsKey)]
    public class SessionEventsTests
    {
        private const string FirstProfile = "Options_first.xml";
        private const string SecondProfile = "Options_second.xml";

        [Test]
        public async Task Events_of_the_new_session_do_not_reach_the_closed_sessions_controls()
        {
            using TestAppData appData = new TestAppData();
            CollectingSink sink = new CollectingSink();
            SwitchFacts facts = RunOnSta(() => SwitchSessions(appData, sink));

            // The sessions' events are separate instances, and the tabs subscribed to their own session's.
            await Assert.That(facts.SameEvents).IsFalse();
            await Assert.That(facts.SameMenus).IsFalse();
            await Assert.That(facts.FirstSubscribedControls).IsGreaterThan(0);
            await Assert.That(facts.SecondSubscribedControls).IsGreaterThan(0);

            // Nothing of the first session is reachable from the second session's events, and the other way round.
            await Assert.That(facts.FirstControlsInSecondEvents).IsEqualTo(0);
            await Assert.That(facts.SecondControlsInFirstEvents).IsEqualTo(0);

            // Raising on the second session does not reach a handler attached in the first one.
            await Assert.That(facts.FirstProbeCallsAfterSwitch).IsEqualTo(0);

            // The static bridge forwards to the open session only, and to nothing once it closed.
            await Assert.That(facts.BridgeCallsFromSecond).IsEqualTo(1);
            await Assert.That(facts.BridgeProbeInFirst).IsFalse();
            await Assert.That(facts.BridgeMenuCallsFromSecond).IsEqualTo(1);
            await Assert.That(facts.BridgeCallsAfterClose).IsEqualTo(0);

            await Assert.That(Problems(sink)).IsEmpty();
        }

        [Test]
        public async Task An_undocked_tab_form_detaches_from_the_events_when_disposed()
        {
            AppEvents events = new AppEvents();
            (int WhileOpen, int AfterDispose, bool TopMostFollowed) result = RunOnSta(() =>
            {
                using TabControl tabs = new TabControl();
                TabPage page = new TabPage("Items");
                page.Controls.Add(new Panel());
                tabs.TabPages.Add(page);

                UnDockedForm form = new UnDockedForm(page, _ => { }, events);
                int whileOpen = events.SubscriberTargets.Count(target => ReferenceEquals(target, form));
                events.RaiseAlwaysOnTopChanged(true);
                bool topMost = form.TopMost;

                form.Dispose();
                int afterDispose = events.SubscriberTargets.Count(target => ReferenceEquals(target, form));
                return (whileOpen, afterDispose, topMost);
            });

            await Assert.That(result.WhileOpen).IsEqualTo(1);
            await Assert.That(result.TopMostFollowed).IsTrue();
            await Assert.That(result.AfterDispose).IsEqualTo(0);
            await Assert.That(events.SubscriberTargets).IsEmpty();
        }

        private static SwitchFacts SwitchSessions(TestAppData appData, CollectingSink sink)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            Serilog.Core.Logger serilog = new LoggerConfiguration().MinimumLevel.Information().WriteTo.Sink(sink).CreateLogger();

            ServiceCollection services = new ServiceCollection();
            Startup.ConfigureServices(services, serilog, appData.Paths);
            using ServiceProvider provider = Startup.BuildServiceProvider(services);

            // No plugins: the bridge is exercised by a probe instead.
            Directory.CreateDirectory(Path.Combine(appData.Paths.StartupPath, "plugins"));
            WriteProfile(appData, FirstProfile, appData.CreateDirectory("client-first"));
            WriteProfile(appData, SecondProfile, appData.CreateDirectory("client-second"));

            ProfileSessionHost host = new ProfileSessionHost(provider, provider.GetRequiredService<IProfileStore>(),
                provider.GetRequiredService<AppSettings>(), provider.GetRequiredService<ILogger<ProfileSessionHost>>());

            SwitchFacts facts = new SwitchFacts();

            host.Open(new ProfileChoice(FirstProfile, FirstProfile));
            AppEvents firstEvents = host.Services.GetRequiredService<AppEvents>();
            PluginMenus firstMenus = host.Services.GetRequiredService<PluginMenus>();
            HashSet<object> firstControls = Controls(host.Services.GetRequiredService<MainForm>());
            facts.FirstSubscribedControls = firstEvents.SubscriberTargets.Count(firstControls.Contains);

            int firstProbeCalls = 0;
            firstEvents.FilePathChanged += () => firstProbeCalls++;
            firstEvents.PreviewBackgroundColorChanged += () => firstProbeCalls++;

            host.Switch(() => new ProfileChoice(SecondProfile, SecondProfile));
            AppEvents secondEvents = host.Services.GetRequiredService<AppEvents>();
            PluginMenus secondMenus = host.Services.GetRequiredService<PluginMenus>();
            HashSet<object> secondControls = Controls(host.Services.GetRequiredService<MainForm>());

            facts.SameEvents = ReferenceEquals(firstEvents, secondEvents);
            facts.SameMenus = ReferenceEquals(firstMenus, secondMenus);
            facts.SecondSubscribedControls = secondEvents.SubscriberTargets.Count(secondControls.Contains);
            facts.FirstControlsInSecondEvents = secondEvents.SubscriberTargets.Count(firstControls.Contains);
            facts.SecondControlsInFirstEvents = firstEvents.SubscriberTargets.Count(secondControls.Contains);

            secondEvents.RaiseFilePathChanged();
            secondEvents.RaisePreviewBackgroundColorChanged();
            facts.FirstProbeCallsAfterSwitch = firstProbeCalls;

            // A plugin subscribing through the static bridge now.
            BridgeProbe probe = new BridgeProbe();
            ControlEvents.FilePathChangeEvent += probe.OnFilePathChanged;
            PluginEvents.ModifyItemsControlContextMenuEvent += probe.OnItemsContextMenu;
            facts.BridgeProbeInFirst = firstEvents.SubscriberTargets.Contains(probe) || firstMenus.SubscriberTargets.Contains(probe);

            secondEvents.RaiseFilePathChanged();
            using (ContextMenuStrip menu = new ContextMenuStrip())
            {
                secondMenus.RaiseModifyItemsContextMenu(menu);
            }
            facts.BridgeCallsFromSecond = probe.FilePathCalls;
            facts.BridgeMenuCallsFromSecond = probe.MenuCalls;

            int callsBeforeClose = probe.FilePathCalls + probe.MenuCalls;
            host.Close();
            ControlEvents.FireFilePathChangeEvent();
            PluginEvents.FireModifyItemShowContextMenuEvent(null);
            facts.BridgeCallsAfterClose = probe.FilePathCalls + probe.MenuCalls - callsBeforeClose;

            return facts;
        }

        /// <summary>
        /// The form, its controls and the tab controls docked in it.
        /// </summary>
        private static HashSet<object> Controls(Control form)
        {
            HashSet<object> controls = new HashSet<object>(ReferenceEqualityComparer.Instance) { form };
            Stack<Control> pending = new Stack<Control>();
            pending.Push(form);
            while (pending.Count > 0)
            {
                foreach (Control child in pending.Pop().Controls)
                {
                    controls.Add(child);
                    pending.Push(child);
                }
            }

            return controls;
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

        private static List<string> Problems(CollectingSink sink)
        {
            return sink.Events
                .Where(e => e.Level >= LogEventLevel.Warning)
                .Select(e => $"{e.Level}: {e.RenderMessage()} {e.Exception}")
                .ToList();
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

        /// <summary>
        /// A plugin's handlers, attached through the static bridge.
        /// </summary>
        private sealed class BridgeProbe
        {
            public int FilePathCalls { get; private set; }
            public int MenuCalls { get; private set; }

            public void OnFilePathChanged()
            {
                FilePathCalls++;
            }

            public void OnItemsContextMenu(ContextMenuStrip menu)
            {
                MenuCalls++;
            }
        }

        private sealed class SwitchFacts
        {
            public bool SameEvents { get; set; }
            public bool SameMenus { get; set; }
            public int FirstSubscribedControls { get; set; }
            public int SecondSubscribedControls { get; set; }
            public int FirstControlsInSecondEvents { get; set; }
            public int SecondControlsInFirstEvents { get; set; }
            public int FirstProbeCallsAfterSwitch { get; set; }
            public bool BridgeProbeInFirst { get; set; }
            public int BridgeCallsFromSecond { get; set; }
            public int BridgeMenuCallsFromSecond { get; set; }
            public int BridgeCallsAfterClose { get; set; }
        }
    }
}
