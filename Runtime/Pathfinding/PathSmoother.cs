using System;
using System.Collections.Generic;
using Siphome.RtsPathfinding.Grid;

namespace Siphome.RtsPathfinding.Pathfinding
{
    /// <summary>
    /// Zero-allocation Line-of-Sight string pulling smoother for A* grid paths,
    /// supporting corner-safe Supercover DDA traversal, multi-cell (KxK) clearances, and weighted terrain costs.
    /// </summary>
    public static class PathSmoother
    {
        /// <summary>
        /// Simplifies a 1x1 A* path in-place by removing redundant intermediate waypoints with clear line of sight.
        /// </summary>
        /// <param name="grid">Navigation grid.</param>
        /// <param name="path">Path list to compact in-place.</param>
        /// <param name="respectTraversalCosts">When true, line-of-sight will not cut across cells more expensive than the segment endpoints.</param>
        public static void SmoothInPlace(IGridMap grid, List<GridCoord> path, bool respectTraversalCosts = true)
        {
            SmoothInPlaceInternal(grid, null, path, 1, respectTraversalCosts);
        }

        /// <summary>
        /// Simplifies a multi-cell (KxK) A* anchor path in-place using <see cref="ClearanceMap"/>.
        /// </summary>
        /// <param name="grid">Navigation grid.</param>
        /// <param name="clearance">Clearance cache associated with <paramref name="grid"/>.</param>
        /// <param name="path">Anchor path list to compact in-place.</param>
        /// <param name="footprintSize">Discrete square unit footprint size in cells (1 for 1x1, 2 for 2x2).</param>
        /// <param name="respectTraversalCosts">When true, line-of-sight will not cut across cells more expensive than the segment endpoints.</param>
        public static void SmoothInPlace(
            IGridMap grid,
            ClearanceMap clearance,
            List<GridCoord> path,
            int footprintSize,
            bool respectTraversalCosts = true)
        {
            if (footprintSize < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(footprintSize), "Footprint size must be at least 1.");
            }

            if (footprintSize == 1)
            {
                SmoothInPlaceInternal(grid, null, path, 1, respectTraversalCosts);
                return;
            }

            if (clearance == null)
            {
                throw new ArgumentNullException(nameof(clearance));
            }

            clearance.EnsureUpToDate(grid);
            SmoothInPlaceInternal(grid, clearance, path, footprintSize, respectTraversalCosts);
        }

        /// <summary>
        /// Checks whether an unobstructed, corner-safe straight line exists between <paramref name="from"/> and <paramref name="to"/>.
        /// </summary>
        /// <param name="grid">Navigation grid.</param>
        /// <param name="clearance">Optional clearance cache (required when <paramref name="footprintSize"/> is greater than 1).</param>
        /// <param name="from">Start anchor coordinate.</param>
        /// <param name="to">End anchor coordinate.</param>
        /// <param name="footprintSize">Square unit footprint size in cells.</param>
        /// <param name="respectTraversalCosts">When true, rejects cells with cost higher than both endpoints.</param>
        /// <returns>True if the segment is completely traversable without clipping corners.</returns>
        public static bool HasLineOfSight(
            IGridMap grid,
            ClearanceMap clearance,
            GridCoord from,
            GridCoord to,
            int footprintSize = 1,
            bool respectTraversalCosts = true)
        {
            if (grid == null)
            {
                throw new ArgumentNullException(nameof(grid));
            }

            if (footprintSize > 1)
            {
                if (clearance == null)
                {
                    throw new ArgumentNullException(nameof(clearance));
                }

                clearance.EnsureUpToDate(grid);
            }

            return HasLineOfSightInternal(grid, footprintSize > 1 ? clearance : null, from, to, footprintSize, respectTraversalCosts);
        }

        private static void SmoothInPlaceInternal(
            IGridMap grid,
            ClearanceMap clearance,
            List<GridCoord> path,
            int footprintSize,
            bool respectTraversalCosts)
        {
            if (grid == null)
            {
                throw new ArgumentNullException(nameof(grid));
            }

            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            if (path.Count <= 2)
            {
                return;
            }

            int writeIndex = 1;
            int anchorIndex = 0;
            int lastIndex = path.Count - 1;

            while (anchorIndex < lastIndex)
            {
                int furthestVisible = anchorIndex + 1;
                GridCoord anchor = path[anchorIndex];

                // Scan backward from the goal so open segments collapse to [start, goal] in a single check.
                for (int candidate = lastIndex; candidate > anchorIndex + 1; candidate--)
                {
                    if (HasLineOfSightInternal(grid, clearance, anchor, path[candidate], footprintSize, respectTraversalCosts))
                    {
                        furthestVisible = candidate;
                        break;
                    }
                }

                path[writeIndex++] = path[furthestVisible];
                anchorIndex = furthestVisible;
            }

            if (writeIndex < path.Count)
            {
                path.RemoveRange(writeIndex, path.Count - writeIndex);
            }
        }

        private static bool HasLineOfSightInternal(
            IGridMap grid,
            ClearanceMap clearance,
            GridCoord from,
            GridCoord to,
            int footprintSize,
            bool respectTraversalCosts)
        {
            if (!IsAnchorTraversable(grid, clearance, from.X, from.Y, footprintSize) ||
                !IsAnchorTraversable(grid, clearance, to.X, to.Y, footprintSize))
            {
                return false;
            }

            if (from == to)
            {
                return true;
            }

            byte maxAllowedCost = byte.MaxValue;
            if (respectTraversalCosts)
            {
                byte startCost = GetFootprintCost(grid, from.X, from.Y, footprintSize);
                byte endCost = GetFootprintCost(grid, to.X, to.Y, footprintSize);
                maxAllowedCost = startCost > endCost ? startCost : endCost;
            }

            int x = from.X;
            int y = from.Y;
            int dx = Math.Abs(to.X - from.X);
            int dy = Math.Abs(to.Y - from.Y);
            int sx = from.X < to.X ? 1 : -1;
            int sy = from.Y < to.Y ? 1 : -1;

            // Integer supercover DDA scaled by 2 * dx * dy avoids floating-point drift on exact corner hits.
            int tMaxX = dy;
            int tMaxY = dx;
            int tDeltaX = dy << 1;
            int tDeltaY = dx << 1;

            while (x != to.X || y != to.Y)
            {
                if (tMaxX < tMaxY)
                {
                    x += sx;
                    tMaxX += tDeltaX;
                    if (!IsCellPermitted(grid, clearance, x, y, footprintSize, maxAllowedCost))
                    {
                        return false;
                    }
                }
                else if (tMaxY < tMaxX)
                {
                    y += sy;
                    tMaxY += tDeltaY;
                    if (!IsCellPermitted(grid, clearance, x, y, footprintSize, maxAllowedCost))
                    {
                        return false;
                    }
                }
                else
                {
                    // Exact corner crossing: both adjacent orthogonal cells must be clear to prevent corner cutting.
                    if (!IsCellPermitted(grid, clearance, x + sx, y, footprintSize, maxAllowedCost) ||
                        !IsCellPermitted(grid, clearance, x, y + sy, footprintSize, maxAllowedCost))
                    {
                        return false;
                    }

                    x += sx;
                    y += sy;
                    tMaxX += tDeltaX;
                    tMaxY += tDeltaY;

                    if (!IsCellPermitted(grid, clearance, x, y, footprintSize, maxAllowedCost))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static bool IsCellPermitted(
            IGridMap grid,
            ClearanceMap clearance,
            int x,
            int y,
            int footprintSize,
            byte maxAllowedCost)
        {
            if (!IsAnchorTraversable(grid, clearance, x, y, footprintSize))
            {
                return false;
            }

            if (maxAllowedCost < byte.MaxValue && GetFootprintCost(grid, x, y, footprintSize) > maxAllowedCost)
            {
                return false;
            }

            return true;
        }

        private static bool IsAnchorTraversable(IGridMap grid, ClearanceMap clearance, int x, int y, int footprintSize)
        {
            return clearance == null
                ? grid.IsWalkable(x, y)
                : clearance.IsTraversable(x, y, footprintSize);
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