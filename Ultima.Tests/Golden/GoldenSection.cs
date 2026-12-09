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
using System.Globalization;
using System.IO;
using System.IO.Hashing;
using System.Linq;

namespace Ultima.Tests.Golden
{
    /// <summary>
    /// Collects the lines of one golden section. Ids are hashed in chunks so a mismatch points at a
    /// range without storing a line per id.
    /// </summary>
    public sealed class GoldenSection
    {
        private readonly List<KeyValuePair<string, string>> _lines = new List<KeyValuePair<string, string>>();
        private readonly HashSet<string> _keys = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<string> _findings;

        public GoldenSection(string name, List<string> findings)
        {
            Name = name;
            _findings = findings;
        }

        public string Name { get; }

        public IReadOnlyList<KeyValuePair<string, string>> Lines => _lines;

        public void Add(string key, string value)
        {
            if (key.Contains('=') || key.Contains('\n') || (value != null && value.Contains('\n')))
            {
                throw new ArgumentException($"Key or value can't be stored on one line: {key}");
            }

            if (!_keys.Add(key))
            {
                throw new ArgumentException($"Duplicate golden key in section {Name}: {key}");
            }

            _lines.Add(new KeyValuePair<string, string>(key, value ?? "<null>"));
        }

        public void Add(string key, long value)
        {
            Add(key, value.ToString(CultureInfo.InvariantCulture));
        }

        public void Add(string key, bool value)
        {
            Add(key, value ? "true" : "false");
        }

        /// <summary>
        /// Hashes one value (or a group of values) under its own key. An exception is recorded as
        /// part of the hash.
        /// </summary>
        public void Hash(string key, Action<GoldenHasher> feed)
        {
            var hasher = new GoldenHasher();
            Feed(hasher, key, feed);
            Add(key, hasher.Finish());
        }

        /// <summary>
        /// Hashes ids <paramref name="start"/> to <paramref name="end"/> (exclusive) in chunks of
        /// <paramref name="chunkSize"/>, one line per chunk, plus a <c>.count</c> line with the
        /// number of ids <paramref name="feed"/> called valid. Each id's feed is isolated: an exception
        /// is hashed as <c>EX:type</c> and the next id carries on.
        /// </summary>
        public void Chunked(string name, int start, int end, int chunkSize, Func<GoldenHasher, int, bool> feed)
        {
            var hasher = new GoldenHasher();
            int valid = 0;

            for (int chunkStart = start; chunkStart < end; chunkStart += chunkSize)
            {
                int chunkEnd = Math.Min(end, chunkStart + chunkSize);
                for (int id = chunkStart; id < chunkEnd; ++id)
                {
                    hasher.Add(id);
                    bool isValid = false;
                    Feed(hasher, $"{name} 0x{id:X4}", h => isValid = feed(h, id));
                    if (isValid)
                    {
                        ++valid;
                    }
                }

                Add($"{name} 0x{chunkStart:X4}-0x{chunkEnd - 1:X4}", hasher.Finish());
            }

            Add($"{name}.count", valid);
        }

        /// <summary>
        /// Calls a save method into a fresh directory under <paramref name="tempRoot"/> and records the
        /// name, length and hash of every file it wrote.
        /// </summary>
        public void Save(string key, string tempRoot, Action<string> save)
        {
            string directory = Path.Combine(tempRoot, Name + "-" + key.Replace(' ', '_').Replace('/', '_'));
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }

            Directory.CreateDirectory(directory);
            try
            {
                System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                bool failed = false;
                try
                {
                    save(directory);
                }
                catch (Exception ex) when (!GoldenHasher.IsFatal(ex))
                {
                    Note($"save {key}", ex);
                    Add($"save.{key}", "EX:" + ex.GetType().Name);
                    failed = true;
                }

                Console.WriteLine($"  {Name} save {key}: {watch.Elapsed.TotalSeconds:F1}s");

                string[] files = Directory.GetFiles(directory)
                    .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                // A save that threw and wrote nothing is already recorded by its exception.
                if (files.Length == 0 && !failed)
                {
                    Add($"save.{key}", "<no files>");
                }

                foreach (string file in files)
                {
                    byte[] hash;
                    long length;
                    using (FileStream stream = File.OpenRead(file))
                    {
                        length = stream.Length;
                        var xx = new XxHash128();
                        xx.Append(stream);
                        hash = xx.GetCurrentHash();
                    }

                    Add($"save.{key} {Path.GetFileName(file)}",
                        $"{length} {Convert.ToHexString(hash).ToLowerInvariant()}");
                }
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        /// <summary>
        /// Number of exceptions recorded in this section; only the first few are kept as findings.
        /// </summary>
        public int ExceptionCount { get; private set; }

        public void Note(string where, Exception exception)
        {
            ++ExceptionCount;
            if (ExceptionCount > _maxFindings)
            {
                return;
            }

            lock (_findings)
            {
                _findings.Add($"{Name}: {where}: {exception.GetType().Name}: {exception.Message.Replace('\n', ' ').Replace('\r', ' ')}");
            }
        }

        private const int _maxFindings = 25;

        /// <summary>
        /// Runs one step of a feed on its own, so an exception is hashed in its place and the rest of
        /// the value is still fed.
        /// </summary>
        public void Try(GoldenHasher hasher, string where, Action step)
        {
            Feed(hasher, where, _ => step());
        }

        private void Feed(GoldenHasher hasher, string where, Action<GoldenHasher> feed)
        {
            try
            {
                feed(hasher);
            }
            catch (Exception ex) when (!GoldenHasher.IsFatal(ex))
            {
                hasher.AddException(ex);
                Note(where, ex);
            }
        }
    }
}
