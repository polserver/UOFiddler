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
using System.Threading;
using Ultima.Imaging;

namespace Ultima.Caching
{
    /// <summary>
    /// Bounded LRU cache for decoded images. When <see cref="Set"/> would push <see cref="Count"/> past
    /// <see cref="Capacity"/>, the least-recently-used entry is dropped. Every image is frozen before it is
    /// published (under the lock), so a reader on another thread never sees one that can still change.
    /// Every public member is guarded by a single lock.
    /// </summary>
    public sealed class LruImageCache : IDisposable
    {
        private readonly Lock _lock = new();
        private readonly LinkedList<KeyValuePair<int, UoImage>> _list = new LinkedList<KeyValuePair<int, UoImage>>();
        private readonly Dictionary<int, LinkedListNode<KeyValuePair<int, UoImage>>> _map;

        private int _capacity;
        private int _evictedCount;
        private bool _disposed;

        public LruImageCache(int capacity)
        {
            if (capacity < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be non-negative.");
            }

            _capacity = capacity;
            _map = new Dictionary<int, LinkedListNode<KeyValuePair<int, UoImage>>>(Math.Min(capacity, 4096));
        }

        /// <summary>
        /// Maximum number of images held by the cache. Setting this lower than the current Count evicts
        /// down to the new cap immediately.
        /// </summary>
        public int Capacity
        {
            get { lock (_lock) { return _capacity; } }
        }

        public int Count
        {
            get { lock (_lock) { return _map.Count; } }
        }

        /// <summary>
        /// Total images evicted by the LRU policy since the cache was constructed.
        /// </summary>
        public int EvictedCount
        {
            get { lock (_lock) { return _evictedCount; } }
        }

        public bool TryGet(int key, out UoImage value)
        {
            lock (_lock)
            {
                if (_disposed || _capacity == 0)
                {
                    value = null;
                    return false;
                }

                if (_map.TryGetValue(key, out LinkedListNode<KeyValuePair<int, UoImage>> node))
                {
                    _list.Remove(node);
                    _list.AddFirst(node);
                    value = node.Value.Value;
                    return true;
                }

                value = null;
                return false;
            }
        }

        /// <summary>
        /// Freezes <paramref name="value"/> and inserts or updates the entry, moving it to MRU. A null value
        /// removes the key. Capacity 0 is a no-op (the image is still frozen).
        /// </summary>
        public void Set(int key, UoImage value)
        {
            if (value == null)
            {
                Remove(key);
                return;
            }

            lock (_lock)
            {
                value.Freeze();

                if (_disposed || _capacity == 0)
                {
                    return;
                }

                if (_map.TryGetValue(key, out LinkedListNode<KeyValuePair<int, UoImage>> existing))
                {
                    _list.Remove(existing);
                }

                LinkedListNode<KeyValuePair<int, UoImage>> node =
                    new LinkedListNode<KeyValuePair<int, UoImage>>(new KeyValuePair<int, UoImage>(key, value));
                _list.AddFirst(node);
                _map[key] = node;
                EvictWhileOverCapacityNoLock();
            }
        }

        public bool Remove(int key)
        {
            lock (_lock)
            {
                if (_map.TryGetValue(key, out LinkedListNode<KeyValuePair<int, UoImage>> node))
                {
                    _list.Remove(node);
                    _map.Remove(key);
                    return true;
                }

                return false;
            }
        }

        public void Clear()
        {
            lock (_lock)
            {
                _list.Clear();
                _map.Clear();
            }
        }

        public void SetCapacity(int newCapacity)
        {
            if (newCapacity < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(newCapacity));
            }

            lock (_lock)
            {
                _capacity = newCapacity;
                EvictWhileOverCapacityNoLock();
            }
        }

        /// <summary>
        /// Drops every entry; the cache stays empty afterwards.
        /// </summary>
        public void Dispose()
        {
            lock (_lock)
            {
                _disposed = true;
                _list.Clear();
                _map.Clear();
            }
        }

        private void EvictWhileOverCapacityNoLock()
        {
            while (_map.Count > _capacity)
            {
                LinkedListNode<KeyValuePair<int, UoImage>> lru = _list.Last;
                if (lru == null)
                {
                    break;
                }

                _list.RemoveLast();
                _map.Remove(lru.Value.Key);
                _evictedCount++;
            }
        }
    }
}
