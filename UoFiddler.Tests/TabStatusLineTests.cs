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
using System.IO;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using UoFiddler.Controls.Classes.TabCommands;

namespace UoFiddler.Tests
{
    /// <summary><see cref="TabStatusLine"/> and the <see cref="SaveFeedback"/> wording.</summary>
    public class TabStatusLineTests
    {
        [Test]
        public async Task Format_id_is_hex_then_decimal()
        {
            await Assert.That(TabStatusLine.FormatId(0x0EED)).IsEqualTo("0x0EED (3821)");
            await Assert.That(TabStatusLine.FormatId(0)).IsEqualTo("0x0000 (0)");
            await Assert.That(TabStatusLine.FormatId(0x12345)).IsEqualTo("0x12345 (74565)");
        }

        [Test]
        public async Task Saved_message_is_a_link_to_the_folder()
        {
            (string Text, bool IsLink, string Opened) facts = RunOnSta(() =>
            {
                string opened = null;
                using (StatusStrip strip = new StatusStrip())
                {
                    ToolStripStatusLabel label = new ToolStripStatusLabel();
                    strip.Items.Add(label);
                    TabStatusLine status = new TabStatusLine(strip, label, null, folder => opened = folder);

                    status.ShowSaved(@"C:\out\Item 0x0EED.png");
                    string text = label.Text;
                    bool isLink = label.IsLink;
                    label.PerformClick();
                    return (text, isLink, opened);
                }
            });

            await Assert.That(facts.Text).IsEqualTo(@"Saved to C:\out\Item 0x0EED.png");
            await Assert.That(facts.IsLink).IsTrue();
            await Assert.That(facts.Opened).IsEqualTo(@"C:\out");
        }

        [Test]
        public async Task Clicking_the_link_for_a_missing_folder_does_not_throw()
        {
            string path = Path.Combine(Path.GetTempPath(), "UoFiddlerMissing-" + Guid.NewGuid().ToString("N"), "Item.png");

            string text = RunOnSta(() =>
            {
                using (StatusStrip strip = new StatusStrip())
                {
                    ToolStripStatusLabel label = new ToolStripStatusLabel();
                    strip.Items.Add(label);
                    TabStatusLine status = new TabStatusLine(strip, label);

                    status.ShowSaved(path);
                    label.PerformClick();
                    return label.Text;
                }
            });

            await Assert.That(text).IsEqualTo("Saved to " + path);
        }

        [Test]
        public async Task Clear_message_removes_the_saved_text()
        {
            (string Text, bool IsLink, string Opened) facts = RunOnSta(() =>
            {
                string opened = null;
                using (StatusStrip strip = new StatusStrip())
                {
                    ToolStripStatusLabel label = new ToolStripStatusLabel();
                    strip.Items.Add(label);
                    TabStatusLine status = new TabStatusLine(strip, label, null, folder => opened = folder);

                    status.ShowSaved(@"C:\out\Item.png");
                    status.ClearMessage();
                    label.PerformClick();
                    return (label.Text, label.IsLink, opened);
                }
            });

            await Assert.That(facts.Text).IsEqualTo(string.Empty);
            await Assert.That(facts.IsLink).IsFalse();
            await Assert.That(facts.Opened).IsNull();
        }

        [Test]
        public async Task Progress_is_hidden_until_shown()
        {
            (bool Initial, bool Shown, int Value, int Maximum, bool Hidden) facts = RunOnSta(() =>
            {
                using (StatusStrip strip = new StatusStrip())
                {
                    ToolStripStatusLabel label = new ToolStripStatusLabel();
                    ToolStripProgressBar bar = new ToolStripProgressBar { Visible = false };
                    strip.Items.Add(label);
                    strip.Items.Add(bar);
                    TabStatusLine status = new TabStatusLine(strip, label, bar);

                    bool initial = bar.Available;
                    status.ShowProgress(3, 10);
                    bool shown = bar.Available;
                    int value = bar.Value;
                    int maximum = bar.Maximum;
                    status.HideProgress();
                    return (initial, shown, value, maximum, !bar.Available);
                }
            });

            await Assert.That(facts.Initial).IsFalse();
            await Assert.That(facts.Shown).IsTrue();
            await Assert.That(facts.Value).IsEqualTo(3);
            await Assert.That(facts.Maximum).IsEqualTo(10);
            await Assert.That(facts.Hidden).IsTrue();
        }

        [Test]
        public async Task Wording()
        {
            await Assert.That(SaveFeedback.OneFile).IsEqualTo("File saved successfully.");
            await Assert.That(SaveFeedback.ManyFiles(12)).IsEqualTo("12 files saved successfully.");
            await Assert.That(SaveFeedback.NoFiles).IsEqualTo("No files were saved.");
        }

        [Test]
        public async Task Saved_message_follows_the_file_count()
        {
            await Assert.That(SaveFeedback.SavedMessage(0)).IsEqualTo(SaveFeedback.NoFiles);
            await Assert.That(SaveFeedback.SavedMessage(-1)).IsEqualTo(SaveFeedback.NoFiles);
            await Assert.That(SaveFeedback.SavedMessage(1)).IsEqualTo(SaveFeedback.OneFile);
            await Assert.That(SaveFeedback.SavedMessage(3)).IsEqualTo(SaveFeedback.ManyFiles(3));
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
