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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Events;
using Ultima.TileData;
using UoFiddler.Classes;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;
using UoFiddler.Controls.UserControls;

namespace UoFiddler.Tests
{
    /// <summary>
    /// UI state remembered during a session (the TileData clipboard, the shared sprite sheet folder) belongs to the
    /// session: the next profile starts without it. And no type of the app or the controls keeps mutable state in a
    /// static field beyond a short allow-list.
    /// </summary>
    [NotInParallel(TestAppData.StaticsKey)]
    public class SessionUiStateTests
    {
        private const string FirstProfile = "Options_first.xml";
        private const string SecondProfile = "Options_second.xml";

        /// <summary>
        /// Static fields that may be assigned after type initialisation, as Type.Field.
        /// </summary>
        private static readonly HashSet<string> _allowedStatics = new HashSet<string>
        {
            // The resource designer's lazily created resource manager and culture override.
            "UoFiddler.Controls.Properties.Resources.resourceMan",
            "UoFiddler.Controls.Properties.Resources.resourceCulture",
            "UoFiddler.Properties.Resources.resourceMan",
            "UoFiddler.Properties.Resources.resourceCulture",

        };

        [Test]
        public async Task Remembered_ui_state_does_not_carry_into_the_next_session()
        {
            using TestAppData appData = new TestAppData();
            CollectingSink sink = new CollectingSink();
            Facts facts = RunOnSta(() => OpenTwoSessions(appData, sink));

            await Assert.That(facts.FirstHadCopy).IsTrue();
            await Assert.That(facts.SameTileDataControl).IsFalse();
            await Assert.That(facts.SecondHasCopy).IsFalse();
            await Assert.That(facts.SecondCopiedGraphic).IsEqualTo(-1);

            await Assert.That(facts.SameUiMemory).IsFalse();
            await Assert.That(facts.SecondSpriteSheetFolder).IsNull();

            await Assert.That(sink.GetEvents().Where(e => e.Level >= LogEventLevel.Warning).Select(e => e.RenderMessage()).ToList()).IsEmpty();
        }

        [Test]
        public async Task No_static_field_holds_mutable_state_outside_the_allow_list()
        {
            List<string> found = new List<string>();
            foreach (Assembly assembly in new[] { typeof(TileDataControl).Assembly, typeof(Startup).Assembly })
            {
                foreach (Type type in assembly.GetTypes())
                {
                    if (type.IsDefined(typeof(CompilerGeneratedAttribute), false) || type.Name.StartsWith('<'))
                    {
                        continue;
                    }

                    foreach (FieldInfo field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        // Constants and readonly fields; a settable static auto-property's backing field is neither.
                        if (field.IsLiteral || field.IsInitOnly)
                        {
                            continue;
                        }

                        string name = $"{type.FullName}.{field.Name}";
                        if (!_allowedStatics.Contains(name))
                        {
                            found.Add(name);
                        }
                    }
                }
            }

            await Assert.That(found).IsEmpty();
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

                // What Copy TileData and a sprite sheet export leave behind.
                TileDataControl firstTileData = host.Services.GetRequiredService<TileDataControl>();
                SetField(firstTileData, "_copiedItem", default(ItemData));
                SetField(firstTileData, "_copiedItemGraphic", 5);
                facts.FirstHadCopy = GetField(firstTileData, "_copiedItem") != null;

                UiMemory firstMemory = host.Services.GetRequiredService<UiMemory>();
                firstMemory.SpriteSheetFolder = appData.Root;

                host.Switch(() => new ProfileChoice(SecondProfile, SecondProfile));

                TileDataControl secondTileData = host.Services.GetRequiredService<TileDataControl>();
                facts.SameTileDataControl = ReferenceEquals(firstTileData, secondTileData);
                facts.SecondHasCopy = GetField(secondTileData, "_copiedItem") != null;
                facts.SecondCopiedGraphic = (int)GetField(secondTileData, "_copiedItemGraphic");

                UiMemory secondMemory = host.Services.GetRequiredService<UiMemory>();
                facts.SameUiMemory = ReferenceEquals(firstMemory, secondMemory);
                facts.SecondSpriteSheetFolder = secondMemory.SpriteSheetFolder;
            }
            finally
            {
                host.Close();
            }

            return facts;
        }

        private static FieldInfo Field(string name)
        {
            return typeof(TileDataControl).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new MissingFieldException(nameof(TileDataControl), name);
        }

        private static object GetField(TileDataControl control, string name)
        {
            return Field(name).GetValue(control);
        }

        private static void SetField(TileDataControl control, string name, object value)
        {
            Field(name).SetValue(control, value);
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
            public bool FirstHadCopy { get; set; }
            public bool SameTileDataControl { get; set; }
            public bool SecondHasCopy { get; set; }
            public int SecondCopiedGraphic { get; set; }
            public bool SameUiMemory { get; set; }
            public string SecondSpriteSheetFolder { get; set; }
        }
    }
}
