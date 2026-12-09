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
using System.Runtime.CompilerServices;
using System.Text;

namespace Ultima.Tests.Golden
{
    /// <summary>
    /// The golden values of one client: <c>section/key=value</c> lines in
    /// <c>Golden/Data/&lt;client&gt;.txt</c> of the source tree. Sections are written in ordinal order,
    /// lines inside a section in the order the test produced them.
    /// </summary>
    public sealed class GoldenFile
    {
        private const string _header =
            "# Ultima SDK golden hashes for one client. Rewrite with Ultima.Tests/run-goldens.ps1 -Update.";

        private readonly SortedDictionary<string, List<KeyValuePair<string, string>>> _sections =
            new SortedDictionary<string, List<KeyValuePair<string, string>>>(StringComparer.Ordinal);

        public static string DataDirectory { get; } = Path.Combine(GetSourceDirectory(), "Data");

        public static string PathFor(string clientName)
        {
            return Path.Combine(DataDirectory, clientName + ".txt");
        }

        /// <summary>
        /// Reads the golden file of a client, or returns null when there is none.
        /// </summary>
        public static GoldenFile Load(string clientName)
        {
            string path = PathFor(clientName);
            if (!File.Exists(path))
            {
                return null;
            }

            var file = new GoldenFile();
            foreach (string rawLine in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = rawLine.TrimEnd('\r');
                if (line.Length == 0 || line[0] == '#')
                {
                    continue;
                }

                int equals = line.IndexOf('=');
                int slash = line.IndexOf('/');
                if (equals < 0 || slash < 0 || slash > equals)
                {
                    throw new InvalidDataException($"Malformed golden line in {path}: {line}");
                }

                string section = line.Substring(0, slash);
                string key = line.Substring(slash + 1, equals - slash - 1);
                string value = line.Substring(equals + 1);

                if (!file._sections.TryGetValue(section, out List<KeyValuePair<string, string>> lines))
                {
                    lines = new List<KeyValuePair<string, string>>();
                    file._sections.Add(section, lines);
                }

                lines.Add(new KeyValuePair<string, string>(key, value));
            }

            return file;
        }

        public bool HasSection(string section)
        {
            return _sections.ContainsKey(section);
        }

        public IReadOnlyList<KeyValuePair<string, string>> GetSection(string section)
        {
            return _sections.TryGetValue(section, out List<KeyValuePair<string, string>> lines)
                ? lines
                : Array.Empty<KeyValuePair<string, string>>();
        }

        public void SetSection(string section, IEnumerable<KeyValuePair<string, string>> lines)
        {
            _sections[section] = lines.ToList();
        }

        public void Save(string clientName)
        {
            Directory.CreateDirectory(DataDirectory);

            var builder = new StringBuilder();
            builder.Append(_header).Append('\n');
            builder.Append("# client=").Append(clientName).Append('\n');

            foreach (KeyValuePair<string, List<KeyValuePair<string, string>>> section in _sections)
            {
                foreach (KeyValuePair<string, string> line in section.Value)
                {
                    builder.Append(section.Key).Append('/').Append(line.Key).Append('=').Append(line.Value).Append('\n');
                }
            }

            File.WriteAllText(PathFor(clientName), builder.ToString(), new UTF8Encoding(false));
        }

        /// <summary>
        /// Lists the differences between two versions of a section, changed keys first in the order of
        /// the expected lines, then keys that only one side has.
        /// </summary>
        public static List<string> Diff(IReadOnlyList<KeyValuePair<string, string>> expected,
            IReadOnlyList<KeyValuePair<string, string>> actual)
        {
            var actualByKey = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> line in actual)
            {
                actualByKey[line.Key] = line.Value;
            }

            var expectedKeys = new HashSet<string>(StringComparer.Ordinal);
            var differences = new List<string>();

            foreach (KeyValuePair<string, string> line in expected)
            {
                expectedKeys.Add(line.Key);

                if (!actualByKey.TryGetValue(line.Key, out string value))
                {
                    differences.Add($"missing  {line.Key} (expected {line.Value})");
                }
                else if (!string.Equals(value, line.Value, StringComparison.Ordinal))
                {
                    differences.Add($"changed  {line.Key}: expected {line.Value}, got {value}");
                }
            }

            foreach (KeyValuePair<string, string> line in actual)
            {
                if (!expectedKeys.Contains(line.Key))
                {
                    differences.Add($"new      {line.Key}={line.Value}");
                }
            }

            return differences;
        }

        private static string GetSourceDirectory([CallerFilePath] string callerFilePath = "")
        {
            return Path.GetDirectoryName(callerFilePath);
        }
    }
}
