using System;
using System.Collections.Generic;

namespace UoFiddler.Controls.UserControls.TileView
{
    /// <summary>
    /// Selected indices of a <see cref="TileViewControl"/>, in the order they were added. Duplicates are kept,
    /// like a <see cref="List{T}"/>; <see cref="Contains"/> is O(1).
    /// </summary>
    public class IndicesCollection : IList<int>
    {
        private readonly List<int> _internal = new List<int>();

        // How many times each index is in _internal.
        private readonly Dictionary<int, int> _counts = new Dictionary<int, int>();

        public int IndexOf(int item)
        {
            return _counts.ContainsKey(item) ? _internal.IndexOf(item) : -1;
        }

        public void Add(int item)
        {
            _internal.Add(item);
            Increment(item);
            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, new List<int>() { item }));
        }

        /// <summary>
        /// Adds every index in order and raises one <see cref="CollectionChanged"/> for all of them
        /// (none when <paramref name="items"/> is empty).
        /// </summary>
        public void AddRange(IEnumerable<int> items)
        {
            ArgumentNullException.ThrowIfNull(items);

            List<int> added = new List<int>(items);
            if (added.Count == 0)
            {
                return;
            }

            _internal.AddRange(added);
            foreach (int item in added)
            {
                Increment(item);
            }

            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, added));
        }

        public void Insert(int index, int item)
        {
            _internal.Insert(index, item);
            Increment(item);
            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, new List<int>() { item }));
        }

        public int this[int index]
        {
            get => _internal[index];
            set
            {
                int old = _internal[index];
                _internal[index] = value;
                Decrement(old);
                Increment(value);
                CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, new List<int>() { value }));
            }
        }

        /// <summary>
        /// Raises one Remove notification with every index, even when empty, and then empties the collection.
        /// </summary>
        public void Clear()
        {
            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, new List<int>(_internal)));

            _internal.Clear();
            _counts.Clear();
        }

        public bool Contains(int item)
        {
            return _counts.ContainsKey(item);
        }

        public void CopyTo(int[] array, int arrayIndex)
        {
            _internal.CopyTo(array, arrayIndex);
        }

        public int Count => _internal.Count;

        public bool IsReadOnly => false;

        public void RemoveAt(int index)
        {
            if (index < 0 || index >= _internal.Count)
            {
                throw new IndexOutOfRangeException("Index out of range");
            }

            int item = _internal[index];

            _internal.RemoveAt(index);
            Decrement(item);

            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, new List<int>() { item }));
        }

        public bool Remove(int item)
        {
            if (!_counts.ContainsKey(item))
            {
                return false;
            }

            _internal.Remove(item);
            Decrement(item);

            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, new List<int>() { item }));

            return true;
        }

        /// <summary>
        /// Removes the first occurrence of each given index that is in the collection and raises one
        /// <see cref="CollectionChanged"/> for the removed ones (none when nothing was removed).
        /// </summary>
        public void RemoveRange(IEnumerable<int> items)
        {
            ArgumentNullException.ThrowIfNull(items);

            // How many occurrences of each index to drop, never more than are present.
            Dictionary<int, int> pending = new Dictionary<int, int>();
            List<int> removed = new List<int>();
            foreach (int item in items)
            {
                if (!_counts.TryGetValue(item, out int present))
                {
                    continue;
                }

                pending.TryGetValue(item, out int already);
                if (already >= present)
                {
                    continue;
                }

                pending[item] = already + 1;
                removed.Add(item);
            }

            if (removed.Count == 0)
            {
                return;
            }

            // Drop first occurrences, the same as calling Remove once per index.
            int write = 0;
            for (int read = 0; read < _internal.Count; ++read)
            {
                int value = _internal[read];
                if (pending.TryGetValue(value, out int left) && left > 0)
                {
                    pending[value] = left - 1;
                    continue;
                }

                _internal[write++] = value;
            }

            _internal.RemoveRange(write, _internal.Count - write);

            foreach (int item in removed)
            {
                Decrement(item);
            }

            CollectionChanged?.Invoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, removed));
        }

        public IEnumerator<int> GetEnumerator()
        {
            return _internal.GetEnumerator();
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()
        {
            return _internal.GetEnumerator();
        }

        private void Increment(int item)
        {
            _counts.TryGetValue(item, out int count);
            _counts[item] = count + 1;
        }

        private void Decrement(int item)
        {
            if (!_counts.TryGetValue(item, out int count))
            {
                return;
            }

            if (count <= 1)
            {
                _counts.Remove(item);
            }
            else
            {
                _counts[item] = count - 1;
            }
        }

        public event EventHandler<NotifyCollectionChangedEventArgs> CollectionChanged;

        public class NotifyCollectionChangedEventArgs : EventArgs
        {
            public NotifyCollectionChangedAction Action;
            public List<int> ItemsChanged;

            /// <summary>
            /// Initializes NotifyCollectionChangedEventArgs on Add or Remove action with list of changed items
            /// </summary>
            /// <param name="action"></param>
            /// <param name="itemsChanged"></param>
            public NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction action, List<int> itemsChanged)
            {
                Action = action;
                ItemsChanged = itemsChanged;
            }
        }

        public enum NotifyCollectionChangedAction
        {
            Add,
            Remove
        }
    }
}
