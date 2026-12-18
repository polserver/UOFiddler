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
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using UoFiddler.Controls.Classes.TabCommands;

namespace UoFiddler.Tests
{
    /// <summary>
    /// The layout, wording and key rules every tab follows. <see cref="Check"/> walks the tab's controls, its strips,
    /// its context menus and every drop-down item under them.
    /// </summary>
    internal static class TabConventions
    {
        private static readonly HashSet<string> _retiredTexts = new HashSet<string>(StringComparer.Ordinal)
        {
            "Save File", "Save Changes", "Save changes", "Save Tiledata", "Extract", "extract Image..", "Extract Character",
            "Export all..", "Export All Image", "Export all sounds", "Export To CSV", "Import From CSV", "Delete", "Delete Entry",
            "Remove Group", "Insert/Replace", "Add \\ Replace", "Replace With..", "Show free slots", "Find next free slot"
        };

        private static readonly string[] _retiredParts = { "Tiledata", "Landtiles", "RadarColor" };

        /// <summary>One line per violation, starting with "Rule n:"; empty when the tab follows the rules.</summary>
        public static IReadOnlyList<string> Check(Control tab)
        {
            ArgumentNullException.ThrowIfNull(tab);

            List<string> lines = new List<string>();
            List<Control> controls = Descendants(tab).ToList();
            List<ToolStrip> strips = controls.OfType<ToolStrip>().ToList();
            List<ToolStripItem> items = Items(strips.Concat(ContextMenus(tab, controls))).ToList();
            List<Button> buttons = controls.OfType<Button>().ToList();
            ITabCommands commands = tab as ITabCommands;

            if (commands == null)
            {
                lines.Add($"Rule 1: {tab.GetType().Name} does not implement ITabCommands");
            }

            List<ToolStrip> topStrips = CheckStrips(tab, strips, lines);
            CheckStatusStrip(tab, strips, lines);
            if (commands != null)
            {
                CheckSave(commands.SavesFiles, topStrips, items, buttons, lines);
            }

            CheckWording(items, buttons, lines);
            CheckKeys(commands?.Commands.Commands ?? Array.Empty<TabCommand>(), items, lines);
            return lines;
        }

        /// <summary>Rule 2. Returns the strips docked at the top of the tab.</summary>
        private static List<ToolStrip> CheckStrips(Control tab, List<ToolStrip> strips, List<string> lines)
        {
            List<ToolStrip> plain = strips.Where(strip => strip is not StatusStrip).ToList();
            List<ToolStrip> top = plain.Where(strip => ReferenceEquals(strip.Parent, tab) && strip.Dock == DockStyle.Top).ToList();
            if (top.Count != 1)
            {
                string names = string.Join(", ", top.Select(Describe));
                lines.Add($"Rule 2: {top.Count} strips docked at the top of the tab, expected exactly one{(top.Count > 1 ? $" ({names})" : string.Empty)}");
            }

            // The look every tab's strip has; checked only when the tab has its one strip.
            foreach (ToolStrip strip in top.Count == 1 ? top : new List<ToolStrip>())
            {
                if (strip.RenderMode != ToolStripRenderMode.System)
                {
                    lines.Add($"Rule 2: top strip {Describe(strip)} has RenderMode {strip.RenderMode}, expected System");
                }

                if (strip.GripStyle != ToolStripGripStyle.Hidden)
                {
                    lines.Add($"Rule 2: top strip {Describe(strip)} shows its grip, expected GripStyle Hidden");
                }
            }

            foreach (ToolStrip strip in plain.Except(top))
            {
                lines.Add($"Rule 2: extra strip {Describe(strip)} in {Describe(strip.Parent)}; the tab has only its top strip");
            }

            return top;
        }

        /// <summary>Rule 3.</summary>
        private static void CheckStatusStrip(Control tab, List<ToolStrip> strips, List<string> lines)
        {
            List<StatusStrip> status = strips.OfType<StatusStrip>().ToList();
            if (status.Count != 1)
            {
                lines.Add($"Rule 3: {status.Count} status strips, expected exactly one");
                return;
            }

            StatusStrip strip = status[0];
            if (!ReferenceEquals(strip.Parent, tab))
            {
                lines.Add($"Rule 3: status strip {Describe(strip)} is in {Describe(strip.Parent)}, not directly on the tab");
            }

            if (strip.Dock != DockStyle.Bottom)
            {
                lines.Add($"Rule 3: status strip {Describe(strip)} is docked {strip.Dock}, expected Bottom");
            }
        }

        /// <summary>
        /// Rule 4. The Save item is looked for in every top strip, so a second top strip (rule 2) does not hide it.
        /// Status labels are left out: their text is feedback such as "Saved to ...", not a command.
        /// </summary>
        private static void CheckSave(bool savesFiles, List<ToolStrip> topStrips, List<ToolStripItem> items, List<Button> buttons, List<string> lines)
        {
            List<ToolStripItem> saveItems = items.Where(item => item is not ToolStripStatusLabel && IsCommandText(item) && StartsWithSave(item.Text)).ToList();
            List<Button> saveButtons = buttons.Where(button => StartsWithSave(button.Text)).ToList();

            if (!savesFiles)
            {
                foreach (ToolStripItem item in saveItems)
                {
                    lines.Add($"Rule 4: {Describe(item)} on a tab whose SavesFiles is false");
                }

                foreach (Button button in saveButtons)
                {
                    lines.Add($"Rule 4: {Describe(button)} on a tab whose SavesFiles is false");
                }

                return;
            }

            ToolStripItem save = topStrips.SelectMany(strip => strip.Items.Cast<ToolStripItem>()).LastOrDefault(item => IsSaveText(item.Text));
            if (save == null)
            {
                lines.Add("Rule 4: no 'Save' item in the top strip");
            }
            else
            {
                ToolStrip owner = save.Owner;
                if (!ReferenceEquals(owner.Items[owner.Items.Count - 1], save))
                {
                    lines.Add($"Rule 4: {Describe(save)} is not the last item of the top strip");
                }

                if (save.Alignment != ToolStripItemAlignment.Right)
                {
                    lines.Add($"Rule 4: {Describe(save)} has Alignment {save.Alignment}, expected Right");
                }
            }

            foreach (ToolStripItem item in saveItems.Where(item => !ReferenceEquals(item, save)))
            {
                lines.Add($"Rule 4: extra {Describe(item)}; Save is only the last item of the top strip");
            }

            foreach (Button button in saveButtons)
            {
                lines.Add($"Rule 4: extra {Describe(button)}; Save is only the last item of the top strip");
            }
        }

        /// <summary>Rule 5: one line per item or button, naming every reason its text breaks.</summary>
        private static void CheckWording(List<ToolStripItem> items, List<Button> buttons, List<string> lines)
        {
            foreach (ToolStripItem item in items.Where(IsCommandText))
            {
                AddWording(Describe(item), item.Text, lines);
                if (item is ToolStripDropDownItem { HasDropDownItems: true } && item.Text != null && item.Text.EndsWith("...", StringComparison.Ordinal))
                {
                    lines.Add($"Rule 5: wording of {Describe(item)}: '...' on a submenu parent (dots only when choosing the item opens a dialog)");
                }
            }

            foreach (Button button in buttons)
            {
                AddWording(Describe(button), button.Text, lines);
            }
        }

        private static void AddWording(string description, string text, List<string> lines)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            List<string> reasons = new List<string>();
            if (HasTwoDots(text))
            {
                reasons.Add("'..' (use '...' when a dialog follows)");
            }

            if (text.Contains('…'))
            {
                reasons.Add("'…' (use three ASCII dots)");
            }

            if (_retiredTexts.Contains(text))
            {
                reasons.Add("retired text");
            }

            if (text.StartsWith("Select In", StringComparison.Ordinal))
            {
                reasons.Add("'Select In' (use 'Select in')");
            }

            if (text.StartsWith("Select in", StringComparison.Ordinal) && text.EndsWith(" tab", StringComparison.Ordinal))
            {
                reasons.Add("trailing ' tab'");
            }

            foreach (string part in _retiredParts.Where(part => text.Contains(part, StringComparison.Ordinal)))
            {
                reasons.Add($"'{part}'");
            }

            if (reasons.Count > 0)
            {
                lines.Add($"Rule 5: wording of {description}: {string.Join(", ", reasons)}");
            }
        }

        /// <summary>Rules 6 and 7.</summary>
        private static void CheckKeys(IReadOnlyList<TabCommand> commands, List<ToolStripItem> items, List<string> lines)
        {
            HashSet<ToolStripItem> commandItems = new HashSet<ToolStripItem>(commands.SelectMany(command => command.Items));
            foreach (ToolStripMenuItem item in items.OfType<ToolStripMenuItem>())
            {
                if (!string.IsNullOrEmpty(item.ShortcutKeyDisplayString) && !commandItems.Contains(item))
                {
                    lines.Add($"Rule 6: {Describe(item)} shows key '{item.ShortcutKeyDisplayString}' but belongs to no command");
                }
            }

            foreach (TabCommand command in commands.Where(command => command.Key != Keys.None))
            {
                string expected = StandardCommands.KeyText(command.Key);
                foreach (ToolStripMenuItem item in command.Items.OfType<ToolStripMenuItem>().Where(item => item.ShortcutKeyDisplayString != expected))
                {
                    lines.Add($"Rule 6: {Describe(item)} of command '{command.Id}' shows key '{item.ShortcutKeyDisplayString}', expected '{expected}'");
                }
            }

            foreach (TabCommand command in commands.Where(command => command.IsStandard))
            {
                Keys standard = StandardCommands.KeyOf(command.Id);
                if (command.Key != standard)
                {
                    lines.Add($"Rule 7: standard command '{command.Id}' has key '{StandardCommands.KeyText(command.Key)}', expected '{StandardCommands.KeyText(standard)}'");
                }
            }

            foreach (ToolStripMenuItem item in items.OfType<ToolStripMenuItem>().Where(item => item.ShortcutKeys != Keys.None))
            {
                lines.Add($"Rule 7: {Describe(item)} sets ShortcutKeys {StandardCommands.KeyText(item.ShortcutKeys)}; keys are routed by the tab's command table");
            }
        }

        private static bool IsSaveText(string text) => text == "Save" || text == "Save *";

        private static bool StartsWithSave(string text) => text != null && text.StartsWith("Save", StringComparison.Ordinal);

        /// <summary>Hosted text boxes and combos hold user input, not wording.</summary>
        private static bool IsCommandText(ToolStripItem item) => item is not ToolStripControlHost;

        /// <summary>A run of exactly two dots; three are allowed.</summary>
        private static bool HasTwoDots(string text)
        {
            int run = 0;
            for (int i = 0; i <= text.Length; i++)
            {
                if (i < text.Length && text[i] == '.')
                {
                    run++;
                    continue;
                }

                if (run == 2)
                {
                    return true;
                }

                run = 0;
            }

            return false;
        }

        private static IEnumerable<Control> Descendants(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                yield return child;
                foreach (Control descendant in Descendants(child))
                {
                    yield return descendant;
                }
            }
        }

        /// <summary>
        /// Context menus set on any control under the tab, and those the tab keeps in fields (the designer's), which
        /// code may assign or show later.
        /// </summary>
        private static IEnumerable<ContextMenuStrip> ContextMenus(Control tab, List<Control> controls)
        {
            HashSet<ContextMenuStrip> menus = new HashSet<ContextMenuStrip>();
            foreach (Control control in controls.Prepend(tab))
            {
                if (control.ContextMenuStrip != null)
                {
                    menus.Add(control.ContextMenuStrip);
                }
            }

            for (Type type = tab.GetType(); type != null && type != typeof(UserControl) && type != typeof(Control); type = type.BaseType)
            {
                foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (typeof(ContextMenuStrip).IsAssignableFrom(field.FieldType) && field.GetValue(tab) is ContextMenuStrip menu)
                    {
                        menus.Add(menu);
                    }
                }
            }

            return menus;
        }

        /// <summary>Every item of the strips and, recursively, of their drop-downs; each once.</summary>
        private static IEnumerable<ToolStripItem> Items(IEnumerable<ToolStrip> strips)
        {
            HashSet<ToolStripItem> seen = new HashSet<ToolStripItem>();
            Stack<ToolStripItem> pending = new Stack<ToolStripItem>();
            foreach (ToolStrip strip in strips)
            {
                foreach (ToolStripItem item in strip.Items.Cast<ToolStripItem>().Reverse())
                {
                    pending.Push(item);
                }

                while (pending.Count > 0)
                {
                    ToolStripItem item = pending.Pop();
                    if (!seen.Add(item))
                    {
                        continue;
                    }

                    yield return item;
                    if (item is ToolStripDropDownItem dropDown && dropDown.HasDropDown)
                    {
                        foreach (ToolStripItem child in dropDown.DropDownItems.Cast<ToolStripItem>().Reverse())
                        {
                            pending.Push(child);
                        }
                    }
                }
            }
        }

        private static string Describe(ToolStripItem item)
        {
            return string.IsNullOrEmpty(item.Name) ? $"item '{item.Text}'" : $"item '{item.Text}' ({item.Name})";
        }

        private static string Describe(Control control)
        {
            if (control == null)
            {
                return "nothing";
            }

            string name = string.IsNullOrEmpty(control.Name) ? control.GetType().Name : control.Name;
            return control is Button ? $"button '{control.Text}' ({name})" : name;
        }
    }
}
