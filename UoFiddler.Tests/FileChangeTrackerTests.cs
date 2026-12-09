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
using System.Threading.Tasks;
using UoFiddler.Controls.Classes;

namespace UoFiddler.Tests
{
    /// <summary>
    /// <see cref="FileChangeTracker"/>: loaded and changed flags by key, and one <see cref="FileChangeTracker.Changed"/>
    /// event per flip of a changed flag.
    /// </summary>
    public class FileChangeTrackerTests
    {
        private static List<string> Record(FileChangeTracker tracker)
        {
            List<string> events = new List<string>();
            tracker.Changed += (_, e) => events.Add($"{e.Key}={e.IsChanged}");
            return events;
        }

        [Test]
        public async Task Starts_with_nothing_loaded_or_changed()
        {
            FileChangeTracker tracker = new FileChangeTracker();

            await Assert.That(tracker.IsLoaded(FileChangeTracker.Art)).IsFalse();
            await Assert.That(tracker.IsChanged(FileChangeTracker.Art)).IsFalse();
            await Assert.That(tracker.AnyChanged).IsFalse();
            await Assert.That(tracker.ChangedKeys).IsEmpty();
        }

        [Test]
        public async Task Raises_changed_once_per_flip()
        {
            FileChangeTracker tracker = new FileChangeTracker();
            List<string> events = Record(tracker);

            tracker.SetChanged(FileChangeTracker.Art, true);
            tracker.SetChanged(FileChangeTracker.Art, true);
            tracker.SetChanged(FileChangeTracker.Art, false);
            tracker.SetChanged(FileChangeTracker.Art, false);
            tracker.SetChanged(FileChangeTracker.Hues, false);

            await Assert.That(events).IsEquivalentTo(new[] { "Art=True", "Art=False" });
        }

        [Test]
        public async Task Loaded_flags_raise_no_event()
        {
            FileChangeTracker tracker = new FileChangeTracker();
            List<string> events = Record(tracker);

            tracker.SetLoaded(FileChangeTracker.TileData, true);

            await Assert.That(tracker.IsLoaded(FileChangeTracker.TileData)).IsTrue();
            await Assert.That(tracker.IsChanged(FileChangeTracker.TileData)).IsFalse();
            await Assert.That(events).IsEmpty();
        }

        [Test]
        public async Task Lists_changed_keys_in_a_fixed_order()
        {
            FileChangeTracker tracker = new FileChangeTracker();

            tracker.SetChanged(FileChangeTracker.TileGroups, true);
            tracker.SetChanged(FileChangeTracker.RadarColor, true);
            tracker.SetChanged(FileChangeTracker.Animations, true);

            await Assert.That(tracker.AnyChanged).IsTrue();
            await Assert.That(string.Join(",", tracker.ChangedKeys)).IsEqualTo("Animations,RadarColor,TileGroups");
        }

        [Test]
        public async Task Clear_raises_one_event_per_changed_key()
        {
            FileChangeTracker tracker = new FileChangeTracker();
            tracker.SetChanged(FileChangeTracker.Art, true);
            tracker.SetChanged(FileChangeTracker.Cliloc, true);
            List<string> events = Record(tracker);

            tracker.ClearChanged();

            await Assert.That(tracker.AnyChanged).IsFalse();
            await Assert.That(events).IsEquivalentTo(new[] { "Art=False", "CliLoc=False" });
        }

        [Test]
        public async Task Keeps_a_key_it_did_not_know()
        {
            FileChangeTracker tracker = new FileChangeTracker();
            List<string> events = Record(tracker);

            tracker.SetChanged("Custom", true);

            await Assert.That(tracker.IsChanged("Custom")).IsTrue();
            await Assert.That(tracker.IsChanged("Other")).IsFalse();
            await Assert.That(events).IsEquivalentTo(new[] { "Custom=True" });
        }
    }
}
