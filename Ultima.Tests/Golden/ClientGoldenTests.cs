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
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TUnit.Core;
using Ultima.Helpers;
using Ultima.Maps;

namespace Ultima.Tests.Golden
{
    /// <summary>
    /// Golden hashes of everything the SDK decodes and writes for one real client install, so a
    /// refactoring can be checked for byte-identical behaviour. The client is picked with the
    /// <c>UOFIDDLER_CLIENT_DIR</c> environment variable (one client per process, opened once for the
    /// whole class); without it the tests are skipped. With
    /// <c>UOFIDDLER_GOLDEN_UPDATE=1</c> each test rewrites its section of
    /// <c>Golden/Data/&lt;client&gt;.txt</c> instead of comparing against it. Values whose key starts
    /// with <c>slow.</c> (a full animation decode) are only captured and compared with
    /// <c>UOFIDDLER_GOLDEN_SLOW=1</c>; other runs keep them in the file untouched.
    /// </summary>
    [NotInParallel(TestClient.StaticsKey)]
    [SkipWithoutClient]
    public sealed partial class ClientGoldenTests
    {
        public const string ClientDirVariable = "UOFIDDLER_CLIENT_DIR";
        public const string ClientNameVariable = "UOFIDDLER_CLIENT_NAME";
        public const string UpdateVariable = "UOFIDDLER_GOLDEN_UPDATE";
        public const string SlowVariable = "UOFIDDLER_GOLDEN_SLOW";

        private const string _slowPrefix = "slow.";
        private const int _maxReportedDifferences = 20;

        private static readonly List<string> _findings = new List<string>();
        private static readonly List<string> _timings = new List<string>();

        private static UltimaClient _client;
        private static string _clientDir;
        private static string _clientName;
        private static string _tempRoot;
        private static bool _update;
        private static bool _slow;
        private static int _mapWidth;

        [Before(Class)]
        public static void LoadClient()
        {
            string directory = Environment.GetEnvironmentVariable(ClientDirVariable);
            if (string.IsNullOrWhiteSpace(directory))
            {
                return;
            }

            _clientDir = Path.GetFullPath(directory.Trim().Trim('"'));
            if (!Directory.Exists(_clientDir))
            {
                throw new DirectoryNotFoundException($"{ClientDirVariable} points at a missing directory: {_clientDir}");
            }

            string name = Environment.GetEnvironmentVariable(ClientNameVariable);
            _clientName = string.IsNullOrWhiteSpace(name) ? new DirectoryInfo(_clientDir).Name : name.Trim();
            _update = Environment.GetEnvironmentVariable(UpdateVariable) == "1";
            _slow = Environment.GetEnvironmentVariable(SlowVariable) == "1";

            _tempRoot = Path.Combine(Path.GetTempPath(), "UOFiddler.Golden", Guid.NewGuid().ToString("N"));
            string clientPrefix = _clientDir.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (_tempRoot.StartsWith(clientPrefix, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"The save directory {_tempRoot} is inside the client directory.");
            }

            Directory.CreateDirectory(_tempRoot);

            // As UoFiddler's Program.Main does: the CSV reports are written in code page 1252.
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

            // Same order as MainForm.ReloadFiles.
            _client = new UltimaClient(ClientFiles.FromDirectory(_clientDir));
            _client.Verdata.Reload();
            _client.Art.Reload();
            _client.TileData.Initialize();
            _client.Hues.Initialize();
            _client.AsciiFonts.Initialize();
            _client.UnicodeFonts.Initialize();
            _client.Animdata.Initialize();
            _client.Light.Reload();
            _client.Skills.Reload();
            _client.SkillGroups.Initialize();
            _client.Sounds.Initialize();
            _client.Textures.Reload();
            _client.Gumps.Reload();
            _client.Animations.Reload();
            _client.RadarColors.Initialize();
            SetMapSize();
            _client.Maps.Reload();
            _client.Multis.Reload();
            _client.Speech.Initialize();
            _client.AnimationEdit.Reload();

            bool hasArt = false;
            for (int id = 0; id < 0x4000 && !hasArt; ++id)
            {
                hasArt = _client.Art.IsValidLand(id);
            }

            for (int id = 0; id <= _client.Art.GetMaxItemId() && !hasArt; ++id)
            {
                hasArt = _client.Art.IsValidStatic(id);
            }

            if (!hasArt)
            {
                throw new InvalidOperationException(
                    $"No valid land or static art in {_clientDir}; {ClientDirVariable} must point at the folder holding art.mul or artLegacyMUL.uop.");
            }
        }

        [After(Class)]
        public static void Cleanup()
        {
            _client?.Dispose();

            if (_tempRoot != null && Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, true);
            }

            if (_clientName == null)
            {
                return;
            }

            // Exceptions the SDK threw while capturing, kept out of the committed data on purpose.
            string reportDirectory = Path.Combine(Path.GetTempPath(), "UOFiddler.Golden");
            Directory.CreateDirectory(reportDirectory);
            var report = new StringBuilder();
            report.Append("client=").Append(_clientName).Append(" dir=").Append(_clientDir).Append('\n');
            lock (_timings)
            {
                foreach (string timing in _timings)
                {
                    report.Append("time ").Append(timing).Append('\n');
                }
            }

            lock (_findings)
            {
                foreach (string finding in _findings)
                {
                    report.Append("exception ").Append(finding).Append('\n');
                }
            }

            File.WriteAllText(Path.Combine(reportDirectory, $"report-{_clientName}.txt"), report.ToString());
        }

        /// <summary>
        /// Mirrors the profile's NewMapSize switch, which applies one width to Felucca and Trammel, then
        /// <see cref="MapHelper.CheckForNewMapSize(UltimaClient)"/> as the app does. The width is read off
        /// facet 0.
        /// </summary>
        private static void SetMapSize()
        {
            MapSizes.TryDetect(_client, 0, out MapSize size, out string _);
            _mapWidth = size.Width == 7168 ? 7168 : 6144;
            _client.Maps.Felucca.Width = _mapWidth;
            _client.Maps.Trammel.Width = _mapWidth;
            MapHelper.CheckForNewMapSize(_client);
        }

        private static Task Run(string sectionName, Action<GoldenSection> capture)
        {
            var section = new GoldenSection(sectionName, _findings);
            Stopwatch watch = Stopwatch.StartNew();
            capture(section);
            watch.Stop();
            section.Add("exceptions", section.ExceptionCount);

            lock (_timings)
            {
                _timings.Add($"{sectionName} {watch.Elapsed.TotalSeconds:F1}s");
            }

            Console.WriteLine($"{_clientName} {sectionName}: {watch.Elapsed.TotalSeconds:F1}s, {section.ExceptionCount} exception(s)");

            if (_update)
            {
                GoldenFile file = GoldenFile.Load(_clientName) ?? new GoldenFile();
                List<KeyValuePair<string, string>> lines = section.Lines.ToList();
                if (!_slow)
                {
                    // Keep slow values captured by an earlier run.
                    lines.AddRange(file.GetSection(sectionName).Where(l => l.Key.StartsWith(_slowPrefix, StringComparison.Ordinal)));
                }

                file.SetSection(sectionName, lines);
                file.Save(_clientName);

                return Task.CompletedTask;
            }

            GoldenFile golden = GoldenFile.Load(_clientName);
            if (golden == null)
            {
                throw new InvalidOperationException(
                    $"No golden file for client '{_clientName}' at {GoldenFile.PathFor(_clientName)}. Capture it with {UpdateVariable}=1.");
            }

            if (!golden.HasSection(sectionName))
            {
                throw new InvalidOperationException(
                    $"The golden file {GoldenFile.PathFor(_clientName)} has no '{sectionName}' section. Capture it with {UpdateVariable}=1.");
            }

            List<KeyValuePair<string, string>> expected = golden.GetSection(sectionName)
                .Where(l => _slow || !l.Key.StartsWith(_slowPrefix, StringComparison.Ordinal))
                .ToList();

            List<string> differences = GoldenFile.Diff(expected, section.Lines);
            if (differences.Count > 0)
            {
                var message = new StringBuilder();
                message.Append($"{differences.Count} golden value(s) of section '{sectionName}' differ for client '{_clientName}':");
                foreach (string difference in differences.Take(_maxReportedDifferences))
                {
                    message.Append('\n').Append("  ").Append(difference);
                }

                if (differences.Count > _maxReportedDifferences)
                {
                    message.Append('\n').Append($"  ... and {differences.Count - _maxReportedDifferences} more");
                }

                throw new GoldenMismatchException(message.ToString());
            }

            return Task.CompletedTask;
        }

        private static void Save(GoldenSection section, string key, Action<string> save)
        {
            section.Save(key, _tempRoot, save);
        }
    }

    public sealed class GoldenMismatchException : Exception
    {
        public GoldenMismatchException()
        {
        }

        public GoldenMismatchException(string message)
            : base(message)
        {
        }

        public GoldenMismatchException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }

    /// <summary>
    /// Skips the golden tests when no client directory is configured.
    /// </summary>
    public sealed class SkipWithoutClientAttribute : SkipAttribute
    {
        public SkipWithoutClientAttribute()
            : base($"Set {ClientGoldenTests.ClientDirVariable} to a client directory to run the golden tests.")
        {
        }

        public override Task<bool> ShouldSkip(TestRegisteredContext context)
        {
            return Task.FromResult(string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ClientGoldenTests.ClientDirVariable)));
        }
    }
}
