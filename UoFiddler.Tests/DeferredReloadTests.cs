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

namespace UoFiddler.Tests
{
    /// <summary>
    /// <see cref="DeferredReload"/>: a shown control reloads at once, a hidden one once when next shown or flushed,
    /// a disposed one never. The controls are created without a window on screen.
    /// </summary>
    public class DeferredReloadTests
    {
        [Test]
        public async Task A_shown_control_reloads_at_once()
        {
            (int Count, bool Pending) result = RunOnSta(() =>
            {
                using Control control = new Control();
                control.CreateControl();
                int count = 0;
                DeferredReload reload = new DeferredReload(control, () => count++);

                reload.Request();
                return (count, reload.IsPending);
            });

            await Assert.That(result.Count).IsEqualTo(1);
            await Assert.That(result.Pending).IsFalse();
        }

        [Test]
        public async Task Requests_while_hidden_run_once_when_shown()
        {
            (int WhileHidden, bool Pending, int Shown, int ShownAgain) result = RunOnSta(() =>
            {
                using Control control = new Control();
                control.CreateControl();
                control.Visible = false;
                int count = 0;
                DeferredReload reload = new DeferredReload(control, () => count++);

                reload.Request();
                reload.Request();
                int whileHidden = count;
                bool pending = reload.IsPending;

                control.Visible = true;
                int shown = count;

                control.Visible = false;
                control.Visible = true;
                return (whileHidden, pending, shown, count);
            });

            await Assert.That(result.WhileHidden).IsEqualTo(0);
            await Assert.That(result.Pending).IsTrue();
            await Assert.That(result.Shown).IsEqualTo(1);
            await Assert.That(result.ShownAgain).IsEqualTo(1);
        }

        [Test]
        public async Task A_hidden_parent_holds_the_reload_until_it_is_shown()
        {
            (int WhileHidden, int Shown, bool Pending) result = RunOnSta(() =>
            {
                using Panel parent = new Panel();
                Control child = new Control();
                parent.Controls.Add(child);
                parent.CreateControl();
                parent.Visible = false;
                int count = 0;
                DeferredReload reload = new DeferredReload(child, () => count++);

                reload.Request();
                int whileHidden = count;

                parent.Visible = true;
                return (whileHidden, count, reload.IsPending);
            });

            await Assert.That(result.WhileHidden).IsEqualTo(0);
            await Assert.That(result.Shown).IsEqualTo(1);
            await Assert.That(result.Pending).IsFalse();
        }

        [Test]
        public async Task A_tab_page_not_in_front_reloads_when_selected()
        {
            (int WhileHidden, int Selected, int Reselected) result = RunOnSta(() =>
            {
                using TabControl tabs = new TabControl();
                TabPage first = new TabPage("first");
                TabPage second = new TabPage("second");
                Control content = new Control { Dock = DockStyle.Fill };
                second.Controls.Add(content);
                tabs.TabPages.Add(first);
                tabs.TabPages.Add(second);
                tabs.CreateControl();
                tabs.SelectedTab = second;
                tabs.SelectedTab = first;

                int count = 0;
                DeferredReload reload = new DeferredReload(content, () => count++);

                reload.Request();
                int whileHidden = count;

                tabs.SelectedTab = second;
                int selected = count;

                tabs.SelectedTab = first;
                tabs.SelectedTab = second;
                return (whileHidden, selected, count);
            });

            await Assert.That(result.WhileHidden).IsEqualTo(0);
            await Assert.That(result.Selected).IsEqualTo(1);
            await Assert.That(result.Reselected).IsEqualTo(1);
        }

        [Test]
        public async Task Flush_runs_a_pending_reload_and_nothing_else()
        {
            (bool Idle, bool Flushed, int Count, bool Again, int CountAfterShow) result = RunOnSta(() =>
            {
                using Control control = new Control();
                control.CreateControl();
                control.Visible = false;
                int count = 0;
                DeferredReload reload = new DeferredReload(control, () => count++);

                bool idle = reload.Flush();
                reload.Request();
                bool flushed = reload.Flush();
                int afterFlush = count;
                bool again = reload.Flush();

                control.Visible = true;
                return (idle, flushed, afterFlush, again, count);
            });

            await Assert.That(result.Idle).IsFalse();
            await Assert.That(result.Flushed).IsTrue();
            await Assert.That(result.Count).IsEqualTo(1);
            await Assert.That(result.Again).IsFalse();
            await Assert.That(result.CountAfterShow).IsEqualTo(1);
        }

        [Test]
        public async Task The_reload_sees_the_control_as_current()
        {
            bool pendingDuringReload = RunOnSta(() =>
            {
                using Control control = new Control();
                control.CreateControl();
                control.Visible = false;
                bool seen = true;
                DeferredReload reload = null;
                reload = new DeferredReload(control, () => seen = reload.IsPending);

                reload.Request();
                control.Visible = true;
                return seen;
            });

            await Assert.That(pendingDuringReload).IsFalse();
        }

        [Test]
        public async Task A_control_never_shown_reloads_once_on_first_show()
        {
            (bool Pending, int BeforeShow, int Shown) result = RunOnSta(() =>
            {
                using Panel parent = new Panel { Visible = false };
                Control child = new Control();
                parent.Controls.Add(child);
                int count = 0;
                DeferredReload reload = new DeferredReload(child, () => count++);

                // No handle yet: the reload waits.
                reload.Request();
                reload.Request();
                bool pending = reload.IsPending;
                int beforeShow = count;

                parent.CreateControl();
                parent.Visible = true;
                return (pending, beforeShow, count);
            });

            await Assert.That(result.Pending).IsTrue();
            await Assert.That(result.BeforeShow).IsEqualTo(0);
            await Assert.That(result.Shown).IsEqualTo(1);
        }

        [Test]
        public async Task A_disposed_control_never_reloads()
        {
            (int Count, bool Pending, bool Flushed) result = RunOnSta(() =>
            {
                Panel parent = new Panel();
                Control child = new Control();
                parent.Controls.Add(child);
                parent.CreateControl();
                parent.Visible = false;
                int count = 0;
                DeferredReload reload = new DeferredReload(child, () => count++);

                reload.Request();
                parent.Dispose();

                reload.Request();
                bool flushed = reload.Flush();
                return (count, reload.IsPending, flushed);
            });

            await Assert.That(result.Count).IsEqualTo(0);
            await Assert.That(result.Pending).IsFalse();
            await Assert.That(result.Flushed).IsFalse();
        }

        [Test]
        public async Task Null_arguments_throw()
        {
            await Assert.That(() => new DeferredReload(null, () => { })).Throws<ArgumentNullException>();
            await Assert.That(() => RunOnSta(() =>
            {
                using Control control = new Control();
                return new DeferredReload(control, null);
            })).Throws<ArgumentNullException>();
        }

        /// <summary>
        /// Runs <paramref name="action"/> on a new STA thread, as WinForms needs, and rethrows what it threw.
        /// </summary>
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
