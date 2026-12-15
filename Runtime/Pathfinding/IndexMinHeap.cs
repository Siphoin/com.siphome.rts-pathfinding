using System;

namespace Siphome.RtsPathfinding.Pathfinding
{
    /// <summary>
    /// Zero-allocation binary min-heap keyed by unique integer cell indices, supporting O(log N) priority decreases.
    /// </summary>
    public sealed class IndexMinHeap
    {
        private int[] _items;
        private int[] _priorities;
        private int[] _heapPositions;
        private int _count;

        /// <summary>
        /// Gets the number of elements currently stored in the heap.
        /// </summary>
        public int Count => _count;

        /// <summary>
        /// Gets the maximum item index capacity supported without reallocation.
        /// </summary>
        public int Capacity => _items.Length;

        /// <summary>
        /// Initializes a new <see cref="IndexMinHeap"/> with the specified fixed index capacity.
        /// </summary>
        /// <param name="capacity">Maximum number of distinct indices (typically grid cell count).</param>
        public IndexMinHeap(int capacity)
        {
            if (capacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), "Heap capacity must be positive.");
            }

            _items = new int[capacity];
            _priorities = new int[capacity];
            _heapPositions = new int[capacity];
            Array.Fill(_heapPositions, -1);
        }

        /// <summary>
        /// Ensures the heap can index up to the requested capacity, reallocating only when growing.
        /// </summary>
        /// <param name="requiredCapacity">Minimum required capacity.</param>
        public void EnsureCapacity(int requiredCapacity)
        {
            if (requiredCapacity <= _items.Length)
            {
                return;
            }

            Clear();
            _items = new int[requiredCapacity];
            _priorities = new int[requiredCapacity];
            _heapPositions = new int[requiredCapacity];
            Array.Fill(_heapPositions, -1);
        }

        /// <summary>
        /// Clears all active elements from the heap in O(Count) time.
        /// </summary>
        public void Clear()
        {
            for (int i = 0; i < _count; i++)
            {
                _heapPositions[_items[i]] = -1;
            }

            _count = 0;
        }

        /// <summary>
        /// Inserts a new item or lowers its priority if it is already present with a higher priority value.
        /// </summary>
        /// <param name="itemIndex">Unique item index within [0, Capacity).</param>
        /// <param name="priority">Priority value (smaller values pop first).</param>
        public void PushOrDecrease(int itemIndex, int priority)
        {
            int pos = _heapPositions[itemIndex];
            if (pos < 0)
            {
                int insertPos = _count;
                _items[insertPos] = itemIndex;
                _priorities[insertPos] = priority;
                _heapPositions[itemIndex] = insertPos;
                _count++;
                SiftUp(insertPos);
            }
            else if (priority < _priorities[pos])
            {
                _priorities[pos] = priority;
                SiftUp(pos);
            }
        }

        /// <summary>
        /// Removes and outputs the item with the minimum priority.
        /// </summary>
        /// <param name="itemIndex">Popped item index.</param>
        /// <param name="priority">Priority of the popped item.</param>
        /// <returns>True if an item was popped; false if the heap is empty.</returns>
        public bool TryPop(out int itemIndex, out int priority)
        {
            if (_count == 0)
            {
                itemIndex = -1;
                priority = 0;
                return false;
            }

            itemIndex = _items[0];
            priority = _priorities[0];
            _heapPositions[itemIndex] = -1;
            _count--;

            if (_count > 0)
            {
                int lastItem = _items[_count];
                _items[0] = lastItem;
                _priorities[0] = _priorities[_count];
                _heapPositions[lastItem] = 0;
                SiftDown(0);
            }

            return true;
        }

        private void SiftUp(int index)
        {
            // Hole-sifting avoids redundant element swaps at each tree level.
            int item = _items[index];
            int prio = _priorities[index];

            while (index > 0)
            {
                int parent = (index - 1) >> 1;
                int parentPrio = _priorities[parent];
                if (prio >= parentPrio)
                {
                    break;
                }

                int parentItem = _items[parent];
                _items[index] = parentItem;
                _priorities[index] = parentPrio;
                _heapPositions[parentItem] = index;
                index = parent;
            }

            _items[index] = item;
            _priorities[index] = prio;
            _heapPositions[item] = index;
        }

        private void SiftDown(int index)
        {
            int item = _items[index];
            int prio = _priorities[index];
            int count = _count;

            while (true)
            {
                int left = (index << 1) + 1;
                if (left >= count)
                {
                    break;
                }

                int smallest = left;
                int smallestPrio = _priorities[left];
                int right = left + 1;
                if (right < count)
                {
                    int rightPrio = _priorities[right];
                    if (rightPrio < smallestPrio)
                    {
                        smallest = right;
                        smallestPrio = rightPrio;
                    }
                }

                if (prio <= smallestPrio)
                {
                    break;
                }

                int smallestItem = _items[smallest];
                _items[index] = smallestItem;
                _priorities[index] = smallestPrio;
                _heapPositions[smallestItem] = index;
                index = smallest;
            }

            _items[index] = item;
            _priorities[index] = prio;
            _heapPositions[item] = index;
        }
    }
}