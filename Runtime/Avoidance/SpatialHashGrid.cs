using System;
using UnityEngine;

namespace Siphome.RtsPathfinding.Avoidance
{
    /// <summary>
    /// Zero-allocation 2D spatial hash grid backed by flat linked-list arrays for O(1) neighbor insertion.
    /// </summary>
    internal sealed class SpatialHashGrid
    {
        private readonly int[] _buckets;
        private readonly int _bucketMask;
        private readonly float _inverseCellSize;
        private int[] _next;
        private int[] _agentCellX;
        private int[] _agentCellY;

        /// <summary>
        /// Initializes a new <see cref="SpatialHashGrid"/>.
        /// </summary>
        /// <param name="cellSize">Spatial hash cell size in world units.</param>
        /// <param name="initialAgentCapacity">Initial capacity for agent entries.</param>
        /// <param name="bucketCount">Power-of-two hash bucket count.</param>
        public SpatialHashGrid(float cellSize, int initialAgentCapacity = 128, int bucketCount = 2048)
        {
            if (cellSize <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(cellSize), "Cell size must be positive.");
            }

            if (bucketCount <= 0 || (bucketCount & (bucketCount - 1)) != 0)
            {
                throw new ArgumentException("Bucket count must be a power of two.", nameof(bucketCount));
            }

            _inverseCellSize = 1f / cellSize;
            _buckets = new int[bucketCount];
            _bucketMask = bucketCount - 1;
            Array.Fill(_buckets, -1);

            int capacity = Math.Max(16, initialAgentCapacity);
            _next = new int[capacity];
            _agentCellX = new int[capacity];
            _agentCellY = new int[capacity];
        }

        /// <summary>
        /// Ensures internal per-agent arrays can accommodate at least <paramref name="agentCount"/> agents.
        /// </summary>
        /// <param name="agentCount">Required agent capacity.</param>
        public void EnsureAgentCapacity(int agentCount)
        {
            if (agentCount <= _next.Length)
            {
                return;
            }

            int newSize = Math.Max(agentCount, _next.Length * 2);
            _next = new int[newSize];
            _agentCellX = new int[newSize];
            _agentCellY = new int[newSize];
        }

        /// <summary>
        /// Clears all hash buckets without allocating memory.
        /// </summary>
        public void Clear()
        {
            Array.Fill(_buckets, -1);
        }

        /// <summary>
        /// Inserts an agent dense index into the hash bucket corresponding to <paramref name="position"/>.
        /// </summary>
        /// <param name="agentDenseIndex">Dense index of the agent.</param>
        /// <param name="position">Planar XZ position of the agent.</param>
        public void Insert(int agentDenseIndex, Vector2 position)
        {
            int cellX = Mathf.FloorToInt(position.x * _inverseCellSize);
            int cellY = Mathf.FloorToInt(position.y * _inverseCellSize);
            int bucket = HashCell(cellX, cellY) & _bucketMask;

            _agentCellX[agentDenseIndex] = cellX;
            _agentCellY[agentDenseIndex] = cellY;
            _next[agentDenseIndex] = _buckets[bucket];
            _buckets[bucket] = agentDenseIndex;
        }

        /// <summary>
        /// Computes inclusive cell bounds covering a circular query area around <paramref name="center"/>.
        /// </summary>
        /// <param name="center">Center of the query circle.</param>
        /// <param name="radius">Radius of the query circle.</param>
        /// <param name="minX">Output minimum hash cell X.</param>
        /// <param name="maxX">Output maximum hash cell X.</param>
        /// <param name="minY">Output minimum hash cell Y.</param>
        /// <param name="maxY">Output maximum hash cell Y.</param>
        public void GetQueryBounds(Vector2 center, float radius, out int minX, out int maxX, out int minY, out int maxY)
        {
            minX = Mathf.FloorToInt((center.x - radius) * _inverseCellSize);
            maxX = Mathf.FloorToInt((center.x + radius) * _inverseCellSize);
            minY = Mathf.FloorToInt((center.y - radius) * _inverseCellSize);
            maxY = Mathf.FloorToInt((center.y + radius) * _inverseCellSize);
        }

        /// <summary>
        /// Gets the first agent dense index stored in the bucket for the specified hash cell.
        /// </summary>
        /// <param name="cellX">Hash cell X.</param>
        /// <param name="cellY">Hash cell Y.</param>
        /// <returns>First agent dense index, or -1 if empty.</returns>
        public int GetBucketHead(int cellX, int cellY)
        {
            return _buckets[HashCell(cellX, cellY) & _bucketMask];
        }

        /// <summary>
        /// Checks whether an agent in a bucket actually resides in the queried cell, filtering out hash collisions.
        /// </summary>
        /// <param name="agentDenseIndex">Dense index of the candidate agent.</param>
        /// <param name="cellX">Expected hash cell X.</param>
        /// <param name="cellY">Expected hash cell Y.</param>
        /// <returns>True if the agent belongs to the exact cell.</returns>
        public bool MatchesCell(int agentDenseIndex, int cellX, int cellY)
        {
            return _agentCellX[agentDenseIndex] == cellX && _agentCellY[agentDenseIndex] == cellY;
        }

        /// <summary>
        /// Returns the next agent dense index in the bucket linked list.
        /// </summary>
        /// <param name="agentDenseIndex">Current agent dense index.</param>
        /// <returns>Next agent dense index, or -1 at list end.</returns>
        public int GetNext(int agentDenseIndex)
        {
            return _next[agentDenseIndex];
        }

        /// <summary>
        /// Computes inclusive cell bounds covering an axis-aligned bounding box expanded by <paramref name="padding"/>.
        /// </summary>
        /// <param name="aabbMin">Minimum XZ corner of the box.</param>
        /// <param name="aabbMax">Maximum XZ corner of the box.</param>
        /// <param name="padding">Outward expansion radius.</param>
        /// <param name="minX">Output minimum hash cell X.</param>
        /// <param name="maxX">Output maximum hash cell X.</param>
        /// <param name="minY">Output minimum hash cell Y.</param>
        /// <param name="maxY">Output maximum hash cell Y.</param>
        public void GetQueryBoundsForAabb(
            Vector2 aabbMin,
            Vector2 aabbMax,
            float padding,
            out int minX,
            out int maxX,
            out int minY,
            out int maxY)
        {
            minX = Mathf.FloorToInt((aabbMin.x - padding) * _inverseCellSize);
            maxX = Mathf.FloorToInt((aabbMax.x + padding) * _inverseCellSize);
            minY = Mathf.FloorToInt((aabbMin.y - padding) * _inverseCellSize);
            maxY = Mathf.FloorToInt((aabbMax.y + padding) * _inverseCellSize);
        }

        private static int HashCell(int cellX, int cellY)
        {
            unchecked
            {
                return (cellX * 73856093) ^ (cellY * 19349663);
            }
        }
    }
}