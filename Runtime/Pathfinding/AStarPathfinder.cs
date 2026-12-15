using System;
using System.Collections.Generic;
using Siphome.RtsPathfinding.Grid;

namespace Siphome.RtsPathfinding.Pathfinding
{
    /// <summary>
    /// Reusable zero-allocation 8-directional A* pathfinder supporting 1x1 and multi-cell (KxK) unit footprints.
    /// </summary>
    public sealed class AStarPathfinder
    {
        private readonly IndexMinHeap _openSet;
        private int[] _gCosts;
        private int[] _cameFrom;
        private int[] _openStamps;
        private int[] _closedStamps;
        private int _currentStamp;

        /// <summary>
        /// Initializes a new <see cref="AStarPathfinder"/> pre-allocated for the given cell count.
        /// </summary>
        /// <param name="initialCapacity">Initial grid cell capacity.</param>
        public AStarPathfinder(int initialCapacity = 256)
        {
            int capacity = Math.Max(16, initialCapacity);
            _openSet = new IndexMinHeap(capacity);
            _gCosts = new int[capacity];
            _cameFrom = new int[capacity];
            _openStamps = new int[capacity];
            _closedStamps = new int[capacity];
            _currentStamp = 1;
        }

        /// <summary>
        /// Finds a shortest walkable path for a 1x1 unit from <paramref name="start"/> to <paramref name="goal"/>.
        /// </summary>
        /// <param name="grid">Navigation grid to query.</param>
        /// <param name="start">Start cell coordinate.</param>
        /// <param name="goal">Goal cell coordinate.</param>
        /// <param name="resultPath">Caller-owned list populated with path coordinates.</param>
        /// <returns>True if a valid path was found; otherwise false.</returns>
        public bool TryFindPath(IGridMap grid, GridCoord start, GridCoord goal, List<GridCoord> resultPath)
        {
            return TryFindPathInternal(grid, null, start, goal, 1, resultPath);
        }

        /// <summary>
        /// Finds a shortest walkable path for a square <paramref name="footprintSize"/> unit using <paramref name="clearance"/>.
        /// </summary>
        /// <param name="grid">Navigation grid to query.</param>
        /// <param name="clearance">Clearance cache associated with <paramref name="grid"/>.</param>
        /// <param name="startAnchor">Start bottom-left anchor coordinate.</param>
        /// <param name="goalAnchor">Goal bottom-left anchor coordinate.</param>
        /// <param name="footprintSize">Unit square footprint size in cells (1 for 1x1, 2 for 2x2).</param>
        /// <param name="resultPath">Caller-owned list populated with anchor coordinates.</param>
        /// <returns>True if a valid path was found; otherwise false.</returns>
        public bool TryFindPath(
            IGridMap grid,
            ClearanceMap clearance,
            GridCoord startAnchor,
            GridCoord goalAnchor,
            int footprintSize,
            List<GridCoord> resultPath)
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
                return TryFindPathInternal(grid, null, startAnchor, goalAnchor, 1, resultPath);
            }

            clearance.EnsureUpToDate(grid);
            return TryFindPathInternal(grid, clearance, startAnchor, goalAnchor, footprintSize, resultPath);
        }

        private bool TryFindPathInternal(
            IGridMap grid,
            ClearanceMap clearance,
            GridCoord start,
            GridCoord goal,
            int footprintSize,
            List<GridCoord> resultPath)
        {
            if (grid == null)
            {
                throw new ArgumentNullException(nameof(grid));
            }

            if (resultPath == null)
            {
                throw new ArgumentNullException(nameof(resultPath));
            }

            resultPath.Clear();

            if (grid is GridMap concreteGrid)
            {
                return TryFindPathFast(concreteGrid, clearance, start, goal, footprintSize, resultPath);
            }

            return TryFindPathGeneric(grid, clearance, start, goal, footprintSize, resultPath);
        }

        private bool TryFindPathFast(
            GridMap grid,
            ClearanceMap clearance,
            GridCoord start,
            GridCoord goal,
            int footprintSize,
            List<GridCoord> resultPath)
        {
            int width = grid.Width;
            int height = grid.Height;
            if ((uint)start.X >= (uint)width || (uint)start.Y >= (uint)height ||
                (uint)goal.X >= (uint)width || (uint)goal.Y >= (uint)height)
            {
                return false;
            }

            CellFlags[] flags = grid.FlagsBuffer;
            byte[] cellCosts = grid.CostsBuffer;
            byte[] clearances = clearance != null ? clearance.ClearancesBuffer : null;

            int startIndex = start.Y * width + start.X;
            int goalIndex = goal.Y * width + goal.X;

            if (!IsFastTraversable(flags, clearances, startIndex, footprintSize) ||
                !IsFastTraversable(flags, clearances, goalIndex, footprintSize))
            {
                return false;
            }

            if (startIndex == goalIndex)
            {
                resultPath.Add(start);
                return true;
            }

            EnsureCapacity(grid.CellCount);
            AdvanceStamp();
            _openSet.Clear();

            int stamp = _currentStamp;
            int[] gCosts = _gCosts;
            int[] cameFrom = _cameFrom;
            int[] openStamps = _openStamps;
            int[] closedStamps = _closedStamps;

            openStamps[startIndex] = stamp;
            gCosts[startIndex] = 0;
            cameFrom[startIndex] = -1;
            _openSet.PushOrDecrease(startIndex, ComputeOctileHeuristic(start.X, start.Y, goal.X, goal.Y));

            int goalX = goal.X;
            int goalY = goal.Y;
            int maxX = width - 1;
            int maxY = height - 1;

            while (_openSet.TryPop(out int currentIndex, out _))
            {
                if (currentIndex == goalIndex)
                {
                    ReconstructPathFast(width, goalIndex, resultPath);
                    return true;
                }

                closedStamps[currentIndex] = stamp;
                int cy = currentIndex / width;
                int cx = currentIndex - cy * width;
                int currentG = gCosts[currentIndex];

                bool canR = cx < maxX && IsFastTraversable(flags, clearances, currentIndex + 1, footprintSize);
                bool canL = cx > 0 && IsFastTraversable(flags, clearances, currentIndex - 1, footprintSize);
                bool canU = cy < maxY && IsFastTraversable(flags, clearances, currentIndex + width, footprintSize);
                bool canD = cy > 0 && IsFastTraversable(flags, clearances, currentIndex - width, footprintSize);

                if (canR)
                {
                    RelaxNeighbor(currentIndex, currentIndex + 1, cx + 1, cy, currentG, GridNeighbors.CardinalCost, goalX, goalY, width, footprintSize, cellCosts, stamp);
                }

                if (canL)
                {
                    RelaxNeighbor(currentIndex, currentIndex - 1, cx - 1, cy, currentG, GridNeighbors.CardinalCost, goalX, goalY, width, footprintSize, cellCosts, stamp);
                }

                if (canU)
                {
                    RelaxNeighbor(currentIndex, currentIndex + width, cx, cy + 1, currentG, GridNeighbors.CardinalCost, goalX, goalY, width, footprintSize, cellCosts, stamp);
                }

                if (canD)
                {
                    RelaxNeighbor(currentIndex, currentIndex - width, cx, cy - 1, currentG, GridNeighbors.CardinalCost, goalX, goalY, width, footprintSize, cellCosts, stamp);
                }

                if (canR && canU && IsFastTraversable(flags, clearances, currentIndex + width + 1, footprintSize))
                {
                    RelaxNeighbor(currentIndex, currentIndex + width + 1, cx + 1, cy + 1, currentG, GridNeighbors.DiagonalCost, goalX, goalY, width, footprintSize, cellCosts, stamp);
                }

                if (canR && canD && IsFastTraversable(flags, clearances, currentIndex - width + 1, footprintSize))
                {
                    RelaxNeighbor(currentIndex, currentIndex - width + 1, cx + 1, cy - 1, currentG, GridNeighbors.DiagonalCost, goalX, goalY, width, footprintSize, cellCosts, stamp);
                }

                if (canL && canU && IsFastTraversable(flags, clearances, currentIndex + width - 1, footprintSize))
                {
                    RelaxNeighbor(currentIndex, currentIndex + width - 1, cx - 1, cy + 1, currentG, GridNeighbors.DiagonalCost, goalX, goalY, width, footprintSize, cellCosts, stamp);
                }

                if (canL && canD && IsFastTraversable(flags, clearances, currentIndex - width - 1, footprintSize))
                {
                    RelaxNeighbor(currentIndex, currentIndex - width - 1, cx - 1, cy - 1, currentG, GridNeighbors.DiagonalCost, goalX, goalY, width, footprintSize, cellCosts, stamp);
                }
            }

            return false;
        }

        private void RelaxNeighbor(
            int currentIndex,
            int neighborIndex,
            int nx,
            int ny,
            int currentG,
            int baseStepCost,
            int goalX,
            int goalY,
            int width,
            int footprintSize,
            byte[] cellCosts,
            int stamp)
        {
            if (_closedStamps[neighborIndex] == stamp)
            {
                return;
            }

            int mult = GetFootprintCostFast(cellCosts, width, nx, ny, footprintSize);
            int tentativeG = currentG + baseStepCost * mult;

            if (_openStamps[neighborIndex] != stamp || tentativeG < _gCosts[neighborIndex])
            {
                _openStamps[neighborIndex] = stamp;
                _gCosts[neighborIndex] = tentativeG;
                _cameFrom[neighborIndex] = currentIndex;
                _openSet.PushOrDecrease(neighborIndex, tentativeG + ComputeOctileHeuristic(nx, ny, goalX, goalY));
            }
        }

        private bool TryFindPathGeneric(
            IGridMap grid,
            ClearanceMap clearance,
            GridCoord start,
            GridCoord goal,
            int footprintSize,
            List<GridCoord> resultPath)
        {
            if (!IsNodeTraversable(grid, clearance, start.X, start.Y, footprintSize) ||
                !IsNodeTraversable(grid, clearance, goal.X, goal.Y, footprintSize))
            {
                return false;
            }

            int startIndex = grid.ToIndex(start.X, start.Y);
            int goalIndex = grid.ToIndex(goal.X, goal.Y);
            if (startIndex == goalIndex)
            {
                resultPath.Add(start);
                return true;
            }

            EnsureCapacity(grid.CellCount);
            AdvanceStamp();
            _openSet.Clear();

            _openStamps[startIndex] = _currentStamp;
            _gCosts[startIndex] = 0;
            _cameFrom[startIndex] = -1;
            _openSet.PushOrDecrease(startIndex, ComputeOctileHeuristic(start.X, start.Y, goal.X, goal.Y));

            while (_openSet.TryPop(out int currentIndex, out _))
            {
                if (currentIndex == goalIndex)
                {
                    ReconstructPath(grid, goalIndex, resultPath);
                    return true;
                }

                _closedStamps[currentIndex] = _currentStamp;
                GridCoord current = grid.ToCoord(currentIndex);
                int currentG = _gCosts[currentIndex];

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

                    int neighborIndex = grid.ToIndex(nx, ny);
                    if (_closedStamps[neighborIndex] == _currentStamp)
                    {
                        continue;
                    }

                    if (!CanStep(grid, clearance, current.X, current.Y, dx, dy, footprintSize))
                    {
                        continue;
                    }

                    int stepMultiplier = GetFootprintCost(grid, nx, ny, footprintSize);
                    int tentativeG = currentG + GridNeighbors.StepCosts[i] * stepMultiplier;
                    bool isUnvisited = _openStamps[neighborIndex] != _currentStamp;
                    if (isUnvisited || tentativeG < _gCosts[neighborIndex])
                    {
                        _openStamps[neighborIndex] = _currentStamp;
                        _gCosts[neighborIndex] = tentativeG;
                        _cameFrom[neighborIndex] = currentIndex;

                        int fCost = tentativeG + ComputeOctileHeuristic(nx, ny, goal.X, goal.Y);
                        _openSet.PushOrDecrease(neighborIndex, fCost);
                    }
                }
            }

            return false;
        }

        private void EnsureCapacity(int cellCount)
        {
            _openSet.EnsureCapacity(cellCount);
            if (_gCosts.Length >= cellCount)
            {
                return;
            }

            _gCosts = new int[cellCount];
            _cameFrom = new int[cellCount];
            _openStamps = new int[cellCount];
            _closedStamps = new int[cellCount];
            _currentStamp = 1;
        }

        private void AdvanceStamp()
        {
            if (_currentStamp == int.MaxValue)
            {
                Array.Clear(_openStamps, 0, _openStamps.Length);
                Array.Clear(_closedStamps, 0, _closedStamps.Length);
                _currentStamp = 1;
            }
            else
            {
                _currentStamp++;
            }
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

        private static int ComputeOctileHeuristic(int x, int y, int goalX, int goalY)
        {
            int dx = Math.Abs(x - goalX);
            int dy = Math.Abs(y - goalY);
            int min = dx < dy ? dx : dy;
            int max = dx > dy ? dx : dy;
            return GridNeighbors.DiagonalCost * min + GridNeighbors.CardinalCost * (max - min);
        }

        private void ReconstructPathFast(int width, int goalIndex, List<GridCoord> resultPath)
        {
            int cursor = goalIndex;
            while (cursor != -1)
            {
                int y = cursor / width;
                int x = cursor - y * width;
                resultPath.Add(new GridCoord(x, y));
                cursor = _cameFrom[cursor];
            }

            resultPath.Reverse();
        }

        private void ReconstructPath(IGridMap grid, int goalIndex, List<GridCoord> resultPath)
        {
            int cursor = goalIndex;
            while (cursor != -1)
            {
                resultPath.Add(grid.ToCoord(cursor));
                cursor = _cameFrom[cursor];
            }

            resultPath.Reverse();
        }
    }
}