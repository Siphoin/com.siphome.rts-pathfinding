using System;
using Siphome.RtsPathfinding.Grid;
using UnityEngine;

namespace Siphome.RtsPathfinding.Pathfinding
{
    /// <summary>
    /// Generates weighted Dijkstra integration fields and corner-safe directional flow fields
    /// for single-target and multi-target (building perimeter) queries across 1x1 and KxK footprints.
    /// </summary>
    public sealed class FlowFieldGenerator
    {
        private readonly IndexMinHeap _openSet;
        private readonly DialBucketQueue _dialQueue;

        /// <summary>
        /// Initializes a new <see cref="FlowFieldGenerator"/> pre-allocated for the given cell capacity.
        /// </summary>
        /// <param name="initialCapacity">Initial grid cell capacity.</param>
        public FlowFieldGenerator(int initialCapacity = 256)
        {
            int capacity = Math.Max(16, initialCapacity);
            _openSet = new IndexMinHeap(capacity);
            _dialQueue = new DialBucketQueue(capacity);
        }

        /// <summary>
        /// Populates <paramref name="output"/> for a standard 1x1 cell unit toward <paramref name="target"/>.
        /// </summary>
        /// <param name="grid">Navigation grid.</param>
        /// <param name="target">Target cell coordinate.</param>
        /// <param name="output">Reusable <see cref="FlowField"/> instance to populate.</param>
        /// <returns>True if the target is valid and the field was generated; otherwise false.</returns>
        public bool Generate(IGridMap grid, GridCoord target, FlowField output)
        {
            return GenerateInternal(grid, null, target, 1, output);
        }

        /// <summary>
        /// Populates <paramref name="output"/> for a unit with discrete square <paramref name="footprintSize"/>
        /// using <paramref name="clearance"/> so narrow gaps are avoided.
        /// </summary>
        /// <param name="grid">Navigation grid.</param>
        /// <param name="clearance">Clearance cache associated with <paramref name="grid"/>.</param>
        /// <param name="targetAnchor">Target bottom-left anchor coordinate.</param>
        /// <param name="footprintSize">Unit square footprint size in cells (1 for 1x1, 2 for 2x2, etc.).</param>
        /// <param name="output">Reusable <see cref="FlowField"/> instance to populate.</param>
        /// <returns>True if the target anchor accommodates the footprint and the field was generated.</returns>
        public bool Generate(IGridMap grid, ClearanceMap clearance, GridCoord targetAnchor, int footprintSize, FlowField output)
        {
            if (clearance == null)
            {
                throw new ArgumentNullException(nameof(clearance));
            }

            if (footprintSize < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(footprintSize), "Footprint size must be at least 1.");
            }

            if (footprintSize == 1)
            {
                return GenerateInternal(grid, null, targetAnchor, 1, output);
            }

            clearance.EnsureUpToDate(grid);
            return GenerateInternal(grid, clearance, targetAnchor, footprintSize, output);
        }

        /// <summary>
        /// Populates <paramref name="output"/> using multiple simultaneous zero-cost target anchors
        /// (e.g. every traversable cell around a building perimeter) so approaching units converge on the nearest face.
        /// </summary>
        /// <param name="grid">Navigation grid.</param>
        /// <param name="clearance">Clearance cache (required when <paramref name="footprintSize"/> is greater than 1).</param>
        /// <param name="targetAnchors">Span of candidate target anchors seeded at zero integration cost.</param>
        /// <param name="footprintSize">Unit square footprint size in cells (1 for 1x1, 2 for 2x2).</param>
        /// <param name="output">Reusable <see cref="FlowField"/> instance to populate.</param>
        /// <returns>True if at least one anchor was traversable and the field was generated; otherwise false.</returns>
        public bool GenerateMultiTarget(
            IGridMap grid,
            ClearanceMap clearance,
            ReadOnlySpan<GridCoord> targetAnchors,
            int footprintSize,
            FlowField output)
        {
            if (grid == null)
            {
                throw new ArgumentNullException(nameof(grid));
            }

            if (output == null)
            {
                throw new ArgumentNullException(nameof(output));
            }

            if (footprintSize < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(footprintSize), "Footprint size must be at least 1.");
            }

            if (targetAnchors.Length == 0)
            {
                return false;
            }

            ClearanceMap activeClearance = footprintSize > 1 ? clearance : null;
            if (activeClearance != null)
            {
                activeClearance.EnsureUpToDate(grid);
            }

            if (grid is GridMap concreteGrid)
            {
                return GenerateMultiTargetFast(concreteGrid, activeClearance, targetAnchors, footprintSize, output);
            }

            return GenerateMultiTargetGeneric(grid, activeClearance, targetAnchors, footprintSize, output);
        }

        private bool GenerateInternal(
            IGridMap grid,
            ClearanceMap clearance,
            GridCoord target,
            int footprintSize,
            FlowField output)
        {
            if (grid == null)
            {
                throw new ArgumentNullException(nameof(grid));
            }

            if (output == null)
            {
                throw new ArgumentNullException(nameof(output));
            }

            if (grid is GridMap concreteGrid)
            {
                return GenerateFast(concreteGrid, clearance, target, footprintSize, output);
            }

            return GenerateGeneric(grid, clearance, target, footprintSize, output);
        }

        private bool GenerateFast(
            GridMap grid,
            ClearanceMap clearance,
            GridCoord target,
            int footprintSize,
            FlowField output)
        {
            int width = grid.Width;
            int height = grid.Height;
            if ((uint)target.X >= (uint)width || (uint)target.Y >= (uint)height)
            {
                return false;
            }

            CellFlags[] flags = grid.FlagsBuffer;
            byte[] cellCosts = grid.CostsBuffer;
            byte[] clearances = clearance != null ? clearance.ClearancesBuffer : null;

            int targetIndex = target.Y * width + target.X;
            if (!IsFastTraversable(flags, clearances, targetIndex, footprintSize))
            {
                return false;
            }

            output.Reset(width, height, grid.Version, target, footprintSize);
            int[] costs = output.IntegrationCostsBuffer;
            Vector2[] directions = output.DirectionsBuffer;
            costs[targetIndex] = 0;

            if (grid.MaxCellCost * GridNeighbors.DiagonalCost <= DialBucketQueue.MaxSupportedEdgeWeight)
            {
                _dialQueue.EnsureCapacity(grid.CellCount);
                _dialQueue.Clear();
                _dialQueue.PushOrDecrease(targetIndex, 0);
                DrainDialPass(width, height, footprintSize, flags, cellCosts, clearances, costs);
            }
            else
            {
                _openSet.EnsureCapacity(grid.CellCount);
                _openSet.Clear();
                _openSet.PushOrDecrease(targetIndex, 0);
                DrainHeapPass(width, height, footprintSize, flags, cellCosts, clearances, costs);
            }

            BuildDirectionFieldFast(width, height, costs, directions);
            return true;
        }

        private bool GenerateMultiTargetFast(
            GridMap grid,
            ClearanceMap clearance,
            ReadOnlySpan<GridCoord> targetAnchors,
            int footprintSize,
            FlowField output)
        {
            int width = grid.Width;
            int height = grid.Height;
            CellFlags[] flags = grid.FlagsBuffer;
            byte[] cellCosts = grid.CostsBuffer;
            byte[] clearances = clearance != null ? clearance.ClearancesBuffer : null;

            output.Reset(width, height, grid.Version, targetAnchors[0], footprintSize);
            int[] costs = output.IntegrationCostsBuffer;
            Vector2[] directions = output.DirectionsBuffer;

            bool useDial = grid.MaxCellCost * GridNeighbors.DiagonalCost <= DialBucketQueue.MaxSupportedEdgeWeight;
            if (useDial)
            {
                _dialQueue.EnsureCapacity(grid.CellCount);
                _dialQueue.Clear();
            }
            else
            {
                _openSet.EnsureCapacity(grid.CellCount);
                _openSet.Clear();
            }

            int seededCount = 0;
            for (int i = 0; i < targetAnchors.Length; i++)
            {
                GridCoord anchor = targetAnchors[i];
                if ((uint)anchor.X >= (uint)width || (uint)anchor.Y >= (uint)height)
                {
                    continue;
                }

                int idx = anchor.Y * width + anchor.X;
                if (!IsFastTraversable(flags, clearances, idx, footprintSize) || costs[idx] == 0)
                {
                    continue;
                }

                costs[idx] = 0;
                if (useDial)
                {
                    _dialQueue.PushOrDecrease(idx, 0);
                }
                else
                {
                    _openSet.PushOrDecrease(idx, 0);
                }

                seededCount++;
            }

            if (seededCount == 0)
            {
                return false;
            }

            if (useDial)
            {
                DrainDialPass(width, height, footprintSize, flags, cellCosts, clearances, costs);
            }
            else
            {
                DrainHeapPass(width, height, footprintSize, flags, cellCosts, clearances, costs);
            }

            BuildDirectionFieldFast(width, height, costs, directions);
            return true;
        }

        private void DrainDialPass(
            int width,
            int height,
            int footprintSize,
            CellFlags[] flags,
            byte[] cellCosts,
            byte[] clearances,
            int[] costs)
        {
            DialBucketQueue queue = _dialQueue;
            int maxX = width - 1;
            int maxY = height - 1;

            while (queue.TryPop(out int currentIndex, out int currentCost))
            {
                if (currentCost > costs[currentIndex])
                {
                    continue;
                }

                int cy = currentIndex / width;
                int cx = currentIndex - cy * width;
                int mult = GetFootprintCostFast(cellCosts, width, cx, cy, footprintSize);
                int cardinalNext = currentCost + GridNeighbors.CardinalCost * mult;
                int diagonalNext = currentCost + GridNeighbors.DiagonalCost * mult;

                bool canR = false;
                bool canL = false;
                bool canU = false;
                bool canD = false;

                if (cx < maxX)
                {
                    int n = currentIndex + 1;
                    if (IsFastTraversable(flags, clearances, n, footprintSize))
                    {
                        canR = true;
                        if (cardinalNext < costs[n])
                        {
                            costs[n] = cardinalNext;
                            queue.PushOrDecrease(n, cardinalNext);
                        }
                    }
                }

                if (cx > 0)
                {
                    int n = currentIndex - 1;
                    if (IsFastTraversable(flags, clearances, n, footprintSize))
                    {
                        canL = true;
                        if (cardinalNext < costs[n])
                        {
                            costs[n] = cardinalNext;
                            queue.PushOrDecrease(n, cardinalNext);
                        }
                    }
                }

                if (cy < maxY)
                {
                    int n = currentIndex + width;
                    if (IsFastTraversable(flags, clearances, n, footprintSize))
                    {
                        canU = true;
                        if (cardinalNext < costs[n])
                        {
                            costs[n] = cardinalNext;
                            queue.PushOrDecrease(n, cardinalNext);
                        }
                    }
                }

                if (cy > 0)
                {
                    int n = currentIndex - width;
                    if (IsFastTraversable(flags, clearances, n, footprintSize))
                    {
                        canD = true;
                        if (cardinalNext < costs[n])
                        {
                            costs[n] = cardinalNext;
                            queue.PushOrDecrease(n, cardinalNext);
                        }
                    }
                }

                // Diagonal expansions reuse cardinal traversability flags to prevent corner cutting with zero extra lookups.
                if (canR && canU)
                {
                    int n = currentIndex + width + 1;
                    if (diagonalNext < costs[n] && IsFastTraversable(flags, clearances, n, footprintSize))
                    {
                        costs[n] = diagonalNext;
                        queue.PushOrDecrease(n, diagonalNext);
                    }
                }

                if (canR && canD)
                {
                    int n = currentIndex - width + 1;
                    if (diagonalNext < costs[n] && IsFastTraversable(flags, clearances, n, footprintSize))
                    {
                        costs[n] = diagonalNext;
                        queue.PushOrDecrease(n, diagonalNext);
                    }
                }

                if (canL && canU)
                {
                    int n = currentIndex + width - 1;
                    if (diagonalNext < costs[n] && IsFastTraversable(flags, clearances, n, footprintSize))
                    {
                        costs[n] = diagonalNext;
                        queue.PushOrDecrease(n, diagonalNext);
                    }
                }

                if (canL && canD)
                {
                    int n = currentIndex - width - 1;
                    if (diagonalNext < costs[n] && IsFastTraversable(flags, clearances, n, footprintSize))
                    {
                        costs[n] = diagonalNext;
                        queue.PushOrDecrease(n, diagonalNext);
                    }
                }
            }
        }

        private void DrainHeapPass(
            int width,
            int height,
            int footprintSize,
            CellFlags[] flags,
            byte[] cellCosts,
            byte[] clearances,
            int[] costs)
        {
            IndexMinHeap heap = _openSet;
            int maxX = width - 1;
            int maxY = height - 1;

            while (heap.TryPop(out int currentIndex, out int currentCost))
            {
                if (currentCost > costs[currentIndex])
                {
                    continue;
                }

                int cy = currentIndex / width;
                int cx = currentIndex - cy * width;
                int mult = GetFootprintCostFast(cellCosts, width, cx, cy, footprintSize);
                int cardinalNext = currentCost + GridNeighbors.CardinalCost * mult;
                int diagonalNext = currentCost + GridNeighbors.DiagonalCost * mult;

                bool canR = false;
                bool canL = false;
                bool canU = false;
                bool canD = false;

                if (cx < maxX)
                {
                    int n = currentIndex + 1;
                    if (IsFastTraversable(flags, clearances, n, footprintSize))
                    {
                        canR = true;
                        if (cardinalNext < costs[n])
                        {
                            costs[n] = cardinalNext;
                            heap.PushOrDecrease(n, cardinalNext);
                        }
                    }
                }

                if (cx > 0)
                {
                    int n = currentIndex - 1;
                    if (IsFastTraversable(flags, clearances, n, footprintSize))
                    {
                        canL = true;
                        if (cardinalNext < costs[n])
                        {
                            costs[n] = cardinalNext;
                            heap.PushOrDecrease(n, cardinalNext);
                        }
                    }
                }

                if (cy < maxY)
                {
                    int n = currentIndex + width;
                    if (IsFastTraversable(flags, clearances, n, footprintSize))
                    {
                        canU = true;
                        if (cardinalNext < costs[n])
                        {
                            costs[n] = cardinalNext;
                            heap.PushOrDecrease(n, cardinalNext);
                        }
                    }
                }

                if (cy > 0)
                {
                    int n = currentIndex - width;
                    if (IsFastTraversable(flags, clearances, n, footprintSize))
                    {
                        canD = true;
                        if (cardinalNext < costs[n])
                        {
                            costs[n] = cardinalNext;
                            heap.PushOrDecrease(n, cardinalNext);
                        }
                    }
                }

                if (canR && canU)
                {
                    int n = currentIndex + width + 1;
                    if (diagonalNext < costs[n] && IsFastTraversable(flags, clearances, n, footprintSize))
                    {
                        costs[n] = diagonalNext;
                        heap.PushOrDecrease(n, diagonalNext);
                    }
                }

                if (canR && canD)
                {
                    int n = currentIndex - width + 1;
                    if (diagonalNext < costs[n] && IsFastTraversable(flags, clearances, n, footprintSize))
                    {
                        costs[n] = diagonalNext;
                        heap.PushOrDecrease(n, diagonalNext);
                    }
                }

                if (canL && canU)
                {
                    int n = currentIndex + width - 1;
                    if (diagonalNext < costs[n] && IsFastTraversable(flags, clearances, n, footprintSize))
                    {
                        costs[n] = diagonalNext;
                        heap.PushOrDecrease(n, diagonalNext);
                    }
                }

                if (canL && canD)
                {
                    int n = currentIndex - width - 1;
                    if (diagonalNext < costs[n] && IsFastTraversable(flags, clearances, n, footprintSize))
                    {
                        costs[n] = diagonalNext;
                        heap.PushOrDecrease(n, diagonalNext);
                    }
                }
            }
        }

        private static void BuildDirectionFieldFast(int width, int height, int[] costs, Vector2[] directions)
        {
            Vector2[] dirLut = GridNeighbors.Directions;
            int maxX = width - 1;
            int maxY = height - 1;

            for (int y = 0; y < height; y++)
            {
                int rowOffset = y * width;
                bool hasDown = y > 0;
                bool hasUp = y < maxY;

                for (int x = 0; x < width; x++)
                {
                    int index = rowOffset + x;
                    int bestCost = costs[index];
                    if (bestCost == 0 || bestCost == int.MaxValue)
                    {
                        continue;
                    }

                    int bestDir = -1;
                    int cR = x < maxX ? costs[index + 1] : int.MaxValue;
                    int cL = x > 0 ? costs[index - 1] : int.MaxValue;
                    int cU = hasUp ? costs[index + width] : int.MaxValue;
                    int cD = hasDown ? costs[index - width] : int.MaxValue;

                    if (cR < bestCost) { bestCost = cR; bestDir = 0; }
                    if (cL < bestCost) { bestCost = cL; bestDir = 1; }
                    if (cU < bestCost) { bestCost = cU; bestDir = 2; }
                    if (cD < bestCost) { bestCost = cD; bestDir = 3; }

                    bool canR = cR < int.MaxValue;
                    bool canL = cL < int.MaxValue;
                    bool canU = cU < int.MaxValue;
                    bool canD = cD < int.MaxValue;

                    if (canR && canU)
                    {
                        int c = costs[index + width + 1];
                        if (c < bestCost) { bestCost = c; bestDir = 4; }
                    }

                    if (canR && canD)
                    {
                        int c = costs[index - width + 1];
                        if (c < bestCost) { bestCost = c; bestDir = 5; }
                    }

                    if (canL && canU)
                    {
                        int c = costs[index + width - 1];
                        if (c < bestCost) { bestCost = c; bestDir = 6; }
                    }

                    if (canL && canD)
                    {
                        int c = costs[index - width - 1];
                        if (c < bestCost) { bestDir = 7; }
                    }

                    if (bestDir >= 0)
                    {
                        directions[index] = dirLut[bestDir];
                    }
                }
            }
        }

        private bool GenerateGeneric(
            IGridMap grid,
            ClearanceMap clearance,
            GridCoord target,
            int footprintSize,
            FlowField output)
        {
            Span<GridCoord> single = stackalloc GridCoord[1];
            single[0] = target;
            return GenerateMultiTargetGeneric(grid, clearance, single, footprintSize, output);
        }

        private bool GenerateMultiTargetGeneric(
            IGridMap grid,
            ClearanceMap clearance,
            ReadOnlySpan<GridCoord> targetAnchors,
            int footprintSize,
            FlowField output)
        {
            _openSet.EnsureCapacity(grid.CellCount);
            output.Reset(grid.Width, grid.Height, grid.Version, targetAnchors[0], footprintSize);

            int[] costs = output.IntegrationCostsBuffer;
            Vector2[] directions = output.DirectionsBuffer;
            _openSet.Clear();

            int seededCount = 0;
            for (int i = 0; i < targetAnchors.Length; i++)
            {
                GridCoord anchor = targetAnchors[i];
                if (!IsNodeTraversable(grid, clearance, anchor.X, anchor.Y, footprintSize))
                {
                    continue;
                }

                int idx = grid.ToIndex(anchor.X, anchor.Y);
                if (costs[idx] == 0)
                {
                    continue;
                }

                costs[idx] = 0;
                _openSet.PushOrDecrease(idx, 0);
                seededCount++;
            }

            if (seededCount == 0)
            {
                return false;
            }

            while (_openSet.TryPop(out int currentIndex, out int currentCost))
            {
                if (currentCost > costs[currentIndex])
                {
                    continue;
                }

                GridCoord current = grid.ToCoord(currentIndex);
                byte currentCellCost = GetFootprintCost(grid, current.X, current.Y, footprintSize);

                for (int i = 0; i < GridNeighbors.Count; i++)
                {
                    int dx = GridNeighbors.OffsetsX[i];
                    int dy = GridNeighbors.OffsetsY[i];
                    int nx = current.X + dx;
                    int ny = current.Y + dy;

                    if (!IsNodeTraversable(grid, clearance, nx, ny, footprintSize))
                    {
                        continue;
                    }

                    if (!CanStep(grid, clearance, current.X, current.Y, dx, dy, footprintSize))
                    {
                        continue;
                    }

                    int neighborIndex = grid.ToIndex(nx, ny);
                    int nextCost = currentCost + GridNeighbors.StepCosts[i] * currentCellCost;
                    if (nextCost < costs[neighborIndex])
                    {
                        costs[neighborIndex] = nextCost;
                        _openSet.PushOrDecrease(neighborIndex, nextCost);
                    }
                }
            }

            BuildDirectionFieldFast(grid.Width, grid.Height, costs, directions);
            return true;
        }

        private static bool IsFastTraversable(CellFlags[] flags, byte[] clearances, int index, int footprintSize)
        {
            return clearances == null
                ? (flags[index] & CellFlags.ImpassableMask) == CellFlags.None
                : clearances[index] >= footprintSize;
        }

        private static int GetFootprintCostFast(byte[] cellCosts, int width, int anchorX, int anchorY, int footprintSize)
        {
            int baseIdx = anchorY * width + anchorX;
            if (footprintSize <= 1)
            {
                return cellCosts[baseIdx];
            }

            if (footprintSize == 2)
            {
                byte c0 = cellCosts[baseIdx];
                byte c1 = cellCosts[baseIdx + 1];
                byte c2 = cellCosts[baseIdx + width];
                byte c3 = cellCosts[baseIdx + width + 1];
                byte m0 = c0 > c1 ? c0 : c1;
                byte m1 = c2 > c3 ? c2 : c3;
                return m0 > m1 ? m0 : m1;
            }

            byte maxCost = 1;
            for (int oy = 0; oy < footprintSize; oy++)
            {
                int rowOffset = (anchorY + oy) * width;
                for (int ox = 0; ox < footprintSize; ox++)
                {
                    byte c = cellCosts[rowOffset + anchorX + ox];
                    if (c > maxCost)
                    {
                        maxCost = c;
                    }
                }
            }

            return maxCost;
        }

        private static bool IsNodeTraversable(IGridMap grid, ClearanceMap clearance, int x, int y, int footprintSize)
        {
            return clearance == null
                ? grid.IsWalkable(x, y)
                : clearance.IsTraversable(x, y, footprintSize);
        }

        private static bool CanStep(IGridMap grid, ClearanceMap clearance, int fromX, int fromY, int dx, int dy, int footprintSize)
        {
            return clearance == null
                ? GridNeighbors.CanTraverseDirection(grid, fromX, fromY, dx, dy)
                : clearance.CanTraverseDirection(fromX, fromY, dx, dy, footprintSize);
        }

        private static byte GetFootprintCost(IGridMap grid, int anchorX, int anchorY, int footprintSize)
        {
            if (footprintSize <= 1)
            {
                return grid.GetCostByIndex(grid.ToIndex(anchorX, anchorY));
            }

            byte maxCost = 1;
            for (int oy = 0; oy < footprintSize; oy++)
            {
                int rowOffset = (anchorY + oy) * grid.Width;
                for (int ox = 0; ox < footprintSize; ox++)
                {
                    byte cellCost = grid.GetCostByIndex(rowOffset + anchorX + ox);
                    if (cellCost > maxCost)
                    {
                        maxCost = cellCost;
                    }
                }
            }

            return maxCost;
        }
    }
}