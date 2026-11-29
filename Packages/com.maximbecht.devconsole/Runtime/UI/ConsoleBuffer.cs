using System;
using System.Collections;
using System.Collections.Generic;

namespace MaximBecht.DevConsole
{
    /// <summary>
    /// Fixed-capacity ring buffer: adding to a full buffer drops the oldest item in O(1). It is a
    /// read-only <see cref="IList"/> so a <c>ListView</c> can use it directly as its items source.
    /// </summary>
    internal sealed class ConsoleBuffer<T> : IList, IReadOnlyList<T>
    {
        private T[] items;
        private int head; // index of the oldest item
        private int count;

        public ConsoleBuffer(int capacity)
        {
            if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
            items = new T[capacity];
        }

        public int Count => count;

        /// <summary>Changing the capacity keeps the newest items.</summary>
        public int Capacity
        {
            get => items.Length;
            set
            {
                if (value < 1) throw new ArgumentOutOfRangeException(nameof(value));
                if (value == items.Length) return;

                int keep = Math.Min(count, value);
                var resized = new T[value];
                for (int i = 0; i < keep; i++) resized[i] = this[count - keep + i];
                items = resized;
                head = 0;
                count = keep;
            }
        }

        public T this[int index]
        {
            get
            {
                if ((uint)index >= (uint)count) throw new ArgumentOutOfRangeException(nameof(index));
                return items[(head + index) % items.Length];
            }
        }

        /// <summary>Adds an item; returns true when the oldest item was dropped to make room.</summary>
        public bool Add(T item) => Add(item, out _);

        /// <summary>Adds an item; returns true and the dropped item when the oldest one made room.</summary>
        public bool Add(T item, out T dropped)
        {
            if (count < items.Length)
            {
                items[(head + count) % items.Length] = item;
                count++;
                dropped = default;
                return false;
            }
            dropped = items[head];
            items[head] = item;
            head = (head + 1) % items.Length;
            return true;
        }

        public void Clear()
        {
            Array.Clear(items, 0, items.Length);
            head = 0;
            count = 0;
        }

        public IEnumerator<T> GetEnumerator()
        {
            for (int i = 0; i < count; i++) yield return this[i];
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        #region IList (read-only view for ListView)

        object IList.this[int index]
        {
            get => this[index];
            set => throw new NotSupportedException();
        }

        bool IList.IsReadOnly => true;
        bool IList.IsFixedSize => false;
        bool ICollection.IsSynchronized => false;
        object ICollection.SyncRoot => this;

        int IList.IndexOf(object value)
        {
            if (!(value is T item)) return -1;
            var comparer = EqualityComparer<T>.Default;
            for (int i = 0; i < count; i++)
            {
                if (comparer.Equals(this[i], item)) return i;
            }
            return -1;
        }

        bool IList.Contains(object value) => ((IList)this).IndexOf(value) >= 0;

        void ICollection.CopyTo(Array array, int index)
        {
            for (int i = 0; i < count; i++) array.SetValue(this[i], index + i);
        }

        int IList.Add(object value) => throw new NotSupportedException();
        void IList.Insert(int index, object value) => throw new NotSupportedException();
        void IList.Remove(object value) => throw new NotSupportedException();
        void IList.RemoveAt(int index) => throw new NotSupportedException();
        void IList.Clear() => throw new NotSupportedException();

        #endregion
    }
}
