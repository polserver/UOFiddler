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
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.TabCommands;

namespace UoFiddler.Tests
{
    /// <summary><see cref="SaveButtonState"/> and the per-tab export format of <see cref="UiMemory"/>.</summary>
    public class SaveButtonStateTests
    {
        [Test]
        public async Task Save_item_follows_the_change_flags()
        {
            (string, bool, string, bool, string, bool, string, bool) facts = RunOnSta(() =>
            {
                FileChangeTracker changes = new FileChangeTracker();
                using (ToolStrip strip = new ToolStrip())
                {
                    ToolStripButton item = new ToolStripButton("Save");
                    strip.Items.Add(item);

                    IDisposable binding = SaveButtonState.Bind(item, changes, FileChangeTracker.Art, FileChangeTracker.TileData);
                    string initial = item.Text;
                    bool initialBold = item.Font.Bold;

                    changes.SetChanged(FileChangeTracker.TileData, true);
                    string changed = item.Text;
                    bool changedBold = item.Font.Bold;

                    changes.SetChanged(FileChangeTracker.TileData, false);
                    string saved = item.Text;
                    bool savedBold = item.Font.Bold;

                    binding.Dispose();
                    changes.SetChanged(FileChangeTracker.Art, true);
                    return (initial, initialBold, changed, changedBold, saved, savedBold, item.Text, item.Font.Bold);
                }
            });

            await Assert.That(facts.Item1).IsEqualTo("Save");
            await Assert.That(facts.Item2).IsFalse();
            await Assert.That(facts.Item3).IsEqualTo("Save *");
            await Assert.That(facts.Item4).IsTrue();
            await Assert.That(facts.Item5).IsEqualTo("Save");
            await Assert.That(facts.Item6).IsFalse();
            await Assert.That(facts.Item7).IsEqualTo("Save");
            await Assert.That(facts.Item8).IsFalse();
        }

        [Test]
        public async Task Other_keys_leave_the_save_item_alone()
        {
            string text = RunOnSta(() =>
            {
                FileChangeTracker changes = new FileChangeTracker();
                ToolStripButton item = new ToolStripButton("Save");
                using (SaveButtonState.Bind(item, changes, FileChangeTracker.Art) as IDisposable)
                {
                    changes.SetChanged(FileChangeTracker.Hues, true);
                    return item.Text;
                }
            });

            await Assert.That(text).IsEqualTo("Save");
        }

        [Test]
        public async Task Save_is_skipped_with_a_message_only_when_no_bound_key_is_changed()
        {
            (bool, bool, string, bool, bool, string) facts = RunOnSta(() =>
            {
                FileChangeTracker changes = new FileChangeTracker();
                using (StatusStrip strip = new StatusStrip())
                using (ToolStrip toolStrip = new ToolStrip())
                {
                    ToolStripStatusLabel message = new ToolStripStatusLabel();
                    strip.Items.Add(message);
                    TabStatusLine status = new TabStatusLine(strip, message);
                    ToolStripButton item = new ToolStripButton("Save");
                    toolStrip.Items.Add(item);

                    using (SaveButtonState.Binding binding = SaveButtonState.Bind(item, changes, FileChangeTracker.Art, FileChangeTracker.TileData))
                    {
                        bool unchangedHas = binding.HasChanges;
                        bool unchangedSkip = binding.SkipUnchanged(status);
                        string unchangedText = message.Text;

                        message.Text = string.Empty;
                        changes.SetChanged(FileChangeTracker.Hues, true);
                        changes.SetChanged(FileChangeTracker.TileData, true);
                        bool changedHas = binding.HasChanges;
                        bool changedSkip = binding.SkipUnchanged(status);
                        return (unchangedHas, unchangedSkip, unchangedText, changedHas, changedSkip, message.Text);
                    }
                }
            });

            await Assert.That(facts.Item1).IsFalse();
            await Assert.That(facts.Item2).IsTrue();
            await Assert.That(facts.Item3).IsEqualTo("No changes to save.");
            await Assert.That(facts.Item4).IsTrue();
            await Assert.That(facts.Item5).IsFalse();
            await Assert.That(facts.Item6).IsEqualTo(string.Empty);
        }

        [Test]
        public async Task Export_format_defaults_to_png_and_is_remembered_per_tab()
        {
            UiMemory memory = new UiMemory();

            await Assert.That(memory.GetExportFormat("Items")).IsEqualTo("png");
            memory.SetExportFormat("Items", "bmp");
            await Assert.That(memory.GetExportFormat("Items")).IsEqualTo("bmp");
            await Assert.That(memory.GetExportFormat("Gumps")).IsEqualTo("png");
        }

        private static T RunOnSta<T>(Func<T> action)
        {
            T result = default;
            ExceptionDispatchInfo error = null;
            Thread thread = new Thread(() =>
            {
                try
                {
                    result = action();
                }
                catch (Exception ex)
                {
                    error = ExceptionDispatchInfo.Capture(ex);
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            error?.Throw();
            return result;
        }
    }
}
