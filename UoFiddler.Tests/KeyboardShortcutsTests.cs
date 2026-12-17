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

using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Forms;

namespace UoFiddler.Tests
{
    /// <summary>The rows of the Keyboard Shortcuts window.</summary>
    public class KeyboardShortcutsTests
    {
        private sealed class FakeTab : ITabCommands
        {
            public FakeTab(TabCommandTable commands)
            {
                Commands = commands;
            }

            public TabCommandTable Commands { get; }

            public bool SavesFiles => true;
        }

        [Test]
        public async Task Rows_list_general_then_standard_then_custom()
        {
            TabCommandTable first = new TabCommandTable(() => false);
            first.Add(StandardCommands.Save, () => { });
            first.Add(StandardCommands.FindName, () => { });

            TabCommandTable second = new TabCommandTable(() => false);
            second.Add(StandardCommands.Save, () => { });
            second.AddCustom("Stop", "Stop", Keys.Escape, TabCommandScope.EntryList, () => { });

            IReadOnlyList<ShortcutRow> rows = KeyboardShortcutRows.Build(new (string Title, ITabCommands Tab)[]
            {
                ("Items", new FakeTab(first)),
                ("Sounds", new FakeTab(second))
            });

            await Assert.That(rows.Take(2).All(row => row.Group == "General")).IsTrue();
            await Assert.That(rows.Count(row => row.Group == "General")).IsEqualTo(2);
            await Assert.That(rows.Any(row => row.Action.Contains("Reload", System.StringComparison.OrdinalIgnoreCase))).IsFalse();
            await Assert.That(rows.Count(row => row.Group == "All tabs")).IsEqualTo(StandardCommands.All.Count);
            await Assert.That(rows.Contains(new ShortcutRow("All tabs", "Ctrl+S", "Save"))).IsTrue();
            await Assert.That(rows.Count(row => row.Group == "Sounds")).IsEqualTo(1);
            await Assert.That(rows.Contains(new ShortcutRow("Sounds", "Esc", "Stop"))).IsTrue();
            await Assert.That(rows.Any(row => row.Group == "Items")).IsFalse();
        }

        [Test]
        [NotInParallel(TestAppData.StaticsKey)]
        public async Task Rows_of_the_real_tabs_hold_their_custom_commands()
        {
            (bool allCommands, IReadOnlyList<ShortcutRow> rows) = TabConventionTests.WithSessionTabs(tabs =>
            {
                bool every = tabs.All.All(control => control is ITabCommands);
                return (every, KeyboardShortcutRows.Build(new (string Title, ITabCommands Tab)[]
                {
                    ("Sounds", tabs.Sounds),
                    ("Dress", tabs.Dress),
                    ("Verdata", tabs.Verdata)
                }));
            });

            await Assert.That(allCommands).IsTrue();
            await Assert.That(rows.Contains(new ShortcutRow("Sounds", "Esc", "Stop"))).IsTrue();
            await Assert.That(rows.Contains(new ShortcutRow("Dress", "Space", "Show or hide layer"))).IsTrue();
            await Assert.That(rows.Any(row => row.Group == "Verdata")).IsFalse();
        }

        [Test]
        [NotInParallel(TestAppData.StaticsKey)]
        public async Task Tab_pages_carry_the_tags_the_shortcut_titles_rely_on()
        {
            List<string> wrong = TabConventionTests.WithSession((_, tabs) =>
            {
                List<string> problems = new List<string>();
                for (int i = 0; i < tabs.All.Count; i++)
                {
                    if (tabs.All[i].Parent is not TabPage { Tag: int tag } || tag != i + 1)
                    {
                        problems.Add($"{tabs.All[i].GetType().Name}: expected tag {i + 1}");
                    }
                }

                return problems;
            });

            await Assert.That(string.Join(", ", wrong)).IsEmpty();
        }

        [Test]
        [Arguments("* Items", "Items")]
        [Arguments("Items", "Items")]
        [Arguments("", "")]
        public async Task The_unsaved_marker_is_stripped_from_a_title(string title, string expected)
        {
            await Assert.That(KeyboardShortcutRows.StripUnsavedMarker(title)).IsEqualTo(expected);
        }
    }
}
