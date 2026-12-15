using System.Collections.Generic;
using NUnit.Framework;
using Siphome.RtsPathfinding.Grid;
using Siphome.RtsPathfinding.Pathfinding;
using UnityEngine;

namespace Siphome.RtsPathfinding.Tests
{
    /// <summary>
    /// Unit tests verifying <see cref="PathSmoother"/> string pulling, corner-cutting safety,
    /// weighted terrain cost preservation, and 2x2 clearance compliance.
    /// </summary>
    [TestFixture]
    public sealed class PathSmootherTests
    {
        /// <summary>
        /// Verifies that an open-grid diagonal A* path collapses down to exactly two points [start, goal].
        /// </summary>
        [Test]
        public void SmoothInPlace_OpenGridDiagonal_CollapsesToTwoPoints()
        {
            GridMap grid = new GridMap(12, 12, 1f, Vector3.zero);
            AStarPathfinder pathfinder = new AStarPathfinder(grid.CellCount);
            List<GridCoord> path = new List<GridCoord>();

            GridCoord start = new GridCoord(1, 1);
            GridCoord goal = new GridCoord(10, 5);

            Assert.IsTrue(pathfinder.TryFindPath(grid, start, goal, path));
            Assert.Greater(path.Count, 2);

            PathSmoother.SmoothInPlace(grid, path);

            Assert.AreEqual(2, path.Count);
            Assert.AreEqual(start, path[0]);
            Assert.AreEqual(goal, path[1]);
        }

        /// <summary>
        /// Verifies that Supercover DDA rejects exact diagonal corner crossings next to a blocked cell.
        /// </summary>
        [Test]
        public void HasLineOfSight_DiagonalPastBlockedCorner_ReturnsFalse()
        {
            GridMap grid = new GridMap(4, 4, 1f, Vector3.zero);
            grid.SetTerrainBlocked(1, 0, true);

            bool clear = PathSmoother.HasLineOfSight(grid, null, new GridCoord(0, 0), new GridCoord(2, 2));
            Assert.IsFalse(clear);
        }

        /// <summary>
        /// Verifies that smoothing preserves detours around expensive terrain when respectTraversalCosts is true.
        /// </summary>
        [Test]
        public void SmoothInPlace_HighCostTerrain_PreservesDetourWhenCostRespected()
        {
            GridMap grid = new GridMap(9, 5, 1f, Vector3.zero);
            for (int x = 2; x <= 6; x++)
            {
                grid.SetCost(x, 2, 15);
            }

            AStarPathfinder pathfinder = new AStarPathfinder(grid.CellCount);
            List<GridCoord> costSafePath = new List<GridCoord>();
            List<GridCoord> ignoreCostPath = new List<GridCoord>();

            GridCoord start = new GridCoord(0, 2);
            GridCoord goal = new GridCoord(8, 2);

            Assert.IsTrue(pathfinder.TryFindPath(grid, start, goal, costSafePath));
            ignoreCostPath.AddRange(costSafePath);

            PathSmoother.SmoothInPlace(grid, costSafePath, respectTraversalCosts: true);
            Assert.Greater(costSafePath.Count, 2);

            PathSmoother.SmoothInPlace(grid, ignoreCostPath, respectTraversalCosts: false);
            Assert.AreEqual(2, ignoreCostPath.Count);
        }

        /// <summary>
        /// Verifies that 2x2 string pulling never shortcuts through a 1-cell narrow gap.
        /// </summary>
        [Test]
        public void SmoothInPlace_Footprint2x2_NeverCutsThroughOneCellGap()
        {
            GridMap grid = new GridMap(10, 10, 1f, Vector3.zero);
            for (int y = 0; y < 10; y++)
            {
                if (y == 5 || y == 1 || y == 2)
                {
                    continue;
                }

                grid.SetTerrainBlocked(5, y, true);
            }

            ClearanceMap clearance = new ClearanceMap();
            AStarPathfinder pathfinder = new AStarPathfinder(grid.CellCount);
            List<GridCoord> path = new List<GridCoord>();

            GridCoord start = new GridCoord(2, 5);
            GridCoord goal = new GridCoord(7, 5);

            Assert.IsTrue(pathfinder.TryFindPath(grid, clearance, start, goal, 2, path));
            int originalCount = path.Count;

            PathSmoother.SmoothInPlace(grid, clearance, path, 2);

            Assert.Less(path.Count, originalCount);
            Assert.Greater(path.Count, 2);
            Assert.AreEqual(start, path[0]);
            Assert.AreEqual(goal, path[path.Count - 1]);

            for (int i = 0; i < path.Count - 1; i++)
            {
                Assert.IsTrue(PathSmoother.HasLineOfSight(grid, clearance, path[i], path[i + 1], 2));
            }
        }
    }
}