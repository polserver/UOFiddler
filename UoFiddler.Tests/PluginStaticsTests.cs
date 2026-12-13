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
using System.Runtime.CompilerServices;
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
    /// Plugin assemblies stay loaded across profile sessions, so a static in a plugin outlives the session that
    /// filled it. After a session with every plugin is closed and the next one opened, nothing reachable from a
    /// static field of a plugin assembly (or <c>UoFiddler.Rendering</c>) may still be the first session's client,
    /// settings, form, plugins or a disposed control; and the plugins keep no mutable static besides a short
    /// reviewed list.
    /// </summary>
    [NotInParallel(TestAppData.StaticsKey)]
    public class PluginStaticsTests
    {
        private const string ProfileName = "Options_statics.xml";

        /// <summary>The objects visited from the statics at most, so a large framework graph cannot stall the test.</summary>
        private const int MaxVisited = 200_000;

        /// <summary>
        /// Static fields allowed to change after type initialization: process-wide and correct across sessions.
        /// </summary>
        private static readonly HashSet<string> _mutableAllowed = new HashSet<string>
        {
            // A folder migration guard keyed by the AppData path, run once per process.
            "UoFiddler.Plugin.MultiEditor.Storage.Blueprints._migratedFrom"
        };

        /// <summary>
        /// Read-only statics of a type that could hold changing contents, reviewed as never changed.
        /// </summary>
        private static readonly HashSet<string> _readOnlyAllowed = new HashSet<string>
        {
            // Lookup tables, filled by their initializer and only read.
            "UoFiddler.Plugin.MultiEditor.Model.GroupTransform._directions",
            "UoFiddler.Plugin.MultiEditor.Model.GroupTransform._doors",
            "UoFiddler.Plugin.MultiEditor.Styles.HouseStyles._kinds",

            // Constant tables of names with non-capturing lambdas or immutable records.
            "UoFiddler.Plugin.MultiEditor.Storage.MapExtract.Facets",
            "UoFiddler.Plugin.MultiEditor.UI.NewMultiDialog._sizes",
            "UoFiddler.Plugin.MultiEditor.UI.TileBrowserPanel._tileTypes"
        };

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
        public async Task No_plugin_static_keeps_a_closed_session_alive()
        {
            using TestAppData appData = new TestAppData();
            AppPaths paths = new AppPaths(appData.Paths.AppDataPath, AppOutputDirectory);
            string clientDirectory = appData.CreateDirectory("client");

            CollectingSink sink = new CollectingSink();
            SwitchFacts facts = RunOnSta(() => SwitchSessions(paths, clientDirectory, sink));

            // Both sessions loaded every plugin, so every plugin's statics had the chance to fill.
            await Assert.That(facts.AvailablePlugins.Count).IsGreaterThanOrEqualTo(7);
            await Assert.That(facts.FirstLoaded).IsEquivalentTo(facts.AvailablePlugins);
            await Assert.That(facts.SecondLoaded).IsEquivalentTo(facts.AvailablePlugins);
            await Assert.That(facts.FirstClientDisposed).IsTrue();
            await Assert.That(facts.ScannedAssemblies).Contains("UoFiddler.Rendering");
            await Assert.That(facts.StaticFieldCount).IsGreaterThan(0);

            // The walk saw the whole graph.
            await Assert.That(facts.Visited).IsLessThan(MaxVisited);
            await Assert.That(facts.Leaks).IsEmpty();
            await Assert.That(Problems(sink)).IsEmpty();
        }

        [Test]
        public async Task Plugins_keep_no_mutable_statics_outside_the_reviewed_list()
        {
            using TestAppData appData = new TestAppData();
            AppPaths paths = new AppPaths(appData.Paths.AppDataPath, AppOutputDirectory);

            CollectingSink sink = new CollectingSink();
            List<string> found = RunOnSta(() =>
            {
                using ServiceProvider provider = BuildProvider(paths, sink);
                return StaticFields(ScannedAssemblies(provider))
                    .Select(Describe)
                    .Where(problem => problem != null)
                    .ToList();
            });

            await Assert.That(found).IsEmpty();
        }

        private static ServiceProvider BuildProvider(AppPaths paths, CollectingSink sink)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            Serilog.Core.Logger serilog = new LoggerConfiguration().MinimumLevel.Information().WriteTo.Sink(sink).CreateLogger();

            ServiceCollection services = new ServiceCollection();
            Startup.ConfigureServices(services, serilog, paths);
            return Startup.BuildServiceProvider(services);
        }

        /// <summary>
        /// Opens a session with every plugin, closes it, opens the next one and walks the plugin statics.
        /// </summary>
        private static SwitchFacts SwitchSessions(AppPaths paths, string clientDirectory, CollectingSink sink)
        {
            using ServiceProvider provider = BuildProvider(paths, sink);

            provider.GetRequiredService<AppDataBootstrapper>().Run();
            List<string> available = provider.GetRequiredService<PluginCatalog>().Plugins.Select(p => p.TypeName).ToList();
            WriteProfile(paths, clientDirectory, available);

            SwitchFacts facts = new SwitchFacts { AvailablePlugins = available };

            // Session A: everything it owns is remembered by identity.
            HashSet<object> firstSession = new HashSet<object>(ReferenceEqualityComparer.Instance);
            UltimaClient firstClient;
            using (IServiceScope scope = provider.CreateScope())
            {
                OpenSession(provider, scope);
                IServiceProvider services = scope.ServiceProvider;

                firstSession.Add(services.GetRequiredService<MainForm>());
                firstClient = services.GetRequiredService<UltimaClient>();
                firstSession.Add(firstClient);
                firstSession.Add(services.GetRequiredService<ProfileSettings>());
                firstSession.Add(services.GetRequiredService<FileChangeTracker>());
                firstSession.Add(services.GetRequiredService<AppEvents>());
                firstSession.Add(services.GetRequiredService<ClientSessions>());
                firstSession.Add(services.GetRequiredService<PluginMenus>());
                firstSession.Add(services.GetRequiredService<IItemsSelection>());

                PluginManager plugins = services.GetRequiredService<PluginManager>();
                firstSession.Add(plugins);
                foreach (PluginDescriptor plugin in plugins.Available)
                {
                    PluginBase loaded = plugins.GetLoaded(plugin);
                    if (loaded != null)
                    {
                        firstSession.Add(loaded);
                        facts.FirstLoaded.Add(plugin.TypeName);
                    }
                }
            }

            try
            {
                _ = firstClient.Speech;
            }
            catch (ObjectDisposedException)
            {
                facts.FirstClientDisposed = true;
            }

            // Session B, open while the statics are walked.
            using (IServiceScope scope = provider.CreateScope())
            {
                OpenSession(provider, scope);
                scope.ServiceProvider.GetRequiredService<MainForm>();

                PluginManager plugins = scope.ServiceProvider.GetRequiredService<PluginManager>();
                facts.SecondLoaded = plugins.Available.Where(p => plugins.GetLoaded(p) != null).Select(p => p.TypeName).ToList();

                List<Assembly> assemblies = ScannedAssemblies(provider);
                facts.ScannedAssemblies = assemblies.Select(a => a.GetName().Name).ToList();

                List<FieldInfo> fields = StaticFields(assemblies).ToList();
                facts.StaticFieldCount = fields.Count;
                facts.Leaks = FindLeaks(fields, firstSession, out int visited);
                facts.Visited = visited;
            }

            return facts;
        }

        private static void OpenSession(ServiceProvider provider, IServiceScope scope)
        {
            ProfileData data = provider.GetRequiredService<IProfileStore>().Load(ProfileName);
            scope.ServiceProvider.GetRequiredService<ProfileSession>().Open(ProfileName, data);
        }

        /// <summary>
        /// The plugin assemblies the catalog loaded, and <c>UoFiddler.Rendering</c> from its subfolder.
        /// </summary>
        private static List<Assembly> ScannedAssemblies(ServiceProvider provider)
        {
            List<Assembly> assemblies = provider.GetRequiredService<PluginCatalog>().Plugins
                .Select(p => p.Type.Assembly)
                .Distinct()
                .ToList();

            string rendering = Path.Combine(AppOutputDirectory, "plugins", "UoFiddler.Rendering", "UoFiddler.Rendering.dll");
            assemblies.Add(System.Reflection.Assembly.LoadFrom(rendering));
            return assemblies.Distinct().ToList();
        }

        /// <summary>
        /// Every static field of the assemblies' own types, without constants and the compiler's lambda caches.
        /// </summary>
        private static IEnumerable<FieldInfo> StaticFields(IEnumerable<Assembly> assemblies)
        {
            foreach (Assembly assembly in assemblies)
            {
                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException ex)
                {
                    types = ex.Types.Where(t => t != null).ToArray();
                }

                foreach (Type type in types)
                {
                    if (type.ContainsGenericParameters || type.Name.Contains('<') || type.IsDefined(typeof(CompilerGeneratedAttribute), false))
                    {
                        continue;
                    }

                    foreach (FieldInfo field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        if (field.IsLiteral)
                        {
                            continue;
                        }

                        yield return field;
                    }
                }
            }
        }

        private static string FullName(FieldInfo field)
        {
            // An auto-property's backing field is reported under the property's name.
            string name = field.Name.StartsWith('<') && field.Name.Contains(">k__BackingField", StringComparison.Ordinal)
                ? field.Name[1..field.Name.IndexOf('>')]
                : field.Name;
            return $"{field.DeclaringType!.FullName}.{name}";
        }

        /// <summary>
        /// Why a static field is not allowed, or null when it is: a field written after type initialization must
        /// be on the reviewed list; a read-only one must hold an immutable value or be on the list too.
        /// </summary>
        private static string Describe(FieldInfo field)
        {
            string name = FullName(field);

            // The resource designer's lazily created manager and culture: generated, process-wide.
            if (field.DeclaringType!.Name == "Resources" && field.DeclaringType.Namespace?.EndsWith(".Properties", StringComparison.Ordinal) == true)
            {
                return null;
            }

            if (!field.IsInitOnly)
            {
                return _mutableAllowed.Contains(name) ? null : $"{name}: mutable static {field.FieldType.Name}";
            }

            if (IsImmutable(field.FieldType) || _readOnlyAllowed.Contains(name))
            {
                return null;
            }

            return $"{name}: read-only static {field.FieldType.Name} whose contents can change";
        }

        /// <summary>
        /// Values that cannot change once read: primitives, strings, enums, read-only structs, and arrays of those
        /// (treated as constant tables).
        /// </summary>
        private static bool IsImmutable(Type type)
        {
            if (type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal))
            {
                return true;
            }

            if (type.IsArray)
            {
                return IsImmutable(type.GetElementType()!);
            }

            // A tuple is copied out of a read-only field, so only its parts matter.
            if (type.IsGenericType && type.FullName!.StartsWith("System.ValueTuple`", StringComparison.Ordinal))
            {
                return type.GetGenericArguments().All(IsImmutable);
            }

            if (type.IsValueType)
            {
                return type.IsDefined(typeof(IsReadOnlyAttribute), false)
                       || type == typeof(System.Drawing.Color)
                       || type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).All(f => f.IsInitOnly && IsImmutable(f.FieldType));
            }

            return false;
        }

        /// <summary>
        /// Walks the object graph of every static field and lists each path that reaches one of the first session's
        /// objects or a disposed control.
        /// </summary>
        private static List<string> FindLeaks(IEnumerable<FieldInfo> fields, HashSet<object> firstSession, out int visitedCount)
        {
            List<string> leaks = new List<string>();
            HashSet<object> visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
            Queue<(object Value, string Path)> pending = new Queue<(object, string)>();

            foreach (FieldInfo field in fields)
            {
                object value;
                try
                {
                    value = field.GetValue(null);
                }
                catch (TargetInvocationException ex)
                {
                    leaks.Add($"{FullName(field)}: static constructor threw {ex.InnerException?.GetType().Name}");
                    continue;
                }

                if (value != null)
                {
                    pending.Enqueue((value, FullName(field)));
                }
            }

            while (pending.Count > 0 && visited.Count < MaxVisited)
            {
                (object value, string path) = pending.Dequeue();
                Type type = value.GetType();
                if (!type.IsValueType && !visited.Add(value))
                {
                    continue;
                }

                if (firstSession.Contains(value))
                {
                    leaks.Add($"{path}: the closed session's {type.Name}");
                    continue;
                }

                if (value is Control { IsDisposed: true })
                {
                    leaks.Add($"{path}: disposed {type.Name}");
                    continue;
                }

                if (IsLeaf(type))
                {
                    continue;
                }

                if (value is Array array)
                {
                    if (IsLeaf(type.GetElementType()!) && type.GetElementType()!.IsValueType)
                    {
                        continue;
                    }

                    int index = 0;
                    foreach (object element in array)
                    {
                        if (element != null)
                        {
                            pending.Enqueue((element, $"{path}[{index}]"));
                        }

                        index++;
                    }

                    continue;
                }

                for (Type level = type; level != null; level = level.BaseType)
                {
                    foreach (FieldInfo field in level.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        if (field.FieldType.IsPointer || field.FieldType.IsByRefLike)
                        {
                            continue;
                        }

                        object child = field.GetValue(value);
                        if (child != null)
                        {
                            pending.Enqueue((child, $"{path}.{field.Name}"));
                        }
                    }
                }
            }

            visitedCount = visited.Count;
            return leaks;
        }

        /// <summary>Values whose fields cannot lead to a session object.</summary>
        private static bool IsLeaf(Type type)
        {
            return type.IsPrimitive || type.IsEnum || type.IsPointer || type == typeof(string) || type == typeof(decimal)
                   || type == typeof(IntPtr) || type == typeof(UIntPtr) || type == typeof(System.Drawing.Color)
                   || typeof(MemberInfo).IsAssignableFrom(type) || typeof(Assembly).IsAssignableFrom(type)
                   || typeof(Module).IsAssignableFrom(type) || type == typeof(Pointer);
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

        private static List<string> Problems(CollectingSink sink)
        {
            return sink.GetEvents()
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

        private sealed class SwitchFacts
        {
            public List<string> AvailablePlugins { get; set; } = new List<string>();
            public List<string> FirstLoaded { get; } = new List<string>();
            public List<string> SecondLoaded { get; set; } = new List<string>();
            public List<string> ScannedAssemblies { get; set; } = new List<string>();
            public bool FirstClientDisposed { get; set; }
            public int StaticFieldCount { get; set; }
            public int Visited { get; set; }
            public List<string> Leaks { get; set; } = new List<string>();
        }
    }
}
