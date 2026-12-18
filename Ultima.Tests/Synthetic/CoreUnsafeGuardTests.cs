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
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Ultima.Tests.Synthetic
{
    /// <summary>
    /// The core allows unsafe code in one file only (IO/MappedFile.cs, kept for read performance).
    /// AllowUnsafeBlocks stays on for it, so the compiler no longer enforces the rule: this does.
    /// </summary>
    public class CoreUnsafeGuardTests
    {
        private static readonly Regex _unsafeKeyword = new Regex(@"\bunsafe\b", RegexOptions.Compiled);

        private static string FindCoreDirectory()
        {
            DirectoryInfo directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                string candidate = Path.Combine(directory.FullName, "Ultima");
                if (File.Exists(Path.Combine(candidate, "Ultima.csproj")))
                {
                    return candidate;
                }

                directory = directory.Parent;
            }

            return null;
        }

        [Test]
        public async Task Only_MappedFile_uses_unsafe_in_the_core()
        {
            string core = FindCoreDirectory();
            if (core == null)
            {
                Skip.Test("The Ultima source folder is not next to the test assembly (not a source checkout).");
                return;
            }

            string allowed = Path.GetFullPath(Path.Combine(core, "IO", "MappedFile.cs"));
            List<string> offenders = new List<string>();

            foreach (string file in Directory.EnumerateFiles(core, "*.cs", SearchOption.AllDirectories))
            {
                string full = Path.GetFullPath(file);
                string relative = Path.GetRelativePath(core, full);
                if (relative.StartsWith("bin" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                    || relative.StartsWith("obj" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(full, allowed, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (_unsafeKeyword.IsMatch(File.ReadAllText(full)))
                {
                    offenders.Add(relative);
                }
            }

            await Assert.That(offenders).IsEmpty();
        }
    }
}
