using System.Collections.Generic;
using NUnit.Framework;
using Siphome.RtsPathfinding.Grid;
using Siphome.RtsPathfinding.Pathfinding;
using UnityEngine;

namespace Siphome.RtsPathfinding.Tests
{
    /// <summary>
    /// Unit tests verifying <see cref="AStarPathfinder"/> correctness, corner-cutting prevention, and reuse.
    /// </summary>
    [TestFixture]
    public sealed class AStarPathfinderTests
    {
        /// <summary>
        /// Verifies that searching from a cell to itself succeeds with a single-element path.
        /// </summary>
        [Test]
        public void TryFindPath_StartEqualsGoal_ReturnsSingleCellPath()
        {
            GridMap grid = new GridMap(5, 5, 1f, Vector3.zero);
            AStarPathfinder pathfinder = new AStarPathfinder(grid.CellCount);
            List<GridCoord> path = new List<GridCoord>();
            GridCoord start = new GridCoord(2, 2);

            bool found = pathfinder.TryFindPath(grid, start, start, path);

            Assert.IsTrue(found);
            Assert.AreEqual(1, path.Count);
            Assert.AreEqual(start, path[0]);
        }

        /// <summary>
        /// Verifies that out-of-bounds or blocked start/goal cells fail cleanly.
        /// </summary>
        [Test]
        public void TryFindPath_BlockedOrOutOfBoundsEndpoints_ReturnsFalse()
        {
            GridMap grid = new GridMap(5, 5, 1f, Vector3.zero);
            grid.SetTerrainBlocked(4, 4, true);

            AStarPathfinder pathfinder = new AStarPathfinder(grid.CellCount);
            List<GridCoord> path = new List<GridCoord> { new GridCoord(0, 0) };

            Assert.IsFalse(pathfinder.TryFindPath(grid, new GridCoord(0, 0), new GridCoord(4, 4), path));
            Assert.AreEqual(0, path.Count);

            Assert.IsFalse(pathfinder.TryFindPath(grid, new GridCoord(-1, 0), new GridCoord(2, 2), path));
            Assert.AreEqual(0, path.Count);
        }

        /// <summary>
        /// Verifies that completely enclosed goals return false.
        /// </summary>
        [Test]
        public void TryFindPath_UnreachableGoal_ReturnsFalse()
        {
            GridMap grid = new GridMap(5, 5, 1f, Vector3.zero);
            for (int y = 0; y < 5; y++)
            {
                grid.SetTerrainBlocked(2, y, true);
            }

            AStarPathfinder pathfinder = new AStarPathfinder(grid.CellCount);
            List<GridCoord> path = new List<GridCoord>();

            bool found = pathfinder.TryFindPath(grid, new GridCoord(0, 2), new GridCoord(4, 2), path);

            Assert.IsFalse(found);
            Assert.AreEqual(0, path.Count);
        }

        /// <summary>
        /// Verifies that A* does not step diagonally across a blocked adjacent corner.
        /// </summary>
        [Test]
        public void TryFindPath_BlockedCorner_DoesNotCutDiagonal()
        {
            GridMap grid = new GridMap(3, 3, 1f, Vector3.zero);
            grid.SetTerrainBlocked(1, 0, true);

            AStarPathfinder pathfinder = new AStarPathfinder(grid.CellCount);
            List<GridCoord> path = new List<GridCoord>();

            bool found = pathfinder.TryFindPath(grid, new GridCoord(0, 0), new GridCoord(1, 1), path);

            Assert.IsTrue(found);
            Assert.AreEqual(3, path.Count);
            Assert.AreEqual(new GridCoord(0, 0), path[0]);
            Assert.AreEqual(new GridCoord(0, 1), path[1]);
            Assert.AreEqual(new GridCoord(1, 1), path[2]);
        }

        /// <summary>
        /// Verifies that A* routes around expensive terrain when a cheaper detour exists.
        /// </summary>
        [Test]
        public void TryFindPath_HighCostTerrain_PrefersCheaperDetour()
        {
            GridMap grid = new GridMap(5, 3, 1f, Vector3.zero);
            for (int x = 1; x <= 3; x++)
            {
                grid.SetCost(x, 1, 20);
            }

            AStarPathfinder pathfinder = new AStarPathfinder(grid.CellCount);
            List<GridCoord> path = new List<GridCoord>();

            bool found = pathfinder.TryFindPath(grid, new GridCoord(0, 1), new GridCoord(4, 1), path);

            Assert.IsTrue(found);
            for (int i = 0; i < path.Count; i++)
            {
                if (path[i].X >= 1 && path[i].X <= 3)
                {
                    Assert.AreNotEqual(1, path[i].Y);
                }
            }
        }

        /// <summary>
        /// Verifies that reusing the pathfinder across grid growth and terrain edits produces valid paths.
        /// </summary>
        [Test]
        public void TryFindPath_RepeatedQueriesAndCapacityGrowth_RemainsAccurate()
        {
            AStarPathfinder pathfinder = new AStarPathfinder(16);
            List<GridCoord> path = new List<GridCoord>();

            GridMap smallGrid = new GridMap(4, 4, 1f, Vector3.zero);
            Assert.IsTrue(pathfinder.TryFindPath(smallGrid, new GridCoord(0, 0), new GridCoord(3, 3), path));

            GridMap largeGrid = new GridMap(24, 24, 1f, Vector3.zero);
            largeGrid.SetStructureFootprint(10, 0, 2, 18, true);

            bool found = pathfinder.TryFindPath(largeGrid, new GridCoord(0, 0), new GridCoord(23, 0), path);

            Assert.IsTrue(found);
            Assert.AreEqual(new GridCoord(0, 0), path[0]);
            Assert.AreEqual(new GridCoord(23, 0), path[path.Count - 1]);

            for (int i = 0; i < path.Count; i++)
            {
                Assert.IsTrue(largeGrid.IsWalkable(path[i].X, path[i].Y));
            }
        }
    }
}