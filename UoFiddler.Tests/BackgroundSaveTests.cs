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
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Ultima;
using Ultima.Uop;
using UoFiddler.Classes;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;

namespace UoFiddler.Tests
{
    /// <summary>
    /// The pieces of a client file save on a worker thread that run without a window: progress reported from
    /// the worker and applied in batches on the UI thread, and the guard against a second save.
    /// </summary>
    public class BackgroundSaveTests
    {
        [Test]
        public async Task Counts_every_report_from_any_thread_and_applies_the_total_once()
        {
            List<int> applied = new List<int>();
            using CoalescedProgress progress = new CoalescedProgress(applied.Add, true, 0);

            Parallel.For(0, 10_000, _ => progress.Report(0));
            progress.Flush();
            progress.Flush();

            await Assert.That(applied).IsEquivalentTo(new[] { 10_000 });
        }

        [Test]
        public async Task Applies_the_latest_value_only()
        {
            List<int> applied = new List<int>();
            using CoalescedProgress progress = new CoalescedProgress(applied.Add, false, 0);

            progress.Flush();
            progress.Report(5);
            progress.Report(70);
            progress.Report(30);
            progress.Flush();
            progress.Report(30);
            progress.Flush();
            progress.Report(100);
            progress.Flush();

            await Assert.That(applied).IsEquivalentTo(new[] { 30, 100 });
        }

        [Test]
        public async Task Applies_nothing_after_dispose()
        {
            List<int> applied = new List<int>();
            CoalescedProgress progress = new CoalescedProgress(applied.Add, true, 0);

            progress.Report(0);
            progress.Dispose();
            progress.Report(0);
            progress.Flush();

            await Assert.That(applied).IsEmpty();
        }

        [Test]
        public async Task A_second_save_while_one_runs_returns_false_without_writing()
        {
            using TestAppData appData = new TestAppData();
            string install = appData.CreateDirectory("client");

            using UltimaClient client = FixedClientLocator.CreateClient(new ProfileClientSettings(), install);
            ProfileSettings settings = new ProfileSettings
            {
                OutputPath = appData.CreateDirectory("output"),
                SaveFormat = ClientFileSaveFormat.Mul
            };
            ClientFileSaveCommand command = new ClientFileSaveCommand(client, settings, new FileChangeTracker(),
                NullLogger<ClientFileSaveCommand>.Instance);

            // As if a save were between its first question and its outcome.
            FieldInfo saving = typeof(ClientFileSaveCommand).GetField("_saving", BindingFlags.Instance | BindingFlags.NonPublic)!;
            saving.SetValue(command, true);

            bool written = false;
            Task<bool> second = command.RunAsync(null, FileType.SoundLegacyMul, _ => written = true);

            await Assert.That(second.IsCompleted).IsTrue();
            await Assert.That(await second).IsFalse();
            await Assert.That(written).IsFalse();
            await Assert.That(Directory.GetFiles(settings.OutputPath)).IsEmpty();
            await Assert.That((bool)saving.GetValue(command)!).IsTrue();
        }

        private static ClientFileSaveCommand CreateCommand(TestAppData appData, out ProfileSettings settings, out UltimaClient client)
        {
            string install = appData.CreateDirectory("client");

            client = FixedClientLocator.CreateClient(new ProfileClientSettings(), install);
            settings = new ProfileSettings
            {
                OutputPath = appData.CreateDirectory("output"),
                SaveFormat = ClientFileSaveFormat.Mul
            };

            return new ClientFileSaveCommand(client, settings, new FileChangeTracker(), NullLogger<ClientFileSaveCommand>.Instance);
        }

        [Test]
        public async Task A_save_is_refused_while_a_background_read_of_its_store_runs()
        {
            using TestAppData appData = new TestAppData();
            ClientFileSaveCommand command = CreateCommand(appData, out ProfileSettings settings, out UltimaClient client);
            using (client)
            {
                int notified = 0;
                command.BusyNotifier = _ => notified++;
                bool written = false;

                using IDisposable read = command.BeginBackgroundRead(FileType.ArtLegacyMul);
                Task<bool> save = command.RunAsync(null, FileType.ArtLegacyMul, _ => written = true);

                await Assert.That(save.IsCompleted).IsTrue();
                await Assert.That(await save).IsFalse();
                await Assert.That(written).IsFalse();
                await Assert.That(notified).IsEqualTo(1);
                await Assert.That(Directory.GetFiles(settings.OutputPath)).IsEmpty();
            }
        }

        [Test]
        public async Task A_background_read_of_gumps_does_not_block_an_art_save()
        {
            using TestAppData appData = new TestAppData();
            ClientFileSaveCommand command = CreateCommand(appData, out _, out UltimaClient client);
            using (client)
            {
                using IDisposable read = command.BeginBackgroundRead(FileType.GumpartLegacyMul);

                await Assert.That(command.IsBackgroundReadRunning(FileType.ArtLegacyMul)).IsFalse();
                await Assert.That(command.IsBackgroundReadRunning(FileType.GumpartLegacyMul)).IsTrue();
            }
        }

        [Test]
        public async Task Disposing_a_background_read_allows_saving_again_and_twice_is_harmless()
        {
            using TestAppData appData = new TestAppData();
            ClientFileSaveCommand command = CreateCommand(appData, out _, out UltimaClient client);
            using (client)
            {
                IDisposable first = command.BeginBackgroundRead(FileType.ArtLegacyMul);
                IDisposable second = command.BeginBackgroundRead(FileType.ArtLegacyMul);

                first.Dispose();
                first.Dispose();
                await Assert.That(command.IsBackgroundReadRunning(FileType.ArtLegacyMul)).IsTrue();

                second.Dispose();
                await Assert.That(command.IsBackgroundReadRunning(FileType.ArtLegacyMul)).IsFalse();
            }
        }
    }
}
