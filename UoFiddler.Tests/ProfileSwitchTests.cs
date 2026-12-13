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
using System.Security;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Events;
using Ultima;
using UoFiddler.Classes;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;

namespace UoFiddler.Tests
{
    /// <summary>
    /// <see cref="ProfileSessionHost"/> over the app's real container: switching profile saves and disposes the old
    /// session and opens the chosen profile with its own settings and client; cancelling the choice reopens the
    /// closed profile; the exit after a switch saves only the session open then, once.
    /// </summary>
    [NotInParallel(TestAppData.StaticsKey)]
    public class ProfileSwitchTests
    {
        private const string FirstProfile = "Options_first.xml";
        private const string SecondProfile = "Options_second.xml";

        [Test]
        public async Task Switch_saves_the_old_session_and_opens_the_chosen_profile()
        {
            using TestAppData appData = new TestAppData();
            CollectingSink sink = new CollectingSink();
            using ServiceProvider provider = BuildProvider(appData.Paths, sink);
            (string firstRoot, string secondRoot) = WriteProfiles(appData);
            ProfileSessionHost host = CreateHost(provider, new RecordingProfileStore(provider));

            host.Open(new ProfileChoice(FirstProfile, FirstProfile));
            ProfileSettings firstSettings = host.Services.GetRequiredService<ProfileSettings>();
            UltimaClient firstClient = host.Services.GetRequiredService<UltimaClient>();
            string firstClientRoot = firstClient.Files.RootDirectory;
            firstSettings.MapCmd = "[changed-in-first";

            host.Switch(() => new ProfileChoice(SecondProfile, SecondProfile));

            ProfileSettings secondSettings = host.Services.GetRequiredService<ProfileSettings>();
            UltimaClient secondClient = host.Services.GetRequiredService<UltimaClient>();

            // The first profile was saved with the change made during its session.
            await Assert.That(File.ReadAllText(appData.AppDataFile(FirstProfile))).Contains("cmd=\"[changed-in-first\"");

            // Its client went with its scope.
            await Assert.That(IsDisposed(firstClient)).IsTrue();
            await Assert.That(IsDisposed(secondClient)).IsFalse();

            // The new session is the second profile's, with its own settings and client.
            await Assert.That(host.ProfileName).IsEqualTo(SecondProfile);
            await Assert.That(ReferenceEquals(firstSettings, secondSettings)).IsFalse();
            await Assert.That(secondSettings.MapCmd).IsEqualTo(".second");
            await Assert.That(secondClient.Files.RootDirectory).IsEqualTo(secondRoot);
            await Assert.That(firstClientRoot).IsEqualTo(firstRoot);

            host.Close();
            await Assert.That(Problems(sink)).IsEmpty();
        }

        [Test]
        public async Task Cancelling_the_choice_reopens_the_closed_profile()
        {
            using TestAppData appData = new TestAppData();
            CollectingSink sink = new CollectingSink();
            using ServiceProvider provider = BuildProvider(appData.Paths, sink);
            (string firstRoot, _) = WriteProfiles(appData);
            ProfileSessionHost host = CreateHost(provider, new RecordingProfileStore(provider));

            host.Open(new ProfileChoice(FirstProfile, FirstProfile));
            ProfileSettings firstSettings = host.Services.GetRequiredService<ProfileSettings>();
            UltimaClient firstClient = host.Services.GetRequiredService<UltimaClient>();
            firstSettings.MapCmd = "[kept";

            bool asked = false;
            host.Switch(() =>
            {
                asked = true;
                return null;
            });

            ProfileSettings reopenedSettings = host.Services.GetRequiredService<ProfileSettings>();
            UltimaClient reopenedClient = host.Services.GetRequiredService<UltimaClient>();

            await Assert.That(asked).IsTrue();
            await Assert.That(host.ProfileName).IsEqualTo(FirstProfile);

            // A fresh session, read back from what the closed one saved.
            await Assert.That(ReferenceEquals(firstSettings, reopenedSettings)).IsFalse();
            await Assert.That(ReferenceEquals(firstClient, reopenedClient)).IsFalse();
            await Assert.That(IsDisposed(firstClient)).IsTrue();
            await Assert.That(reopenedSettings.MapCmd).IsEqualTo("[kept");
            await Assert.That(reopenedClient.Files.RootDirectory).IsEqualTo(firstRoot);

            host.Close();
            await Assert.That(Problems(sink)).IsEmpty();
        }

        [Test]
        public async Task Exit_after_a_switch_saves_only_the_current_session_once()
        {
            using TestAppData appData = new TestAppData();
            CollectingSink sink = new CollectingSink();
            using ServiceProvider provider = BuildProvider(appData.Paths, sink);
            WriteProfiles(appData);
            RecordingProfileStore store = new RecordingProfileStore(provider);
            ProfileSessionHost host = CreateHost(provider, store);

            host.Open(new ProfileChoice(FirstProfile, FirstProfile));
            host.Switch(() => new ProfileChoice(SecondProfile, SecondProfile));
            await Assert.That(string.Join("|", store.Saved)).IsEqualTo(FirstProfile);

            host.Services.GetRequiredService<ProfileSettings>().MapCmd = "[changed-in-second";
            string firstAfterSwitch = File.ReadAllText(appData.AppDataFile(FirstProfile));

            // The exit closes the open session; a second close (another exit hook) does nothing.
            host.Close();
            host.Close();

            await Assert.That(string.Join("|", store.Saved)).IsEqualTo($"{FirstProfile}|{SecondProfile}");
            await Assert.That(host.IsOpen).IsFalse();
            await Assert.That(File.ReadAllText(appData.AppDataFile(SecondProfile))).Contains("cmd=\"[changed-in-second\"");
            await Assert.That(File.ReadAllText(appData.AppDataFile(FirstProfile))).IsEqualTo(firstAfterSwitch);
            await Assert.That(Problems(sink)).IsEmpty();
        }

        [Test]
        public async Task A_new_profile_is_written_under_its_own_name_and_can_be_reopened()
        {
            using TestAppData appData = new TestAppData();
            CollectingSink sink = new CollectingSink();
            using ServiceProvider provider = BuildProvider(appData.Paths, sink);
            (_, string secondRoot) = WriteProfiles(appData);
            ProfileSessionHost host = CreateHost(provider, new RecordingProfileStore(provider));

            // A profile created in the dialog, based on the second one.
            host.Open(new ProfileChoice(FirstProfile, FirstProfile));
            host.Switch(() => new ProfileChoice("Options_created.xml", SecondProfile));
            host.Services.GetRequiredService<ProfileSettings>().MapCmd = "[created";

            // Cancelling the next switch reopens the new profile, which the switch saved first.
            host.Switch(() => null);

            await Assert.That(host.ProfileName).IsEqualTo("Options_created.xml");
            await Assert.That(host.Services.GetRequiredService<ProfileSettings>().MapCmd).IsEqualTo("[created");
            await Assert.That(host.Services.GetRequiredService<UltimaClient>().Files.RootDirectory).IsEqualTo(secondRoot);
            await Assert.That(File.ReadAllText(appData.AppDataFile(SecondProfile))).Contains("cmd=\".second\"");

            host.Close();
            await Assert.That(Problems(sink)).IsEmpty();
        }

        [Test]
        public async Task Closing_a_session_whose_client_failed_to_open_keeps_the_profile_and_does_not_throw()
        {
            using TestAppData appData = new TestAppData();
            CollectingSink sink = new CollectingSink();
            FailingClientFactory factory = new FailingClientFactory();
            using ServiceProvider provider = BuildProvider(appData.Paths, sink, factory);
            WriteProfiles(appData);
            RecordingProfileStore store = new RecordingProfileStore(provider);
            ProfileSessionHost host = CreateHost(provider, store);
            string before = File.ReadAllText(appData.AppDataFile(FirstProfile));

            host.Open(new ProfileChoice(FirstProfile, FirstProfile));
            await Assert.That(() => host.Services.GetRequiredService<UltimaClient>()).Throws<InvalidOperationException>();

            // The exit after a failed start: no second attempt to open the client, no exception.
            host.Close();

            await Assert.That(host.IsOpen).IsFalse();
            await Assert.That(store.Saved).IsEmpty();
            await Assert.That(factory.Calls).IsEqualTo(1);
            await Assert.That(File.ReadAllText(appData.AppDataFile(FirstProfile))).IsEqualTo(before);
        }

        private static ServiceProvider BuildProvider(AppPaths paths, CollectingSink sink,
            IUltimaClientFactory clientFactory = null)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            Serilog.Core.Logger serilog = new LoggerConfiguration().MinimumLevel.Information().WriteTo.Sink(sink).CreateLogger();

            ServiceCollection services = new ServiceCollection();
            Startup.ConfigureServices(services, serilog, paths);
            if (clientFactory != null)
            {
                services.AddSingleton(clientFactory);
            }

            return Startup.BuildServiceProvider(services);
        }

        private static ProfileSessionHost CreateHost(ServiceProvider provider, IProfileStore store)
        {
            return new ProfileSessionHost(provider, store, provider.GetRequiredService<AppSettings>(),
                provider.GetRequiredService<ILogger<ProfileSessionHost>>());
        }

        /// <summary>
        /// Writes two profiles, each on its own empty client folder and with its own map command.
        /// </summary>
        private static (string FirstRoot, string SecondRoot) WriteProfiles(TestAppData appData)
        {
            string firstRoot = appData.CreateDirectory("client-first");
            string secondRoot = appData.CreateDirectory("client-second");
            WriteProfile(appData, FirstProfile, firstRoot, ".first");
            WriteProfile(appData, SecondProfile, secondRoot, ".second");
            return (firstRoot, secondRoot);
        }

        private static void WriteProfile(TestAppData appData, string profileName, string root, string mapCmd)
        {
            StringBuilder xml = new StringBuilder();
            xml.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
            xml.AppendLine("<Options>");
            xml.AppendLine($"  <SendCharToLoc cmd=\"{SecurityElement.Escape(mapCmd)}\" args=\"{{1}} {{2}} {{3}} {{4}}\" />");
            xml.AppendLine($"  <RootPath path=\"{SecurityElement.Escape(root)}\" />");
            xml.AppendLine("</Options>");
            File.WriteAllText(appData.AppDataFile(profileName), xml.ToString());
        }

        private static bool IsDisposed(UltimaClient client)
        {
            try
            {
                _ = client.Speech;
                return false;
            }
            catch (ObjectDisposedException)
            {
                return true;
            }
        }

        private static List<string> Problems(CollectingSink sink)
        {
            return sink.GetEvents()
                .Where(e => e.Level >= LogEventLevel.Warning)
                .Select(e => $"{e.Level}: {e.RenderMessage()} {e.Exception}")
                .ToList();
        }

        /// <summary>
        /// A client factory that fails as a bad root path does.
        /// </summary>
        private sealed class FailingClientFactory : IUltimaClientFactory
        {
            public int Calls { get; private set; }

            public UltimaClient Create(ClientFiles files, ClientOptions options = null)
            {
                Calls++;
                throw new InvalidOperationException("No client here.");
            }
        }

        /// <summary>
        /// The app's profile store, recording which profiles were saved.
        /// </summary>
        private sealed class RecordingProfileStore : IProfileStore
        {
            private readonly IProfileStore _inner;

            public RecordingProfileStore(IServiceProvider provider)
            {
                _inner = provider.GetRequiredService<IProfileStore>();
            }

            public List<string> Saved { get; } = new List<string>();

            public IReadOnlyList<string> ListProfiles()
            {
                return _inner.ListProfiles();
            }

            public ProfileData Load(string profileName)
            {
                return _inner.Load(profileName);
            }

            public void Save(string profileName, ProfileSettings settings, UltimaClient client)
            {
                Saved.Add(profileName);
                _inner.Save(profileName, settings, client);
            }
        }
    }
}
