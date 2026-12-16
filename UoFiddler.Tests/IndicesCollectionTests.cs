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
using UoFiddler.Controls.UserControls.TileView;

namespace UoFiddler.Tests
{
    /// <summary>
    /// The tile view's selected indices: list order and duplicates as before, O(1) membership, and one
    /// notification per bulk change.
    /// </summary>
    public class IndicesCollectionTests
    {
        private static string Text(IEnumerable<int> values) => string.Join(",", values);

        private static List<IndicesCollection.NotifyCollectionChangedEventArgs> Record(IndicesCollection indices)
        {
            List<IndicesCollection.NotifyCollectionChangedEventArgs> events = new List<IndicesCollection.NotifyCollectionChangedEventArgs>();
            indices.CollectionChanged += (_, e) => events.Add(e);
            return events;
        }

        [Test]
        public async Task Keeps_insertion_order()
        {
            IndicesCollection indices = new IndicesCollection { 7, 2, 9 };
            indices.Insert(1, 4);

            await Assert.That(Text(indices.ToList())).IsEqualTo(Text(new[] { 7, 4, 2, 9 }));
            await Assert.That(indices[0]).IsEqualTo(7);
            await Assert.That(indices.IndexOf(2)).IsEqualTo(2);
            await Assert.That(indices.IndexOf(5)).IsEqualTo(-1);
        }

        [Test]
        public async Task Keeps_duplicates_until_each_is_removed()
        {
            IndicesCollection indices = new IndicesCollection { 3, 5, 3 };

            await Assert.That(indices.Count).IsEqualTo(3);
            await Assert.That(indices.Remove(3)).IsTrue();
            await Assert.That(indices.Contains(3)).IsTrue();
            await Assert.That(Text(indices.ToList())).IsEqualTo(Text(new[] { 5, 3 }));
            await Assert.That(indices.Remove(3)).IsTrue();
            await Assert.That(indices.Contains(3)).IsFalse();
            await Assert.That(indices.Remove(3)).IsFalse();
        }

        [Test]
        public async Task Indexer_set_replaces_membership()
        {
            IndicesCollection indices = new IndicesCollection { 1, 2 };
            indices[0] = 8;

            await Assert.That(indices.Contains(1)).IsFalse();
            await Assert.That(indices.Contains(8)).IsTrue();

            indices.RemoveAt(0);
            await Assert.That(indices.Contains(8)).IsFalse();
        }

        [Test]
        public async Task AddRange_raises_one_event_with_every_index_in_order()
        {
            IndicesCollection indices = new IndicesCollection { 1 };
            List<IndicesCollection.NotifyCollectionChangedEventArgs> events = Record(indices);

            indices.AddRange(Enumerable.Range(10, 1000));

            await Assert.That(events.Count).IsEqualTo(1);
            await Assert.That(events[0].Action).IsEqualTo(IndicesCollection.NotifyCollectionChangedAction.Add);
            await Assert.That(Text(events[0].ItemsChanged)).IsEqualTo(Text(Enumerable.Range(10, 1000)));
            await Assert.That(indices.Count).IsEqualTo(1001);
            await Assert.That(indices[1]).IsEqualTo(10);
            await Assert.That(indices.Contains(1009)).IsTrue();
        }

        [Test]
        public async Task AddRange_of_nothing_raises_nothing()
        {
            IndicesCollection indices = new IndicesCollection();
            List<IndicesCollection.NotifyCollectionChangedEventArgs> events = Record(indices);

            indices.AddRange(new List<int>());

            await Assert.That(events.Count).IsEqualTo(0);
        }

        [Test]
        public async Task RemoveRange_drops_first_occurrences_and_raises_one_event()
        {
            IndicesCollection indices = new IndicesCollection { 4, 6, 4, 8, 9 };
            List<IndicesCollection.NotifyCollectionChangedEventArgs> events = Record(indices);

            indices.RemoveRange(new[] { 4, 8, 42 });

            await Assert.That(Text(indices.ToList())).IsEqualTo(Text(new[] { 6, 4, 9 }));
            await Assert.That(indices.Contains(4)).IsTrue();
            await Assert.That(indices.Contains(8)).IsFalse();
            await Assert.That(events.Count).IsEqualTo(1);
            await Assert.That(events[0].Action).IsEqualTo(IndicesCollection.NotifyCollectionChangedAction.Remove);
            await Assert.That(Text(events[0].ItemsChanged)).IsEqualTo(Text(new[] { 4, 8 }));
        }

        [Test]
        public async Task Clear_raises_one_event_before_emptying_even_when_empty()
        {
            IndicesCollection indices = new IndicesCollection { 2, 3 };
            List<int> countDuringEvent = new List<int>();
            List<IndicesCollection.NotifyCollectionChangedEventArgs> events = Record(indices);
            indices.CollectionChanged += (_, _) => countDuringEvent.Add(indices.Count);

            indices.Clear();
            indices.Clear();

            await Assert.That(events.Count).IsEqualTo(2);
            await Assert.That(Text(events[0].ItemsChanged)).IsEqualTo(Text(new[] { 2, 3 }));
            await Assert.That(events[1].ItemsChanged.Count).IsEqualTo(0);
            await Assert.That(Text(countDuringEvent)).IsEqualTo(Text(new[] { 2, 0 }));
            await Assert.That(indices.Contains(2)).IsFalse();
        }
    }
}
