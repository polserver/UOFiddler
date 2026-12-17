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
using System.Threading.Tasks;
using System.Windows.Forms;
using UoFiddler.Controls.Classes.TabCommands;

namespace UoFiddler.Tests
{
    /// <summary><see cref="TabCommandTable"/> routing and <see cref="StandardCommands"/> keys.</summary>
    public class TabCommandTableTests
    {
        [Test]
        public async Task Standard_keys_are_the_spec_keys()
        {
            await Assert.That(StandardCommands.KeyOf(StandardCommands.Save)).IsEqualTo(Keys.Control | Keys.S);
            await Assert.That(StandardCommands.KeyOf(StandardCommands.FindName)).IsEqualTo(Keys.Control | Keys.F);
            await Assert.That(StandardCommands.KeyOf(StandardCommands.GoToIndex)).IsEqualTo(Keys.Control | Keys.G);
            await Assert.That(StandardCommands.KeyOf(StandardCommands.FindNext)).IsEqualTo(Keys.F3);
            await Assert.That(StandardCommands.KeyOf(StandardCommands.FindPrevious)).IsEqualTo(Keys.Shift | Keys.F3);
            await Assert.That(StandardCommands.KeyOf(StandardCommands.Export)).IsEqualTo(Keys.Control | Keys.E);
            await Assert.That(StandardCommands.KeyOf(StandardCommands.Remove)).IsEqualTo(Keys.Delete);
            await Assert.That(StandardCommands.KeyOf(StandardCommands.Rename)).IsEqualTo(Keys.F2);
            await Assert.That(StandardCommands.KeyOf(StandardCommands.Copy)).IsEqualTo(Keys.Control | Keys.C);
            await Assert.That(StandardCommands.KeyOf(StandardCommands.Paste)).IsEqualTo(Keys.Control | Keys.V);
            await Assert.That(StandardCommands.KeyOf(StandardCommands.PrimaryAction)).IsEqualTo(Keys.Enter);
        }

        [Test]
        public async Task Entry_list_commands_need_the_entry_list_focused()
        {
            bool focused = false;
            int removed = 0;
            int saved = 0;
            TabCommandTable table = new TabCommandTable(() => focused);
            table.Add(StandardCommands.Remove, () => removed++);
            table.Add(StandardCommands.Save, () => saved++);

            await Assert.That(table.TryRun(Keys.Delete)).IsFalse();
            await Assert.That(removed).IsEqualTo(0);
            await Assert.That(table.TryRun(Keys.Control | Keys.S)).IsTrue();
            focused = true;
            await Assert.That(table.TryRun(Keys.Delete)).IsTrue();
            await Assert.That(removed).IsEqualTo(1);
            await Assert.That(saved).IsEqualTo(1);
        }

        [Test]
        [Arguments(StandardCommands.Rename)]
        [Arguments(StandardCommands.Copy)]
        [Arguments(StandardCommands.Paste)]
        [Arguments(StandardCommands.PrimaryAction)]
        public async Task Other_entry_list_commands_need_the_entry_list_focused(string id)
        {
            bool focused = false;
            int runs = 0;
            TabCommandTable table = new TabCommandTable(() => focused);
            table.Add(id, () => runs++);
            Keys key = StandardCommands.KeyOf(id);

            await Assert.That(table.TryRun(key)).IsFalse();
            await Assert.That(runs).IsEqualTo(0);
            focused = true;
            await Assert.That(table.TryRun(key)).IsTrue();
            await Assert.That(runs).IsEqualTo(1);
        }

        [Test]
        public async Task Disabled_command_lets_the_key_through()
        {
            int runs = 0;
            TabCommandTable table = new TabCommandTable(() => true);
            table.Add(StandardCommands.Save, () => runs++, () => false);

            await Assert.That(table.TryRun(Keys.Control | Keys.S)).IsFalse();
            await Assert.That(runs).IsEqualTo(0);
        }

        [Test]
        public async Task Unknown_key_is_not_handled()
        {
            TabCommandTable table = new TabCommandTable(() => true);
            table.Add(StandardCommands.Save, () => { });

            await Assert.That(table.TryRun(Keys.F7)).IsFalse();
        }

        [Test]
        public async Task Key_text_is_written_on_menu_items_and_tooltips()
        {
            TabCommandTable table = new TabCommandTable(() => true);
            ToolStripMenuItem item = new ToolStripMenuItem();
            ToolStripButton button = new ToolStripButton { ToolTipText = "Save" };
            table.Add(StandardCommands.Remove, () => { }, null, item);
            table.Add(StandardCommands.Save, () => { }, null, button);

            await Assert.That(item.ShortcutKeyDisplayString).IsEqualTo("Del");
            await Assert.That(button.ToolTipText).IsEqualTo("Save (Ctrl+S)");
        }

        [Test]
        public async Task Second_command_on_a_taken_key_throws()
        {
            TabCommandTable table = new TabCommandTable(() => true);
            table.Add(StandardCommands.Remove, () => { });

            await Assert.That(() => table.AddCustom("Stop", "Stop", Keys.Delete, TabCommandScope.Tab, () => { }))
                .Throws<InvalidOperationException>();
        }

        [Test]
        public async Task Custom_commands_are_not_standard()
        {
            TabCommandTable table = new TabCommandTable(() => true);
            int stopped = 0;
            TabCommand stop = table.AddCustom("Stop", "Stop playing", Keys.Escape, TabCommandScope.Tab, () => stopped++);
            TabCommand save = table.Add(StandardCommands.Save, () => { });

            await Assert.That(stop.IsStandard).IsFalse();
            await Assert.That(save.IsStandard).IsTrue();
            await Assert.That(table.TryRun(Keys.Escape)).IsTrue();
            await Assert.That(stopped).IsEqualTo(1);
            await Assert.That(table.Commands.Count).IsEqualTo(2);
        }

        [Test]
        public async Task Key_text_formats()
        {
            await Assert.That(StandardCommands.KeyText(Keys.Control | Keys.S)).IsEqualTo("Ctrl+S");
            await Assert.That(StandardCommands.KeyText(Keys.Shift | Keys.F3)).IsEqualTo("Shift+F3");
            await Assert.That(StandardCommands.KeyText(Keys.Delete)).IsEqualTo("Del");
            await Assert.That(StandardCommands.KeyText(Keys.Enter)).IsEqualTo("Enter");
            await Assert.That(StandardCommands.KeyText(Keys.Control | Keys.D0)).IsEqualTo("Ctrl+0");
            await Assert.That(StandardCommands.KeyText(Keys.Escape)).IsEqualTo("Esc");
            await Assert.That(StandardCommands.KeyText(Keys.Shift | Keys.Oemplus)).IsEqualTo("+");
            await Assert.That(StandardCommands.KeyText(Keys.Add)).IsEqualTo("Num +");
            await Assert.That(StandardCommands.KeyText(Keys.OemMinus)).IsEqualTo("-");
            await Assert.That(StandardCommands.KeyText(Keys.Subtract)).IsEqualTo("Num -");
            await Assert.That(StandardCommands.KeyText(Keys.Control | Keys.Oemplus)).IsEqualTo("Ctrl++");
            await Assert.That(StandardCommands.KeyText(Keys.Control | Keys.NumPad0)).IsEqualTo("Ctrl+Num 0");
            await Assert.That(StandardCommands.KeyText(Keys.NumPad7)).IsEqualTo("Num 7");
        }
    }
}
