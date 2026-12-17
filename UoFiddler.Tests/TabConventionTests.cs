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
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.TabCommands;
using UoFiddler.Forms;

namespace UoFiddler.Tests
{
    /// <summary>
    /// <see cref="TabConventions.Check"/> on a synthetic tab that follows every rule and on copies of it that break one
    /// rule each; then the real tabs of a session, minus those not converted yet.
    /// </summary>
    public class TabConventionTests
    {
        private static readonly HashSet<string> _notYetConverted = new HashSet<string>
        {
            "MultisControl", "AnimationListControl", "ItemsControl", "LandTilesControl", "TexturesControl", "GumpControl",
            "SoundsControl", "HuesControl", "FontsControl", "ClilocControl", "MapControl", "LightControl", "SpeechControl",
            "SkillsControl", "AnimDataControl", "MultiMapControl", "DressControl", "TileDataControl", "RadarColorControl",
            "SkillGroupControl", "VerdataControl", "TileGroupsControl"
        };

        [Test]
        public async Task Clean_tab_has_no_violations()
        {
            IReadOnlyList<string> lines = CheckWith(_ => { });

            await Assert.That(lines).IsEmpty();
        }

        [Test]
        public async Task Save_with_unsaved_marker_is_the_save_item()
        {
            IReadOnlyList<string> lines = CheckWith(tab => tab.SaveButton.Text = "Save *");

            await Assert.That(lines).IsEmpty();
        }

        [Test]
        public async Task Rule_1_tab_without_commands()
        {
            IReadOnlyList<string> lines = TestSession.RunOnSta(() =>
            {
                using LayoutTab tab = new LayoutTab();
                return TabConventions.Check(tab);
            });

            await AssertOneLine(lines, "Rule 1:");
            await Assert.That(lines[0]).Contains("ITabCommands");
        }

        [Test]
        [Arguments("menu strip")]
        [Arguments("nested strip")]
        public async Task Rule_2_one_top_strip(string variant)
        {
            IReadOnlyList<string> lines = CheckWith(tab =>
            {
                switch (variant)
                {
                    case "menu strip":
                        tab.Controls.Add(new MenuStrip { Name = "MainMenu", Dock = DockStyle.Top });
                        break;
                    case "nested strip":
                        tab.DetailPanel.Controls.Add(new ToolStrip { Name = "PanelStrip", Dock = DockStyle.Top });
                        break;
                }
            });

            await AssertOneLine(lines, "Rule 2:");
            await Assert.That(lines[0]).Contains(variant == "menu strip" ? "MainMenu" : "PanelStrip");
        }

        [Test]
        [Arguments("none")]
        [Arguments("two")]
        [Arguments("nested")]
        [Arguments("docked top")]
        public async Task Rule_3_one_status_strip_at_the_bottom(string variant)
        {
            IReadOnlyList<string> lines = CheckWith(tab =>
            {
                switch (variant)
                {
                    case "none":
                        tab.Controls.Remove(tab.StatusStrip);
                        break;
                    case "two":
                        tab.Controls.Add(new StatusStrip { Name = "SecondStatus" });
                        break;
                    case "nested":
                        tab.Controls.Remove(tab.StatusStrip);
                        tab.DetailPanel.Controls.Add(tab.StatusStrip);
                        break;
                    case "docked top":
                        tab.StatusStrip.Dock = DockStyle.Top;
                        break;
                }
            });

            await AssertOneLine(lines, "Rule 3:");
        }

        [Test]
        [Arguments("context menu")]
        [Arguments("button")]
        [Arguments("left aligned")]
        [Arguments("not last")]
        [Arguments("missing")]
        [Arguments("saves no files")]
        public async Task Rule_4_one_save_at_the_right_of_the_top_strip(string variant)
        {
            IReadOnlyList<string> lines = CheckWith(tab =>
            {
                switch (variant)
                {
                    case "context menu":
                        tab.EntryMenu.Items.Add(new ToolStripMenuItem("Save") { Name = "SaveMenuItem" });
                        break;
                    case "button":
                        tab.ApplyButton.Text = "Save";
                        break;
                    case "left aligned":
                        tab.SaveButton.Alignment = ToolStripItemAlignment.Left;
                        break;
                    case "not last":
                        tab.TopStrip.Items.Add(new ToolStripButton("Filter") { Name = "FilterButton" });
                        break;
                    case "missing":
                        tab.TopStrip.Items.Remove(tab.SaveButton);
                        break;
                    case "saves no files":
                        tab.SavesFiles = false;
                        break;
                }
            });

            await AssertOneLine(lines, "Rule 4:");
        }

        [Test]
        [Arguments("Export All..")]
        [Arguments("Export All…")]
        [Arguments("Delete")]
        [Arguments("Add \\ Replace")]
        [Arguments("Select In Items")]
        [Arguments("Select in Items tab")]
        [Arguments("Export Tiledata")]
        [Arguments("Export Landtiles")]
        [Arguments("Export RadarColor")]
        public async Task Rule_5_wording(string text)
        {
            IReadOnlyList<string> lines = CheckWith(tab => tab.ExportAllItem.Text = text);

            await AssertOneLine(lines, "Rule 5:");
            await Assert.That(lines[0]).Contains(text);
        }

        [Test]
        [Arguments("Export All...")]
        [Arguments("Select in Items")]
        [Arguments("Select in TileData")]
        [Arguments("Remove Entry")]
        public async Task Rule_5_allows_the_current_wording(string text)
        {
            IReadOnlyList<string> lines = CheckWith(tab => tab.ExportAllItem.Text = text);

            await Assert.That(lines).IsEmpty();
        }

        [Test]
        [Arguments("unregistered")]
        [Arguments("stale")]
        public async Task Rule_6_key_text_matches_the_commands(string variant)
        {
            IReadOnlyList<string> lines = CheckWith(tab =>
            {
                switch (variant)
                {
                    case "unregistered":
                        tab.ExportAllItem.ShortcutKeyDisplayString = "Ctrl+K";
                        break;
                    case "stale":
                        tab.ExportItem.ShortcutKeyDisplayString = "Ctrl+X";
                        break;
                }
            });

            await AssertOneLine(lines, "Rule 6:");
            await Assert.That(lines[0]).Contains(variant == "unregistered" ? "ExportAllItem" : "ExportItem");
        }

        [Test]
        [Arguments("shortcut keys")]
        [Arguments("standard key")]
        public async Task Rule_7_standard_keys_and_no_shortcut_keys(string variant)
        {
            IReadOnlyList<string> lines = CheckWith(tab =>
            {
                switch (variant)
                {
                    case "shortcut keys":
                        tab.ExportAllItem.ShortcutKeys = Keys.Control | Keys.K;
                        break;
                    case "standard key":
                        AddStandardCommandWithKey(tab.Commands, StandardCommands.Rename, Keys.F4);
                        break;
                }
            });

            await AssertOneLine(lines, "Rule 7:");
        }

        [Test]
        [NotInParallel(TestAppData.StaticsKey)]
        public async Task Every_converted_tab_follows_the_conventions()
        {
            List<string> violations = WithSessionTabs(tabs => tabs.All
                .Where(tab => !_notYetConverted.Contains(tab.GetType().Name))
                .SelectMany(tab => TabConventions.Check(tab).Select(line => $"{tab.GetType().Name}: {line}"))
                .ToList());

            // Joined, so the failure lists every line rather than the first ten.
            await Assert.That(string.Join(Environment.NewLine, violations)).IsEmpty();
        }

        [Test]
        [NotInParallel(TestAppData.StaticsKey)]
        public async Task Allow_list_names_only_real_tabs()
        {
            List<string> names = WithSessionTabs(tabs => tabs.All.Select(tab => tab.GetType().Name).ToList());

            await Assert.That(names.Count).IsEqualTo(22);
            foreach (string name in _notYetConverted)
            {
                await Assert.That(names).Contains(name);
            }
        }

        private static async Task AssertOneLine(IReadOnlyList<string> lines, string rule)
        {
            await Assert.That(lines.Count).IsEqualTo(1).Because(string.Join(Environment.NewLine, lines));
            await Assert.That(lines[0]).StartsWith(rule);
        }

        private static IReadOnlyList<string> CheckWith(Action<CommandTab> breakRule)
        {
            return TestSession.RunOnSta(() =>
            {
                using CommandTab tab = new CommandTab();
                breakRule(tab);
                return TabConventions.Check(tab);
            });
        }

        /// <summary>A standard command whose key is not the standard one, which <see cref="TabCommandTable.Add"/> cannot make.</summary>
        private static void AddStandardCommandWithKey(TabCommandTable table, string id, Keys key)
        {
            TabCommand command = new TabCommand(id, StandardCommands.TextOf(id), key, StandardCommands.ScopeOf(id), () => { }, null,
                Array.Empty<ToolStripItem>(), true);
            FieldInfo commands = typeof(TabCommandTable).GetField("_commands", BindingFlags.NonPublic | BindingFlags.Instance)!;
            ((List<TabCommand>)commands.GetValue(table)!).Add(command);
        }

        /// <summary>Opens a session on an empty client, builds <see cref="MainForm"/> and reads its tabs.</summary>
        private static T WithSessionTabs<T>(Func<MainFormTabs, T> read)
        {
            using TestAppData appData = new TestAppData();
            AppPaths paths = new AppPaths(appData.Paths.AppDataPath, TestSession.AppOutputDirectory);
            string clientDirectory = appData.CreateDirectory("client");

            return TestSession.RunOnSta(() =>
            {
                using ServiceProvider provider = TestSession.CreateProvider(paths, clientDirectory, new CollectingSink(), out _);
                using IServiceScope scope = provider.CreateScope();
                TestSession.Open(provider, scope);
                scope.ServiceProvider.GetRequiredService<MainForm>();
                return read(scope.ServiceProvider.GetRequiredService<MainFormTabs>());
            });
        }

        /// <summary>
        /// The layout every tab shares: top strip with Misc and a right-aligned Save last, entry list with a context menu,
        /// detail panel with a button, status strip at the bottom.
        /// </summary>
        private class LayoutTab : UserControl
        {
            public LayoutTab()
            {
                ExportAllItem = new ToolStripMenuItem("Export All...") { Name = "ExportAllItem" };
                MiscButton = new ToolStripDropDownButton("Misc") { Name = "MiscButton" };
                MiscButton.DropDownItems.Add(ExportAllItem);
                SaveButton = new ToolStripButton("Save") { Name = "SaveButton", Alignment = ToolStripItemAlignment.Right };
                TopStrip = new ToolStrip { Name = "TopStrip", Dock = DockStyle.Top };
                TopStrip.Items.AddRange(new ToolStripItem[] { MiscButton, SaveButton });

                ExportItem = new ToolStripMenuItem("Export Image") { Name = "ExportItem" };
                RemoveItem = new ToolStripMenuItem("Remove") { Name = "RemoveItem" };
                EntryMenu = new ContextMenuStrip { Name = "EntryMenu" };
                EntryMenu.Items.AddRange(new ToolStripItem[] { ExportItem, RemoveItem });
                EntryList = new ListView { Name = "EntryList", Dock = DockStyle.Fill, ContextMenuStrip = EntryMenu };

                ApplyButton = new Button { Name = "ApplyButton", Text = "Apply" };
                DetailPanel = new Panel { Name = "DetailPanel", Dock = DockStyle.Right };
                DetailPanel.Controls.Add(ApplyButton);

                StatusStrip = new StatusStrip { Name = "StatusStrip", Dock = DockStyle.Bottom };
                StatusStrip.Items.Add(new ToolStripStatusLabel { Name = "MessageLabel" });

                Controls.Add(EntryList);
                Controls.Add(DetailPanel);
                Controls.Add(TopStrip);
                Controls.Add(StatusStrip);
            }

            public ToolStrip TopStrip { get; }
            public ToolStripDropDownButton MiscButton { get; }
            public ToolStripMenuItem ExportAllItem { get; }
            public ToolStripButton SaveButton { get; }
            public ContextMenuStrip EntryMenu { get; }
            public ToolStripMenuItem ExportItem { get; }
            public ToolStripMenuItem RemoveItem { get; }
            public ListView EntryList { get; }
            public Panel DetailPanel { get; }
            public Button ApplyButton { get; }
            public StatusStrip StatusStrip { get; }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    EntryMenu.Dispose();
                    StatusStrip.Dispose();
                }

                base.Dispose(disposing);
            }
        }

        /// <summary>The shared layout with its commands registered: follows every rule.</summary>
        private sealed class CommandTab : LayoutTab, ITabCommands
        {
            public CommandTab()
            {
                Commands = new TabCommandTable(() => EntryList.Focused);
                Commands.Add(StandardCommands.Save, () => { }, null, SaveButton);
                Commands.Add(StandardCommands.Export, () => { }, null, ExportItem);
                Commands.Add(StandardCommands.Remove, () => { }, null, RemoveItem);
            }

            public TabCommandTable Commands { get; }

            [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
            public bool SavesFiles { get; set; } = true;
        }
    }
}
