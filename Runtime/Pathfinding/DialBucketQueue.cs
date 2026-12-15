using System;

namespace Siphome.RtsPathfinding.Pathfinding
{
    /// <summary>
    /// Zero-allocation O(1) intrusive doubly-linked Dial bucket queue for integer-weighted Dijkstra.
    /// Supports edge weights strictly less than 512 (cell cost up to 36 with diagonal step 14).
    /// </summary>
    internal sealed class DialBucketQueue
    {
        public const int MaxSupportedEdgeWeight = 511;
        private const int BucketCount = 512;
        private const int BucketMask = BucketCount - 1;

        private readonly int[] _bucketHead = new int[BucketCount];
        private int[] _prev;
        private int[] _next;
        private int[] _nodeBucket;
        private int _count;
        private int _minCost;

        /// <summary>
        /// Initializes a new <see cref="DialBucketQueue"/>.
        /// </summary>
        /// <param name="initialCapacity">Initial node index capacity.</param>
        public DialBucketQueue(int initialCapacity)
        {
            int capacity = Math.Max(16, initialCapacity);
            Array.Fill(_bucketHead, -1);
            _prev = new int[capacity];
            _next = new int[capacity];
            _nodeBucket = new int[capacity];
            Array.Fill(_nodeBucket, -1);
        }

        /// <summary>
        /// Ensures internal node arrays can index up to <paramref name="requiredCapacity"/>.
        /// </summary>
        /// <param name="requiredCapacity">Required cell capacity.</param>
        public void EnsureCapacity(int requiredCapacity)
        {
            if (requiredCapacity <= _nodeBucket.Length)
            {
                return;
            }

            Clear();
            _prev = new int[requiredCapacity];
            _next = new int[requiredCapacity];
            _nodeBucket = new int[requiredCapacity];
            Array.Fill(_nodeBucket, -1);
        }

        /// <summary>
        /// Clears any remaining elements (O(1) no-op when empty after full Dijkstra completion).
        /// </summary>
        public void Clear()
        {
            if (_count == 0)
            {
                _minCost = 0;
                return;
            }

            for (int b = 0; b < BucketCount; b++)
            {
                int cursor = _bucketHead[b];
                while (cursor >= 0)
                {
                    int next = _next[cursor];
                    _nodeBucket[cursor] = -1;
                    cursor = next;
                }

                _bucketHead[b] = -1;
            }

            _count = 0;
            _minCost = 0;
        }

        /// <summary>
        /// Inserts a node or moves it to a lower cost bucket in strict O(1) time.
        /// </summary>
        /// <param name="node">Cell index.</param>
        /// <param name="cost">Non-negative integer path cost.</param>
        public void PushOrDecrease(int node, int cost)
        {
            int oldBucket = _nodeBucket[node];
            if (oldBucket >= 0)
            {
                int p = _prev[node];
                int n = _next[node];
                if (p >= 0) _next[p] = n;
                else _bucketHead[oldBucket] = n;
                if (n >= 0) _prev[n] = p;
                _count--;
            }

            int bucket = cost & BucketMask;
            int head = _bucketHead[bucket];
            _prev[node] = -1;
            _next[node] = head;
            if (head >= 0)
            {
                _prev[head] = node;
            }

            _bucketHead[bucket] = node;
            _nodeBucket[node] = bucket;
            if (_count == 0 || cost < _minCost)
            {
                _minCost = cost;
            }

            _count++;
        }

        /// <summary>
        /// Pops the minimum-cost node in amortized O(1) time.
        /// </summary>
        /// <param name="node">Popped cell index.</param>
        /// <param name="cost">Exact path cost of the popped cell.</param>
        /// <returns>True if an element was popped; false if empty.</returns>
        public bool TryPop(out int node, out int cost)
        {
            if (_count == 0)
            {
                node = -1;
                cost = 0;
                return false;
            }

            int cursor = _minCost;
            while (_bucketHead[cursor & BucketMask] < 0)
            {
                cursor++;
            }

            _minCost = cursor;
            int bucket = cursor & BucketMask;
            node = _bucketHead[bucket];
            int next = _next[node];
            _bucketHead[bucket] = next;
            if (next >= 0)
            {
                _prev[next] = -1;
            }

            _nodeBucket[node] = -1;
            _count--;
            cost = cursor;
            return true;
        }
    }
}