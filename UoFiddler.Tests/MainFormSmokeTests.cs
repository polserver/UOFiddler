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
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Ultima;
using Ultima.Helpers;
using UoFiddler.Classes;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Controls.Plugin;
using UoFiddler.Controls.UserControls;
using UoFiddler.Forms;

namespace UoFiddler.Tests
{
    /// <summary>
    /// Opt-in UI smoke test: with <see cref="ClientVariable"/> set to a client install folder, builds the app's real
    /// container and session on that install (temp AppData, every plugin enabled), shows <see cref="MainForm"/>
    /// on the non-primary monitor and selects every tab page, plugin tabs and nested tab pages included, so each
    /// control's load and first paint run. Also undocks and re-docks one tab and hides and shows one tab through
    /// the View menu. Fails on any exception (UI thread, unhandled, unobserved task), any Warning+ log event, any
    /// modal dialog, a tab control that is not visible or does not fill its page, unsaved-change flags after
    /// browsing, or any change in the client folder. The window goes away whatever happens; a hung tab is reported
    /// by name. Screenshots and a report go to a folder under %TEMP%\UOFiddler.UiSmoke.
    /// </summary>
    [NotInParallel(TestAppData.StaticsKey)]
    [SkipWithoutUiClient]
    public class MainFormSmokeTests
    {
        public const string ClientVariable = "UOFIDDLER_UI_CLIENT";

        private const string ProfileName = "Options_uismoke.xml";

        private static readonly TimeSpan _stepTimeout = TimeSpan.FromSeconds(90);
        private static readonly TimeSpan _overallTimeout = TimeSpan.FromMinutes(6);

        /// <summary>
        /// Warning+ log messages that are legitimate for a given install, by exact rendered message. Empty: none
        /// have been found legitimate so far.
        /// </summary>
        private static readonly HashSet<string> _allowedWarnings = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// The menu items the solution's plugins add to the Plugins drop-down.
        /// </summary>
        private static readonly string[] _pluginMenuItems = { "PluginTest", "In-Game Preview Settings...", "Mass Import" };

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
        public async Task Main_form_shows_every_tab_on_a_real_client()
        {
            string clientDirectory = Path.GetFullPath(Environment.GetEnvironmentVariable(ClientVariable)!.Trim().Trim('"'));
            await Assert.That(Directory.Exists(clientDirectory)).IsTrue();

            string outputDirectory = Path.Combine(Path.GetTempPath(), "UOFiddler.UiSmoke",
                $"{new DirectoryInfo(clientDirectory).Name}-{DateTime.Now:yyyyMMdd-HHmmss}");
            Directory.CreateDirectory(outputDirectory);
            Console.WriteLine($"UI smoke output: {outputDirectory}");

            Dictionary<string, (long Length, DateTime Written)> before = SnapshotFolder(clientDirectory);

            using TestAppData appData = new TestAppData();
            AppPaths paths = new AppPaths(appData.Paths.AppDataPath, AppOutputDirectory);

            SmokeRun run = new SmokeRun(paths, clientDirectory, outputDirectory);
            Thread thread = new Thread(run.Execute)
            {
                IsBackground = true,
                Name = "UI smoke STA"
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();

            // Watchdog: dismisses modal dialogs (recording them) and gives up on a hung step.
            Stopwatch overall = Stopwatch.StartNew();
            string hung = null;
            while (!thread.Join(250))
            {
                run.DismissDialogs();

                (string step, TimeSpan elapsed) = run.CurrentStep;
                if (elapsed > _stepTimeout)
                {
                    hung = $"step '{step}' did not finish within {_stepTimeout.TotalSeconds:0} s";
                    break;
                }

                if (overall.Elapsed > _overallTimeout)
                {
                    hung = $"the run did not finish within {_overallTimeout.TotalMinutes:0} min (at step '{step}')";
                    break;
                }
            }

            if (hung != null)
            {
                // The thread is a background thread: its window dies with the test process.
                run.RequestClose();
                thread.Join(TimeSpan.FromSeconds(10));
            }

            Dictionary<string, (long Length, DateTime Written)> after = SnapshotFolder(clientDirectory);

            List<string> failures = new List<string>();
            if (hung != null)
            {
                failures.Add($"HUNG: {hung}");
            }

            failures.AddRange(run.Failures);
            failures.AddRange(run.Problems().Where(p => !_allowedWarnings.Contains(p.Message)).Select(p => $"LOG [{p.Step}] {p.Text}"));
            failures.AddRange(CompareSnapshots(before, after));

            string report = run.Report(failures);
            File.WriteAllText(Path.Combine(outputDirectory, "report.txt"), report);
            Console.WriteLine(report);

            if (failures.Count > 0)
            {
                Assert.Fail($"{failures.Count} UI smoke failure(s), report in {outputDirectory}:{Environment.NewLine}"
                    + string.Join(Environment.NewLine, failures));
            }
        }

        private static Dictionary<string, (long Length, DateTime Written)> SnapshotFolder(string directory)
        {
            Dictionary<string, (long, DateTime)> files = new Dictionary<string, (long, DateTime)>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                FileInfo info = new FileInfo(file);
                files[Path.GetRelativePath(directory, file)] = (info.Length, info.LastWriteTimeUtc);
            }

            return files;
        }

        private static IEnumerable<string> CompareSnapshots(Dictionary<string, (long Length, DateTime Written)> before,
            Dictionary<string, (long Length, DateTime Written)> after)
        {
            foreach (KeyValuePair<string, (long Length, DateTime Written)> file in before)
            {
                if (!after.TryGetValue(file.Key, out (long Length, DateTime Written) now))
                {
                    yield return $"CLIENT FOLDER: {file.Key} was deleted";
                }
                else if (now != file.Value)
                {
                    yield return $"CLIENT FOLDER: {file.Key} changed ({file.Value.Length} -> {now.Length} bytes, {file.Value.Written:O} -> {now.Written:O})";
                }
            }

            foreach (string file in after.Keys.Where(f => !before.ContainsKey(f)))
            {
                yield return $"CLIENT FOLDER: {file} was created";
            }
        }

        /// <summary>
        /// One tab page visited: what it holds, how long selecting it took and what went wrong.
        /// </summary>
        private sealed class TabRow
        {
            public string Name { get; set; }
            public string ControlType { get; set; }
            public long Milliseconds { get; set; }
            public bool Nested { get; set; }
            public string Layout { get; set; } = "";
            public List<string> Errors { get; } = new List<string>();
            public string Screenshot { get; set; }
        }

        private sealed record ErrorRecord(string Step, string Route, Exception Exception);

        private sealed record LogRecord(string Step, LogEvent Event);

        /// <summary>
        /// Everything the STA thread does, plus the watchdog's view of it.
        /// </summary>
        private sealed class SmokeRun : ILogEventSink
        {
            private const int WM_CLOSE = 0x0010;
            private const int WM_COMMAND = 0x0111;
            private const int IDNO = 7;

            private readonly AppPaths _paths;
            private readonly string _clientDirectory;
            private readonly string _outputDirectory;
            private readonly Lock _lock = new();
            private readonly List<ErrorRecord> _errors = new List<ErrorRecord>();
            private readonly List<LogRecord> _logs = new List<LogRecord>();
            private readonly List<string> _failures = new List<string>();
            private readonly List<TabRow> _rows = new List<TabRow>();
            private readonly List<string> _notes = new List<string>();
            private readonly HashSet<IntPtr> _dismissAttempts = new HashSet<IntPtr>();
            private string _step = "starting";
            private long _stepStarted = Stopwatch.GetTimestamp();
            private uint _nativeThreadId;
            private volatile bool _closeRequested;

            public SmokeRun(AppPaths paths, string clientDirectory, string outputDirectory)
            {
                _paths = paths;
                _clientDirectory = clientDirectory;
                _outputDirectory = outputDirectory;
            }

            public (string Step, TimeSpan Elapsed) CurrentStep
            {
                get
                {
                    lock (_lock)
                    {
                        return (_step, Stopwatch.GetElapsedTime(_stepStarted));
                    }
                }
            }

            public List<string> Failures
            {
                get
                {
                    lock (_lock)
                    {
                        List<string> failures = new List<string>();
                        foreach (TabRow row in _rows)
                        {
                            failures.AddRange(row.Errors.Select(e => $"TAB [{row.Name}] {e}"));
                        }

                        failures.AddRange(_errors.Select(e => $"EXCEPTION [{e.Step}] {e.Route}: {Describe(e.Exception)}"));
                        failures.AddRange(_failures);
                        return failures;
                    }
                }
            }

            public void Emit(LogEvent logEvent)
            {
                lock (_lock)
                {
                    _logs.Add(new LogRecord(_step, logEvent));
                }
            }

            public List<(string Step, string Message, string Text)> Problems()
            {
                lock (_lock)
                {
                    return _logs.Where(l => l.Event.Level >= LogEventLevel.Warning)
                        .Select(l => (l.Step, l.Event.RenderMessage(CultureInfo.InvariantCulture),
                            $"{l.Event.Level}: {l.Event.RenderMessage(CultureInfo.InvariantCulture)}"
                            + (l.Event.Exception == null ? "" : Environment.NewLine + "    " + Describe(l.Event.Exception))))
                        .ToList();
                }
            }

            public void RequestClose()
            {
                _closeRequested = true;
            }

            private void SetStep(string step)
            {
                lock (_lock)
                {
                    _step = step;
                    _stepStarted = Stopwatch.GetTimestamp();
                }
            }

            private void Fail(string message)
            {
                lock (_lock)
                {
                    _failures.Add($"[{_step}] {message}");
                }
            }

            private void RecordError(string route, Exception exception)
            {
                lock (_lock)
                {
                    _errors.Add(new ErrorRecord(_step, route, exception));
                }
            }

            private List<ErrorRecord> ErrorsSince(int count)
            {
                lock (_lock)
                {
                    return _errors.Skip(count).ToList();
                }
            }

            private int ErrorCount
            {
                get
                {
                    lock (_lock)
                    {
                        return _errors.Count;
                    }
                }
            }

            /// <summary>
            /// Runs on the STA thread.
            /// </summary>
            public void Execute()
            {
                _nativeThreadId = GetCurrentThreadId();
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

                try
                {
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException, true);
                }
                catch (InvalidOperationException ex)
                {
                    // Another test of this process created a window first; the default mode also raises ThreadException
                    // when a handler is attached.
                    _notes.Add($"SetUnhandledExceptionMode not applied: {ex.Message}");
                }

                ThreadExceptionEventHandler onThread = (_, e) => RecordError("Application.ThreadException", e.Exception);
                UnhandledExceptionEventHandler onUnhandled = (_, e) => RecordError("AppDomain.UnhandledException", e.ExceptionObject as Exception);
                EventHandler<UnobservedTaskExceptionEventArgs> onUnobserved = (_, e) =>
                {
                    RecordError("TaskScheduler.UnobservedTaskException", e.Exception);
                    e.SetObserved();
                };
                Application.ThreadException += onThread;
                AppDomain.CurrentDomain.UnhandledException += onUnhandled;
                TaskScheduler.UnobservedTaskException += onUnobserved;

                try
                {
                    try
                    {
                        Application.SetHighDpiMode(HighDpiMode.SystemAware);
                        Application.EnableVisualStyles();
                        Application.SetCompatibleTextRenderingDefault(false);
                    }
                    catch (InvalidOperationException ex)
                    {
                        _notes.Add($"App-wide WinForms defaults not applied: {ex.Message}");
                    }

                    RunSession();
                }
                catch (Exception ex)
                {
                    RecordError("run", ex);
                }
                finally
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();

                    Application.ThreadException -= onThread;
                    AppDomain.CurrentDomain.UnhandledException -= onUnhandled;
                    TaskScheduler.UnobservedTaskException -= onUnobserved;
                    SetStep("done");
                }
            }

            private void RunSession()
            {
                SetStep("container");
                Serilog.Core.Logger serilog = new LoggerConfiguration().MinimumLevel.Information().WriteTo.Sink(this).CreateLogger();
                ServiceCollection services = new ServiceCollection();
                Startup.ConfigureServices(services, serilog, _paths);
                using ServiceProvider provider = Startup.BuildServiceProvider(services);

                AppSettings appSettings = provider.GetRequiredService<AppSettings>();
                appSettings.Load();
                provider.GetRequiredService<AppDataBootstrapper>().Run();

                List<string> available = provider.GetRequiredService<PluginCatalog>().Plugins.Select(p => p.TypeName).ToList();
                WriteProfile(available);
                ProfileData data = provider.GetRequiredService<IProfileStore>().Load(ProfileName);
                data.Settings.ApplyThemeDefaults(appSettings.DarkMode);

                SetStep("session");
                IServiceScope scope = provider.CreateScope();
                MainForm form = null;
                UltimaClient client = null;
                try
                {
                    scope.ServiceProvider.GetRequiredService<ProfileSession>().Open(ProfileName, data);
                    client = scope.ServiceProvider.GetRequiredService<UltimaClient>();

                    SetStep("MainForm constructor");
                    form = scope.ServiceProvider.GetRequiredService<MainForm>();
                    form.Text = "UOFiddler UI smoke test";
                    AllowGlfwOffMainThread();

                    PluginManager plugins = scope.ServiceProvider.GetRequiredService<PluginManager>();
                    List<string> notLoaded = plugins.Available.Where(p => plugins.GetLoaded(p) == null).Select(p => p.TypeName).ToList();
                    if (notLoaded.Count > 0)
                    {
                        Fail($"plugins not loaded: {string.Join(", ", notLoaded)}");
                    }

                    SetStep("show");
                    PlaceOnSecondScreen(form);
                    form.Show();
                    Pump(1000);
                    if (!form.Visible)
                    {
                        Fail("the main form is not visible after Show()");
                    }

                    MainFormTabs tabs = scope.ServiceProvider.GetRequiredService<MainFormTabs>();
                    TabControl tabPanel = form.Controls.OfType<TabControl>().Single();
                    VisitTabs(form, tabPanel, tabs);

                    if (!_closeRequested)
                    {
                        UndockAndRedock(form, tabPanel, tabs.Items, where => CheckItemsFindKeys(tabs.Items, where));
                        ToggleView(form, tabPanel);
                        CheckTabKeys(form, tabPanel, tabs, scope.ServiceProvider.GetRequiredService<AppEvents>(),
                            scope.ServiceProvider.GetRequiredService<FileChangeTracker>());
                        CheckPluginMenu(form);
                        NavigatorJumps(scope.ServiceProvider.GetRequiredService<TabNavigator>(), tabPanel, tabs, client);
                    }

                    // With unsaved flags Reload Files would ask, and it clears them: the close step reports them instead.
                    if (!_closeRequested && !scope.ServiceProvider.GetRequiredService<FileChangeTracker>().AnyChanged)
                    {
                        ReloadFilesDeferred(form, tabPanel, tabs, scope.ServiceProvider.GetRequiredService<TabNavigator>(), client);
                    }

                    SetStep("close");
                    CheckNoStrayForms(form);
                    FileChangeTracker changes = scope.ServiceProvider.GetRequiredService<FileChangeTracker>();
                    if (changes.AnyChanged)
                    {
                        Fail($"unsaved-change flags set by browsing alone: {string.Join(", ", changes.ChangedKeys)}");

                        // Otherwise closing asks whether to quit.
                        changes.ClearChanged();
                    }

                    // MainForm's own close path (plugin unload); the app context's profile save is not run.
                    form.Close();
                    Pump(300);
                    if (!form.IsDisposed)
                    {
                        Fail("the main form was not disposed by Close()");
                    }
                }
                finally
                {
                    SetStep("dispose session");
                    if (form != null && !form.IsDisposed)
                    {
                        form.Dispose();
                    }

                    scope.Dispose();
                    Pump(100);
                }

                if (client != null)
                {
                    // A part created before the client was disposed is still returned, so the flag is read directly.
                    object disposed = typeof(UltimaClient).GetField("_disposed", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(client);
                    if (disposed is not true)
                    {
                        Fail($"the client was not disposed with the session (_disposed = {disposed ?? "not found"})");
                    }
                }

                CheckNoOpenClientFiles();
            }

            /// <summary>
            /// After the session is gone, every client file can be opened exclusively (read-only): nothing of the
            /// session still holds it.
            /// </summary>
            private void CheckNoOpenClientFiles()
            {
                SetStep("open client files");
                GC.Collect();
                GC.WaitForPendingFinalizers();

                List<string> open = new List<string>();
                foreach (string file in Directory.EnumerateFiles(_clientDirectory, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        using FileStream stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
                    }
                    catch (IOException)
                    {
                        open.Add(Path.GetRelativePath(_clientDirectory, file));
                    }
                    catch (UnauthorizedAccessException)
                    {
                        // Not readable at all: not a file the session could hold.
                    }
                }

                if (open.Count > 0)
                {
                    Fail($"client files still open after the session was disposed: {string.Join(", ", open)}");
                }
            }

            /// <summary>
            /// OpenTK's GLControl (Multi Editor, Map Preview) refuses to start GLFW off the process's main thread,
            /// which the app's UI thread is and this test's STA thread is not. The check is switched off for the
            /// test only, through OpenTK's own <c>GLFWProvider.CheckForMainThread</c> switch. Plugins build their GL
            /// tabs on first show, so OpenTK may load only later: the switch is then set as it loads.
            /// </summary>
            private void AllowGlfwOffMainThread()
            {
                Assembly openTk = AppDomain.CurrentDomain.GetAssemblies()
                    .FirstOrDefault(a => a.GetName().Name == "OpenTK.Windowing.Desktop");
                if (openTk == null)
                {
                    AppDomain.CurrentDomain.AssemblyLoad += OnAssemblyLoad;
                    return;
                }

                SetGlfwMainThreadCheck(openTk);
            }

            private void OnAssemblyLoad(object sender, AssemblyLoadEventArgs e)
            {
                if (e.LoadedAssembly.GetName().Name == "OpenTK.Windowing.Desktop")
                {
                    AppDomain.CurrentDomain.AssemblyLoad -= OnAssemblyLoad;
                    SetGlfwMainThreadCheck(e.LoadedAssembly);
                }
            }

            private void SetGlfwMainThreadCheck(Assembly openTk)
            {
                Type provider = openTk.GetType("OpenTK.Windowing.Desktop.GLFWProvider");
                PropertyInfo check = provider?.GetProperty("CheckForMainThread", BindingFlags.Public | BindingFlags.Static);
                if (check == null)
                {
                    _notes.Add("GLFWProvider.CheckForMainThread not found: GL tabs will fail off the main thread");
                    return;
                }

                check.SetValue(null, false);
                _notes.Add("GLFWProvider.CheckForMainThread set to false (test runs the UI off the process main thread)");
            }

            private void WriteProfile(IEnumerable<string> plugins)
            {
                // The bundled default profile, with this install as its root and every plugin found enabled.
                string xml = File.ReadAllText(Path.Combine(TestAppData.BundledDirectory, "Options_default.xml"));
                StringBuilder extra = new StringBuilder();
                foreach (string plugin in plugins)
                {
                    extra.AppendLine($"  <Plugin name=\"{SecurityElement.Escape(plugin)}\" />");
                }
                extra.AppendLine($"  <RootPath path=\"{SecurityElement.Escape(_clientDirectory)}\" />");
                xml = xml.Replace("</Options>", extra + "</Options>", StringComparison.Ordinal);
                File.WriteAllText(Path.Combine(_paths.AppDataPath, ProfileName), xml);
            }

            private static void PlaceOnSecondScreen(Form form)
            {
                Screen screen = Screen.AllScreens.FirstOrDefault(s => !s.Primary) ?? Screen.PrimaryScreen!;
                Rectangle area = screen.WorkingArea;
                form.StartPosition = FormStartPosition.Manual;
                form.WindowState = FormWindowState.Normal;
                form.Bounds = new Rectangle(area.Left + 20, area.Top + 20,
                    Math.Min(1400, area.Width - 40), Math.Min(950, area.Height - 40));
            }

            private void VisitTabs(MainForm form, TabControl tabPanel, MainFormTabs tabs)
            {
                Dictionary<int, Control> designerControls = new Dictionary<int, Control>
                {
                    { 1, tabs.Multis }, { 2, tabs.Animations }, { 3, tabs.Items }, { 4, tabs.LandTiles }, { 5, tabs.Textures },
                    { 6, tabs.Gumps }, { 7, tabs.Sounds }, { 8, tabs.Hues }, { 9, tabs.Fonts }, { 10, tabs.Cliloc },
                    { 11, tabs.Map }, { 12, tabs.Light }, { 13, tabs.Speech }, { 14, tabs.Skills }, { 15, tabs.AnimData },
                    { 16, tabs.MultiMap }, { 17, tabs.Dress }, { 18, tabs.TileData }, { 19, tabs.RadarColor },
                    { 20, tabs.SkillGroups }, { 21, tabs.Verdata }, { 22, tabs.TileGroups }
                };
                HashSet<Control> designerSet = new HashSet<Control>(designerControls.Values);

                List<TabPage> pages = tabPanel.TabPages.Cast<TabPage>().ToList();
                for (int index = 0; index < pages.Count && !_closeRequested; index++)
                {
                    TabPage page = pages[index];
                    Control content;
                    if (page.Tag is int tag && designerControls.TryGetValue(tag, out Control designer))
                    {
                        content = designer;
                    }
                    else if (page.Name == "StartTab")
                    {
                        content = null;
                    }
                    else
                    {
                        // Plugin tabs may build their content the first time they are shown.
                        if (page.Controls.Count == 0)
                        {
                            tabPanel.SelectedTab = page;
                            PumpUntil(() => page.Controls.Count > 0, 5000);
                        }

                        content = page.Controls.Count == 1 ? page.Controls[0] : null;
                    }

                    string name = $"{index:00} {page.Text}";
                    TabRow row = VisitPage(form, name, () => tabPanel.SelectedTab = page, page, content, nested: false,
                        designerTab: page.Tag is int t && t <= 22);

                    if (index == 0 || ReferenceEquals(content, tabs.Items))
                    {
                        row.Screenshot = SaveScreenshots(form, $"{index:00}-{page.Text}");
                    }

                    // The tab pages inside this one (inner tab controls), each selected once.
                    if (content != null)
                    {
                        foreach (TabControl inner in new[] { content }.Concat(Descendants(content)).OfType<TabControl>().ToList())
                        {
                            if (designerSet.Contains(inner))
                            {
                                continue;
                            }

                            foreach (TabPage innerPage in inner.TabPages.Cast<TabPage>().ToList())
                            {
                                if (_closeRequested)
                                {
                                    return;
                                }

                                // The inner pages holding this one, outermost first, are selected too.
                                List<TabPage> chain = new List<TabPage>();
                                for (Control c = innerPage; c != null && !ReferenceEquals(c, content); c = c.Parent)
                                {
                                    if (c is TabPage p && p.Parent is TabControl)
                                    {
                                        chain.Insert(0, p);
                                    }
                                }

                                string innerName = $"{index:00} {page.Text} / {string.Join(" / ", chain.Select(p => p.Text))}";
                                VisitPage(form, innerName, () =>
                                {
                                    tabPanel.SelectedTab = page;
                                    foreach (TabPage p in chain)
                                    {
                                        ((TabControl)p.Parent).SelectedTab = p;
                                    }
                                }, innerPage, null, nested: true, designerTab: false, () => HiddenContainer(innerPage, content));
                            }
                        }
                    }
                }
            }

            /// <summary>
            /// The control between <paramref name="page"/> and <paramref name="content"/>, other than a tab page,
            /// that is hidden by itself (not just because a parent is), e.g. a panel shown only once something is
            /// selected; null when there is none.
            /// </summary>
            private static Control HiddenContainer(TabPage page, Control content)
            {
                for (Control c = page.Parent; c != null && !ReferenceEquals(c, content); c = c.Parent)
                {
                    if (c is not TabPage && !c.Visible && (c.Parent == null || c.Parent.Visible))
                    {
                        return c;
                    }
                }

                return null;
            }

            private TabRow VisitPage(MainForm form, string name, Action select, TabPage page, Control content, bool nested,
                bool designerTab, Func<Control> hiddenBy = null)
            {
                TabRow row = new TabRow
                {
                    Name = name,
                    Nested = nested,
                    ControlType = content?.GetType().Name ?? (nested ? "(inner page)" : "(start page)")
                };
                lock (_lock)
                {
                    _rows.Add(row);
                }

                SetStep(name);
                int errorsBefore = ErrorCount;
                Stopwatch watch = Stopwatch.StartNew();
                try
                {
                    select();
                    Pump(nested ? 250 : 600);
                    PumpUntil(() => (page.Visible && (content == null || (content.IsHandleCreated && content.Visible)))
                        || hiddenBy?.Invoke() != null, 5000);
                }
                catch (Exception ex)
                {
                    RecordError("select", ex);
                }

                row.Milliseconds = watch.ElapsedMilliseconds;

                try
                {
                    Control hidden = hiddenBy?.Invoke();
                    if (hidden != null)
                    {
                        row.Layout = $"not checked: inside hidden {hidden.GetType().Name} '{hidden.Name}'";
                    }
                    else
                    {
                        CheckLayout(row, page, content, designerTab);
                    }
                }
                catch (Exception ex)
                {
                    row.Errors.Add($"layout check threw {Describe(ex)}");
                }

                List<ErrorRecord> errors = ErrorsSince(errorsBefore);
                if (errors.Count > 0 || row.Errors.Count > 0)
                {
                    row.Screenshot = SaveScreenshots(form, "error-" + name);
                }

                return row;
            }

            private static void CheckLayout(TabRow row, TabPage page, Control content, bool designerTab)
            {
                if (!page.Visible || page.ClientSize.Width <= 0 || page.ClientSize.Height <= 0)
                {
                    row.Errors.Add($"page not shown (visible {page.Visible}, client {page.ClientSize})");
                }

                if (content == null)
                {
                    row.Layout = $"page {page.ClientSize.Width}x{page.ClientSize.Height}";
                    if (!row.Nested && page.Name != "StartTab")
                    {
                        row.Errors.Add($"page holds {page.Controls.Count} controls, expected one");
                    }

                    return;
                }

                Rectangle display = page.DisplayRectangle;
                bool fills = content.Bounds == display;
                row.Layout = $"{(fills ? "fills" : "DOES NOT FILL")} {content.Bounds.Width}x{content.Bounds.Height}@{content.Left},{content.Top}"
                    + $" in {display.Width}x{display.Height}@{display.Left},{display.Top}";

                if (!ReferenceEquals(content.Parent, page))
                {
                    row.Errors.Add($"control is in {content.Parent?.GetType().Name ?? "nothing"}, not its tab page");
                }

                if (!content.Visible || content.ClientSize.Width <= 0 || content.ClientSize.Height <= 0)
                {
                    row.Errors.Add($"control not shown (visible {content.Visible}, client {content.ClientSize})");
                }

                if (designerTab && content.Dock != DockStyle.Fill)
                {
                    row.Errors.Add($"control docked {content.Dock}");
                }

                // MainForm docks the designer tabs; a plugin lays out its own page (the example plugin's control
                // never filled it), so there it is only reported.
                if (!fills && designerTab)
                {
                    row.Errors.Add($"control does not fill its page: {row.Layout}");
                }

                // Anything else in the page covers or is covered by the tab control.
                List<string> others = page.Controls.Cast<Control>().Where(c => !ReferenceEquals(c, content) && c.Visible)
                    .Select(c => c.GetType().Name).ToList();
                if (others.Count > 0)
                {
                    row.Errors.Add($"page also holds {string.Join(", ", others)}");
                }
            }

            private void UndockAndRedock(MainForm form, TabControl tabPanel, Control items, Action<string> whileUndocked = null)
            {
                SetStep("undock Items");
                TabPage itemsPage = (TabPage)items.Parent;
                int index = tabPanel.TabPages.IndexOf(itemsPage);
                int errorsBefore = ErrorCount;
                try
                {
                    tabPanel.SelectedTab = itemsPage;
                    Pump(200);

                    ToolStripItem undock = tabPanel.ContextMenuStrip?.Items.Find("unDockToolStripMenuItem", true).SingleOrDefault();
                    if (undock == null)
                    {
                        Fail("no UnDock item in the tab panel's context menu");
                        return;
                    }

                    undock.PerformClick();
                    Pump(300);

                    UnDockedForm undocked = Application.OpenForms.OfType<UnDockedForm>().SingleOrDefault();
                    if (undocked == null)
                    {
                        Fail("UnDock opened no UnDockedForm");
                        return;
                    }

                    Rectangle area = Screen.FromControl(form).WorkingArea;
                    undocked.Location = new Point(area.Left + 60, area.Top + 60);
                    PumpUntil(() => items.Visible, 3000);

                    if (!ReferenceEquals(items.Parent, undocked) || !items.Visible || items.ClientSize.IsEmpty)
                    {
                        Fail($"undocked Items control: parent {items.Parent?.GetType().Name}, visible {items.Visible}, client {items.ClientSize}");
                    }

                    if (tabPanel.TabPages.Contains(itemsPage))
                    {
                        Fail("the Items page stayed in the tab panel while undocked");
                    }

                    whileUndocked?.Invoke("undocked");

                    SetStep("redock Items");
                    undocked.Close();
                    Pump(300);
                    PumpUntil(() => items.Visible, 3000);

                    if (!undocked.IsDisposed)
                    {
                        Fail("the undocked form was not disposed by Close()");
                    }

                    if (tabPanel.TabPages.IndexOf(itemsPage) != index)
                    {
                        Fail($"the Items page came back at index {tabPanel.TabPages.IndexOf(itemsPage)}, was {index}");
                    }

                    if (!ReferenceEquals(tabPanel.SelectedTab, itemsPage))
                    {
                        Fail("the re-docked Items page is not selected");
                    }

                    if (!ReferenceEquals(items.Parent, itemsPage) || !items.Visible || items.Bounds != itemsPage.DisplayRectangle)
                    {
                        Fail($"re-docked Items control: parent {items.Parent?.GetType().Name}, visible {items.Visible}, bounds {items.Bounds} in {itemsPage.DisplayRectangle}");
                    }

                    _notes.Add($"Undocked and re-docked Items (page index {index})");
                }
                catch (Exception ex)
                {
                    RecordError("undock/redock", ex);
                }
                finally
                {
                    if (ErrorCount > errorsBefore)
                    {
                        SaveScreenshots(form, "error-undock");
                    }
                }
            }

            /// <summary>
            /// Sends <paramref name="keyData"/> to <paramref name="focused"/> the way a key press reaches it: through
            /// <c>ProcessCmdKey</c>, which walks up the parent chain (tab control, then <see cref="MainForm"/> and its
            /// menu shortcuts). <c>PreProcessMessage</c> would read Ctrl and Shift from the real keyboard state, which a
            /// test cannot set, so the key data is passed explicitly with a <c>WM_KEYDOWN</c> message.
            /// </summary>
            private static bool SendKey(Control focused, Keys keyData)
            {
                const int WM_KEYDOWN = 0x0100;
                Message msg = Message.Create(focused.Handle, WM_KEYDOWN, (IntPtr)(int)(keyData & Keys.KeyCode), IntPtr.Zero);
                MethodInfo method = typeof(Control).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!;
                object[] arguments = { msg, keyData };
                return (bool)method.Invoke(focused, arguments)!;
            }

            private static T Find<T>(Control root, string name) where T : Control
            {
                return new[] { root }.Concat(Descendants(root)).OfType<T>().FirstOrDefault(c => c.Name == name);
            }

            private static ToolStripTextBox FindStripTextBox(Control root, string name)
            {
                return new[] { root }.Concat(Descendants(root)).OfType<ToolStrip>()
                    .SelectMany(strip => strip.Items.Find(name, true)).OfType<ToolStripTextBox>().FirstOrDefault();
            }

            /// <summary>
            /// The Items tab with its tile view focused: Ctrl+F puts focus in the Name box, Ctrl+G in the Index box.
            /// </summary>
            private void CheckItemsFindKeys(ItemsControl items, string where)
            {
                string step = $"keys: Items Ctrl+F / Ctrl+G ({where})";
                SetStep(step);
                try
                {
                    Control tileView = Find<Control>(items, "ItemsTileView");
                    ToolStripTextBox nameBox = FindStripTextBox(items, "searchByNameToolStripTextBox");
                    ToolStripTextBox indexBox = FindStripTextBox(items, "searchByIdToolStripTextBox");
                    if (tileView == null || nameBox == null || indexBox == null)
                    {
                        Fail($"{step}: tile view, Name box or Index box not found");
                        return;
                    }

                    foreach ((Keys key, ToolStripTextBox box, string label) in new[]
                    {
                        (Keys.Control | Keys.F, nameBox, "Name"), (Keys.Control | Keys.G, indexBox, "Index")
                    })
                    {
                        tileView.Focus();
                        Pump(100);
                        if (!tileView.Focused)
                        {
                            Fail($"{step}: the tile view could not be focused");
                            return;
                        }

                        bool handled = SendKey(tileView, key);
                        Pump(100);
                        if (!handled || !box.TextBox.Focused)
                        {
                            Fail($"{step}: {key} handled {handled}, {label} box focused {box.TextBox.Focused}");
                        }
                    }

                    _notes.Add($"{step}: done");
                }
                catch (Exception ex)
                {
                    RecordError(step, ex);
                }
            }

            /// <summary>
            /// Key precedence: Delete in a text box of the Items tab changes nothing; with the Multi Editor canvas
            /// focused, Ctrl+2 does not switch the tab; Ctrl+R reloads nothing (Reload Files has no key).
            /// </summary>
            private void CheckTabKeys(MainForm form, TabControl tabPanel, MainFormTabs tabs, AppEvents events, FileChangeTracker changes)
            {
                tabPanel.SelectedTab = (TabPage)tabs.Items.Parent;
                Pump(300);
                CheckItemsFindKeys(tabs.Items, "docked");
                CheckDeleteInTextBox(tabs.Items, changes);
                CheckCtrlRInItems(tabs.Items, events);
                CheckCtrlSInItemsWithoutChanges(tabs.Items, changes);
                CheckMultiEditorKeys(tabPanel, events);
            }

            /// <summary>
            /// Ctrl+S on the Items tab with nothing changed: the tab handles the key, says so on its status line and
            /// writes nothing (no confirmation box, the client folder unchanged).
            /// </summary>
            private void CheckCtrlSInItemsWithoutChanges(ItemsControl items, FileChangeTracker changes)
            {
                const string step = "keys: Items Ctrl+S without changes";
                SetStep(step);
                try
                {
                    if (changes.IsChanged(FileChangeTracker.Art))
                    {
                        _notes.Add($"{step}: skipped, the art is marked changed");
                        return;
                    }

                    Control tileView = Find<Control>(items, "ItemsTileView");
                    ToolStripItem message = new[] { (Control)items }.Concat(Descendants(items)).OfType<StatusStrip>()
                        .SelectMany(strip => strip.Items.Find("MessageLabel", true)).FirstOrDefault();
                    if (tileView == null || message == null)
                    {
                        Fail($"{step}: tile view or message label not found");
                        return;
                    }

                    tileView.Focus();
                    Pump(100);
                    Dictionary<string, (long Length, DateTime Written)> before = SnapshotFolder(_clientDirectory);

                    bool handled = SendKey(tileView, Keys.Control | Keys.S);
                    Pump(300);

                    List<string> written = CompareSnapshots(before, SnapshotFolder(_clientDirectory)).ToList();
                    if (!handled || written.Count > 0 || message.Text != SaveButtonState.NoChangesMessage)
                    {
                        Fail($"{step}: handled {handled}, message '{message.Text}', client folder: {string.Join("; ", written)}");
                    }
                    else
                    {
                        _notes.Add($"{step}: handled, nothing written");
                    }
                }
                catch (Exception ex)
                {
                    RecordError(step, ex);
                }
            }

            private void CheckCtrlRInItems(ItemsControl items, AppEvents events)
            {
                SetStep("keys: Items Ctrl+R");
                try
                {
                    Control tileView = Find<Control>(items, "ItemsTileView");
                    tileView.Focus();
                    Pump(100);
                    int reloads = 0;
                    FilePathChangeHandler count = () => reloads++;
                    events.FilePathChanged += count;
                    try
                    {
                        SendKey(tileView, Keys.Control | Keys.R);
                        Pump(300);
                    }
                    finally
                    {
                        events.FilePathChanged -= count;
                    }

                    if (reloads != 0)
                    {
                        Fail($"keys: Ctrl+R on the Items tab reloaded the files ({reloads} notification(s))");
                    }
                }
                catch (Exception ex)
                {
                    RecordError("keys: Items Ctrl+R", ex);
                }
            }

            private void CheckDeleteInTextBox(ItemsControl items, FileChangeTracker changes)
            {
                SetStep("keys: Items Delete in the Name box");
                try
                {
                    ToolStripTextBox nameBox = FindStripTextBox(items, "searchByNameToolStripTextBox");
                    if (nameBox == null)
                    {
                        Fail("keys: Items Name box not found");
                        return;
                    }

                    int count = items.ItemList.Count;
                    int selected = items.SelectedGraphicId;
                    nameBox.Focus();
                    nameBox.Text = "sword";
                    Pump(100);
                    if (!nameBox.TextBox.Focused)
                    {
                        Fail("keys: the Items Name box could not be focused");
                        return;
                    }

                    // Typing moves the selection itself, after the search box's debounce: the baseline is taken after it.
                    Pump(1500);
                    selected = items.SelectedGraphicId;

                    bool handled = SendKey(nameBox.TextBox, Keys.Delete);
                    Pump(200);
                    if (handled)
                    {
                        Fail("keys: the Items tab handled Delete while the Name box had the focus (it must fall through to the box)");
                    }

                    if (items.ItemList.Count != count || items.SelectedGraphicId != selected || changes.AnyChanged)
                    {
                        Fail($"keys: Delete in the Items Name box changed items {count} -> {items.ItemList.Count}, selection {selected} -> {items.SelectedGraphicId}, "
                            + $"changed flags {string.Join(",", changes.ChangedKeys)}");
                    }
                    else
                    {
                        _notes.Add("keys: Delete in the Items Name box changed nothing");
                    }

                    nameBox.Text = string.Empty;
                }
                catch (Exception ex)
                {
                    RecordError("keys: Delete in text box", ex);
                }
            }

            private void CheckMultiEditorKeys(TabControl tabPanel, AppEvents events)
            {
                SetStep("keys: Multi Editor Ctrl+R and Ctrl+2");
                try
                {
                    TabPage page = tabPanel.TabPages.Cast<TabPage>().FirstOrDefault(p => p.Controls.Count == 1
                        && p.Controls[0].GetType().Name == "MultiEditorControl");
                    if (page == null)
                    {
                        Fail("keys: no Multi Editor tab");
                        return;
                    }

                    tabPanel.SelectedTab = page;
                    Pump(500);
                    Control canvas = Find<Control>(page.Controls[0], "_canvas");
                    if (canvas == null)
                    {
                        Fail("keys: Multi Editor canvas not found");
                        return;
                    }

                    canvas.Focus();
                    Pump(100);
                    if (!canvas.Focused)
                    {
                        Fail("keys: the Multi Editor canvas could not be focused");
                        return;
                    }

                    int reloads = 0;
                    FilePathChangeHandler count = () => reloads++;
                    events.FilePathChanged += count;
                    try
                    {
                        int index = tabPanel.SelectedIndex;
                        bool reload = SendKey(canvas, Keys.Control | Keys.R);
                        Pump(300);
                        bool switched = SendKey(canvas, Keys.Control | Keys.D2);
                        Pump(300);

                        if (reloads != 0)
                        {
                            Fail($"keys: Ctrl+R in the Multi Editor with no document reloaded the files ({reloads} notification(s), handled {reload})");
                        }

                        // With a document open (its own Ctrl+R needs a selection and a house style, so only the reload is checked).
                        MethodInfo open = page.Controls[0].GetType().GetMethod("OpenMulti", BindingFlags.Instance | BindingFlags.Public);
                        if (open == null)
                        {
                            Fail("keys: Multi Editor has no OpenMulti");
                        }
                        else
                        {
                            open.Invoke(page.Controls[0], new object[] { 0 });
                            Pump(800);
                            canvas.Focus();
                            Pump(100);
                            SendKey(canvas, Keys.Control | Keys.R);
                            Pump(300);
                            if (reloads != 0)
                            {
                                Fail($"keys: Ctrl+R in the Multi Editor with a document open reloaded the files ({reloads} notification(s))");
                            }
                            else
                            {
                                _notes.Add("keys: Ctrl+R in the Multi Editor reloads nothing, with and without a document");
                            }
                        }

                        if (tabPanel.SelectedIndex != index)
                        {
                            Fail($"keys: Ctrl+2 in the Multi Editor switched the tab (index {index} -> {tabPanel.SelectedIndex}, handled {switched})");
                        }
                        else
                        {
                            _notes.Add("keys: Ctrl+2 in the Multi Editor canvas left the tab alone");
                        }
                    }
                    finally
                    {
                        events.FilePathChanged -= count;
                    }
                }
                catch (Exception ex)
                {
                    RecordError("keys: Multi Editor", ex);
                }
            }

            private void ToggleView(MainForm form, TabControl tabPanel)
            {
                SetStep("toggle Textures view");
                try
                {
                    ToolStripDropDownItem view = FindToolStripItem(form, "toolStripDropDownButtonView") as ToolStripDropDownItem;
                    ToolStripMenuItem toggle = view?.DropDownItems.OfType<ToolStripMenuItem>().SingleOrDefault(i => i.Tag is 5);
                    if (toggle == null)
                    {
                        Fail("no View menu item with tag 5 (Textures)");
                        return;
                    }

                    TabPage page = tabPanel.TabPages.Cast<TabPage>().Single(p => p.Tag is 5);
                    int index = tabPanel.TabPages.IndexOf(page);

                    toggle.PerformClick();
                    Pump(200);
                    if (tabPanel.TabPages.Contains(page) || toggle.Checked)
                    {
                        Fail($"hiding Textures: page still shown {tabPanel.TabPages.Contains(page)}, item checked {toggle.Checked}");
                    }

                    toggle.PerformClick();
                    Pump(200);
                    if (tabPanel.TabPages.IndexOf(page) != index || !toggle.Checked)
                    {
                        Fail($"showing Textures: page index {tabPanel.TabPages.IndexOf(page)} (was {index}), item checked {toggle.Checked}");
                    }

                    tabPanel.SelectedTab = page;
                    Pump(300);
                    Control content = page.Controls.Count == 1 ? page.Controls[0] : null;
                    if (content == null || !content.Visible || content.Bounds != page.DisplayRectangle)
                    {
                        Fail($"Textures after hide/show: content {content?.GetType().Name}, visible {content?.Visible}, bounds {content?.Bounds} in {page.DisplayRectangle}");
                    }

                    _notes.Add($"Hid and showed Textures through the View menu (page index {index})");
                }
                catch (Exception ex)
                {
                    RecordError("toggle view", ex);
                }
            }

            private void CheckPluginMenu(MainForm form)
            {
                SetStep("plugin menu");
                ToolStripDropDownItem plugins = FindToolStripItem(form, "toolStripDropDownButtonPlugins") as ToolStripDropDownItem;
                if (plugins == null)
                {
                    Fail("no Plugins drop-down");
                    return;
                }

                List<string> texts = plugins.DropDownItems.Cast<ToolStripItem>().Select(i => i.Text).ToList();
                _notes.Add($"Plugins menu: {string.Join(" | ", texts)}");
                foreach (string expected in _pluginMenuItems.Where(e => !texts.Contains(e)))
                {
                    Fail($"the Plugins menu has no '{expected}' item");
                }
            }

            /// <summary>
            /// The session's cross-tab jumps, after every tab was visited: each brings its tab page to the front and
            /// selects the entry, as the context menus' "select in ... tab" items do.
            /// </summary>
            private void NavigatorJumps(TabNavigator navigator, TabControl tabPanel, MainFormTabs tabs, UltimaClient client)
            {
                if (!navigator.IsAttached)
                {
                    Fail("the session's tab navigator has no targets attached");
                    return;
                }

                IReadOnlyList<int> items = tabs.Items.ItemList;
                if (items.Count == 0)
                {
                    Fail("the Items tab lists no item to jump to");
                    return;
                }

                int item = items[items.Count / 2] == tabs.Items.SelectedGraphicId ? items[(items.Count / 2) + 1] : items[items.Count / 2];
                const int land = 3;

                Jump("navigate: item", tabPanel, 3, () => navigator.ShowItem(item),
                    () => tabs.Items.SelectedGraphicId == item, () => $"Items selection {tabs.Items.SelectedGraphicId}, expected {item}");

                Jump("navigate: land tile", tabPanel, 4, () => navigator.ShowLandTile(land),
                    () => tabs.LandTiles.SelectedGraphicId == land, () => $"Land Tiles selection {tabs.LandTiles.SelectedGraphicId}, expected {land}");

                int gump = Enumerable.Range(100, 60000).FirstOrDefault(id => navigator.HasGump(id) && id != Private<int>(tabs.Gumps, "SelectedGumpId"), -1);
                if (gump < 0)
                {
                    Fail("no gump id from 100 on to jump to");
                }
                else
                {
                    Jump("navigate: gump", tabPanel, 6, () => { navigator.ShowGump(gump); return true; },
                        () => Private<int>(tabs.Gumps, "SelectedGumpId") == gump, () => $"Gumps selection, expected {gump}");
                }

                Jump("navigate: tiledata item", tabPanel, 18, () => { navigator.ShowTileData(item, false); return true; },
                    () => Private<int>(tabs.TileData, "GetSelectedItemGraphic") == item, () => $"TileData item selection, expected {item}");

                Jump("navigate: tiledata land", tabPanel, 18, () => { navigator.ShowTileData(land, true); return true; },
                    () => Private<int>(tabs.TileData, "GetSelectedLandGraphic") == land, () => $"TileData land selection, expected {land}");

                Jump("navigate: radar colour item", tabPanel, 19, () => { navigator.ShowRadarColor(item, false); return true; },
                    () => Private<int>(tabs.RadarColor, "GetSelectedItemGraphic") == item, () => $"Radar Color item selection, expected {item}");

                Jump("navigate: radar colour land", tabPanel, 19, () => { navigator.ShowRadarColor(land, true); return true; },
                    () => Private<int>(tabs.RadarColor, "GetSelectedLandGraphic") == land, () => $"Radar Color land selection, expected {land}");

                int texture = client.TileData.LandTable[land].TextureId;
                Jump("navigate: texture", tabPanel, 5, () => navigator.ShowTexture(texture),
                    () => Private<int>(tabs.Textures, "SelectedTextureId") == texture, () => $"Textures selection, expected {texture}");
            }

            /// <summary>
            /// Reload Files with the Items tab in front: Items reloads at once, every other deferred tab holds its reload;
            /// a jump flushes its target's, and showing a tab runs its own.
            /// </summary>
            private void ReloadFilesDeferred(MainForm form, TabControl tabPanel, MainFormTabs tabs, TabNavigator navigator, UltimaClient client)
            {
                SetStep("reload files");
                (string Name, Control Control)[] deferred =
                {
                    ("Items", tabs.Items), ("Land Tiles", tabs.LandTiles), ("Textures", tabs.Textures), ("Gumps", tabs.Gumps),
                    ("Sounds", tabs.Sounds), ("Multis", tabs.Multis), ("Animations", tabs.Animations), ("Fonts", tabs.Fonts),
                    ("Cliloc", tabs.Cliloc), ("Map", tabs.Map)
                };

                int errorsBefore = ErrorCount;
                try
                {
                    ToolStripItem reload = FindToolStripItem(form, "reloadFilesMenuItem");
                    if (reload == null)
                    {
                        Fail("no Reload Files menu item");
                        return;
                    }

                    tabPanel.SelectedTab = (TabPage)tabs.Items.Parent;
                    Pump(200);

                    Stopwatch watch = Stopwatch.StartNew();
                    reload.PerformClick();
                    _notes.Add($"Reload Files with Items in front: {watch.ElapsedMilliseconds} ms");
                    Pump(200);

                    foreach ((string name, Control control) in deferred)
                    {
                        bool shown = ReferenceEquals(control, tabs.Items);
                        if (IsReloadPending(control) == shown)
                        {
                            Fail($"after Reload Files: {name} reload {(shown ? "held although shown" : "not held although hidden")}");
                        }
                    }

                    // Jumps flush their target first.
                    IReadOnlyList<int> items = tabs.Items.ItemList;
                    int item = items.Count > 2 ? items[(items.Count / 2) + 2] : -1;
                    if (item >= 0)
                    {
                        Jump("reload: navigate item", tabPanel, 3, () => navigator.ShowItem(item),
                            () => tabs.Items.SelectedGraphicId == item, () => $"Items selection {tabs.Items.SelectedGraphicId}, expected {item}");
                    }

                    const int land = 4;
                    Jump("reload: navigate land tile", tabPanel, 4, () => navigator.ShowLandTile(land),
                        () => tabs.LandTiles.SelectedGraphicId == land, () => $"Land Tiles selection {tabs.LandTiles.SelectedGraphicId}, expected {land}");

                    // Asks without showing the tab.
                    navigator.HasGump(0);
                    if (IsReloadPending(tabs.Gumps))
                    {
                        Fail("HasGump did not run the Gumps tab's held reload");
                    }

                    int texture = client.TileData.LandTable[land].TextureId;
                    Jump("reload: navigate texture", tabPanel, 5, () => navigator.ShowTexture(texture),
                        () => Private<int>(tabs.Textures, "SelectedTextureId") == texture, () => $"Textures selection, expected {texture}");

                    // Showing a tab runs its held reload.
                    foreach ((string name, Control control) in deferred)
                    {
                        if (!IsReloadPending(control))
                        {
                            continue;
                        }

                        SetStep($"reload: show {name}");
                        tabPanel.SelectedTab = (TabPage)control.Parent;
                        Pump(300);
                        if (IsReloadPending(control))
                        {
                            Fail($"after Reload Files: showing {name} did not run its held reload");
                        }
                    }

                    _notes.Add("Reload Files: hidden tabs held their reload until shown or jumped to");
                }
                catch (Exception ex)
                {
                    RecordError("reload files", ex);
                }
                finally
                {
                    if (ErrorCount > errorsBefore)
                    {
                        SaveScreenshots(form, "error-reload");
                    }
                }
            }

            private static bool IsReloadPending(Control control)
            {
                object reload = control.GetType().GetField("_reload", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(control)
                    ?? throw new MissingFieldException(control.GetType().Name, "_reload");
                return ((DeferredReload)reload).IsPending;
            }

            private void Jump(string step, TabControl tabPanel, int expectedTabTag, Func<bool> jump, Func<bool> selected, Func<string> selectionText)
            {
                SetStep(step);
                try
                {
                    if (!jump())
                    {
                        Fail($"{step}: the jump found no target");
                        return;
                    }

                    PumpUntil(() => tabPanel.SelectedTab?.Tag is int tag && tag == expectedTabTag && selected(), 3000);
                    Pump(100);
                    if (tabPanel.SelectedTab?.Tag is not int shown || shown != expectedTabTag)
                    {
                        Fail($"{step}: tab page {tabPanel.SelectedTab?.Text} in front, expected tag {expectedTabTag}");
                    }

                    if (!selected())
                    {
                        Fail($"{step}: {selectionText()}");
                    }
                    else
                    {
                        _notes.Add($"{step}: done");
                    }
                }
                catch (Exception ex)
                {
                    RecordError(step, ex);
                }
            }

            /// <summary>
            /// A non-public property or parameterless method of <paramref name="target"/>.
            /// </summary>
            private static T Private<T>(object target, string name)
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                PropertyInfo property = target.GetType().GetProperty(name, flags);
                object value = property != null
                    ? property.GetValue(target)
                    : target.GetType().GetMethod(name, flags, Type.EmptyTypes)?.Invoke(target, null)
                      ?? throw new MissingMemberException(target.GetType().Name, name);
                return (T)value;
            }

            private void CheckNoStrayForms(MainForm form)
            {
                List<string> stray = Application.OpenForms.Cast<Form>().Where(f => !ReferenceEquals(f, form))
                    .Select(f => $"{f.GetType().FullName} '{f.Text}'").ToList();
                if (stray.Count > 0)
                {
                    Fail($"forms left open besides the main form: {string.Join(", ", stray)}");
                }
            }

            private static ToolStripItem FindToolStripItem(Form form, string name)
            {
                return form.Controls.OfType<ToolStrip>().SelectMany(s => s.Items.Find(name, true)).FirstOrDefault();
            }

            private string SaveScreenshots(Form form, string name)
            {
                if (form.IsDisposed || form.Width <= 0 || form.Height <= 0)
                {
                    return null;
                }

                string safe = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c == ' ' ? '_' : c));
                string drawn = Path.Combine(_outputDirectory, safe + "-draw.png");
                string screen = Path.Combine(_outputDirectory, safe + "-screen.png");
                try
                {
                    using (Bitmap bitmap = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
                        bitmap.Save(drawn, ImageFormat.Png);
                    }

                    // What is on screen, so overlapping windows and native-only drawing (GL) show up too.
                    bool topMost = form.TopMost;
                    form.TopMost = true;
                    Pump(150);
                    using (Bitmap bitmap = new Bitmap(form.Width, form.Height))
                    {
                        using (Graphics graphics = Graphics.FromImage(bitmap))
                        {
                            graphics.CopyFromScreen(form.Location, Point.Empty, form.Size);
                        }

                        bitmap.Save(screen, ImageFormat.Png);
                    }

                    form.TopMost = topMost;
                }
                catch (Exception ex)
                {
                    _notes.Add($"screenshot {name} failed: {Describe(ex)}");
                }

                return drawn;
            }

            private void Pump(int milliseconds)
            {
                Stopwatch watch = Stopwatch.StartNew();
                do
                {
                    Application.DoEvents();
                    Thread.Sleep(10);
                }
                while (watch.ElapsedMilliseconds < milliseconds && !_closeRequested);
            }

            private void PumpUntil(Func<bool> condition, int timeoutMilliseconds)
            {
                Stopwatch watch = Stopwatch.StartNew();
                while (!condition() && watch.ElapsedMilliseconds < timeoutMilliseconds && !_closeRequested)
                {
                    Application.DoEvents();
                    Thread.Sleep(10);
                }
            }

            /// <summary>
            /// Called by the watchdog thread: records and closes any message box or other dialog the STA thread shows,
            /// so a modal dialog fails the step instead of hanging the run.
            /// </summary>
            public void DismissDialogs()
            {
                uint threadId = _nativeThreadId;
                if (threadId == 0)
                {
                    return;
                }

                List<IntPtr> dialogs = new List<IntPtr>();
                EnumThreadWindows(threadId, (hWnd, _) =>
                {
                    if (IsWindowVisible(hWnd) && ClassName(hWnd) == "#32770")
                    {
                        dialogs.Add(hWnd);
                    }

                    return true;
                }, IntPtr.Zero);

                foreach (IntPtr dialog in dialogs)
                {
                    bool first;
                    lock (_lock)
                    {
                        first = _dismissAttempts.Add(dialog);
                    }

                    if (first)
                    {
                        List<string> texts = new List<string>();
                        EnumChildWindows(dialog, (child, _) =>
                        {
                            if (ClassName(child) == "Static")
                            {
                                string text = WindowText(child);
                                if (!string.IsNullOrWhiteSpace(text))
                                {
                                    texts.Add(text.Trim());
                                }
                            }

                            return true;
                        }, IntPtr.Zero);

                        Fail($"modal dialog '{WindowText(dialog)}': {string.Join(" / ", texts).Replace(Environment.NewLine, " ", StringComparison.Ordinal)}");
                        PostMessage(dialog, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    }
                    else
                    {
                        // Yes/No boxes ignore WM_CLOSE: answer No, never Yes (which could save).
                        PostMessage(dialog, WM_COMMAND, new IntPtr(IDNO), IntPtr.Zero);
                    }
                }
            }

            public string Report(List<string> failures)
            {
                StringBuilder text = new StringBuilder();
                text.AppendLine($"UI smoke run on {_clientDirectory}");
                text.AppendLine($"Output: {_outputDirectory}");
                text.AppendLine();
                text.AppendLine($"{"Tab",-44} {"Control",-26} {"ms",6}  Result");
                lock (_lock)
                {
                    foreach (TabRow row in _rows)
                    {
                        List<string> errors = row.Errors
                            .Concat(_errors.Where(e => e.Step == row.Name).Select(e => $"{e.Route}: {e.Exception?.GetType().Name}: {e.Exception?.Message}"))
                            .ToList();
                        string result = errors.Count == 0 ? "OK" : "FAIL: " + string.Join("; ", errors);
                        text.AppendLine($"{Truncate(row.Name, 44),-44} {Truncate(row.ControlType, 26),-26} {row.Milliseconds,6}  {result}  [{row.Layout}]");
                    }

                    text.AppendLine();
                    foreach (string note in _notes)
                    {
                        text.AppendLine("Note: " + note);
                    }

                    text.AppendLine();
                    text.AppendLine($"Failures ({failures.Count}):");
                    foreach (string failure in failures)
                    {
                        text.AppendLine("- " + failure);
                    }

                    text.AppendLine();
                    text.AppendLine("Exceptions in full:");
                    foreach (ErrorRecord error in _errors)
                    {
                        text.AppendLine($"[{error.Step}] {error.Route}:");
                        text.AppendLine(error.Exception?.ToString());
                        text.AppendLine();
                    }

                    foreach (LogRecord log in _logs.Where(l => l.Event.Level >= LogEventLevel.Warning && l.Event.Exception != null))
                    {
                        text.AppendLine($"[{log.Step}] log {log.Event.Level}: {log.Event.RenderMessage(CultureInfo.InvariantCulture)}");
                        text.AppendLine(log.Event.Exception.ToString());
                        text.AppendLine();
                    }
                }

                return text.ToString();
            }

            private static string Truncate(string value, int length)
            {
                return value.Length <= length ? value : value.Substring(0, length - 1) + "~";
            }

            private static string Describe(Exception exception)
            {
                if (exception == null)
                {
                    return "(no exception object)";
                }

                string frames = string.Join(" <- ", (exception.StackTrace ?? "")
                    .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
                    .Take(4)
                    .Select(f => f.Trim()));
                string inner = exception.InnerException == null ? "" : $" [inner: {Describe(exception.InnerException)}]";
                return $"{exception.GetType().FullName}: {exception.Message} at {frames}{inner}";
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

            private static string ClassName(IntPtr hWnd)
            {
                StringBuilder name = new StringBuilder(256);
                GetClassName(hWnd, name, name.Capacity);
                return name.ToString();
            }

            private static string WindowText(IntPtr hWnd)
            {
                StringBuilder text = new StringBuilder(1024);
                GetWindowText(hWnd, text, text.Capacity);
                return text.ToString();
            }

            private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

            [DllImport("kernel32.dll")]
            private static extern uint GetCurrentThreadId();

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool EnumThreadWindows(uint threadId, EnumWindowsProc callback, IntPtr lParam);

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc callback, IntPtr lParam);

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool IsWindowVisible(IntPtr hWnd);

            [DllImport("user32.dll", CharSet = CharSet.Unicode)]
            private static extern int GetClassName(IntPtr hWnd, StringBuilder className, int maxCount);

            [DllImport("user32.dll", CharSet = CharSet.Unicode)]
            private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        }
    }

    /// <summary>
    /// Skips the UI smoke test unless <see cref="MainFormSmokeTests.ClientVariable"/> names a client folder.
    /// </summary>
    public sealed class SkipWithoutUiClientAttribute : SkipAttribute
    {
        public SkipWithoutUiClientAttribute()
            : base($"Set {MainFormSmokeTests.ClientVariable} to a client install folder to run the UI smoke test.")
        {
        }

        public override Task<bool> ShouldSkip(TestRegisteredContext context)
        {
            return Task.FromResult(string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(MainFormSmokeTests.ClientVariable)));
        }
    }
}
