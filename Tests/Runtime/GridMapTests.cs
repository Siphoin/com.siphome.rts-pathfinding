using System;
using NUnit.Framework;
using Siphome.RtsPathfinding.Grid;
using UnityEngine;

namespace Siphome.RtsPathfinding.Tests
{
    /// <summary>
    /// Unit tests verifying <see cref="GridMap"/> coordinate conversions, ref-counted footprints, and bounds checks.
    /// </summary>
    [TestFixture]
    public sealed class GridMapTests
    {
        /// <summary>
        /// Verifies that invalid constructor dimensions or cell sizes throw <see cref="ArgumentOutOfRangeException"/>.
        /// </summary>
        [Test]
        public void Constructor_InvalidDimensions_ThrowsArgumentOutOfRangeException()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new GridMap(0, 10, 1f, Vector3.zero));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GridMap(10, -2, 1f, Vector3.zero));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GridMap(10, 10, 0f, Vector3.zero));
        }

        /// <summary>
        /// Verifies world-to-grid and grid-to-world conversions with a non-zero origin and non-unit cell size.
        /// </summary>
        [Test]
        public void CoordinateConversion_WithOffsetOriginAndCellSize_RoundTripsCorrectly()
        {
            Vector3 origin = new Vector3(-10f, 0f, -5f);
            GridMap grid = new GridMap(8, 6, 2.5f, origin);

            GridCoord coord = new GridCoord(3, 4);
            Vector3 worldCenter = grid.GridToWorld(coord, 1.5f);

            Assert.AreEqual(-10f + 3.5f * 2.5f, worldCenter.x, 1e-4f);
            Assert.AreEqual(1.5f, worldCenter.y, 1e-4f);
            Assert.AreEqual(-5f + 4.5f * 2.5f, worldCenter.z, 1e-4f);
            Assert.AreEqual(coord, grid.WorldToGrid(worldCenter));
        }

        /// <summary>
        /// Verifies flat index conversions at grid boundaries.
        /// </summary>
        [Test]
        public void IndexConversion_RoundTripsAtCorners()
        {
            GridMap grid = new GridMap(12, 7, 1f, Vector3.zero);
            GridCoord expected = new GridCoord(11, 6);

            int index = grid.ToIndex(expected.X, expected.Y);
            Assert.AreEqual(grid.CellCount - 1, index);
            Assert.AreEqual(expected, grid.ToCoord(index));
        }

        /// <summary>
        /// Verifies that <see cref="GridMap.Version"/> increments only on actual state mutations.
        /// </summary>
        [Test]
        public void SetTerrainBlocked_IdempotentCallsDoNotIncrementVersion()
        {
            GridMap grid = new GridMap(4, 4, 1f, Vector3.zero);
            int initialVersion = grid.Version;

            grid.SetTerrainBlocked(1, 1, true);
            Assert.AreEqual(initialVersion + 1, grid.Version);
            Assert.IsFalse(grid.IsWalkable(1, 1));

            grid.SetTerrainBlocked(1, 1, true);
            Assert.AreEqual(initialVersion + 1, grid.Version);

            grid.SetTerrainBlocked(1, 1, false);
            Assert.AreEqual(initialVersion + 2, grid.Version);
            Assert.IsTrue(grid.IsWalkable(1, 1));
        }

        /// <summary>
        /// Verifies that overlapping structure footprints keep shared cells blocked until all occupants are removed.
        /// </summary>
        [Test]
        public void SetStructureFootprint_OverlappingBuildings_RespectsReferenceCounting()
        {
            GridMap grid = new GridMap(6, 6, 1f, Vector3.zero);

            grid.SetStructureFootprint(1, 1, 2, 2, true);
            grid.SetStructureFootprint(2, 2, 2, 2, true);

            Assert.IsFalse(grid.IsWalkable(2, 2));
            Assert.AreEqual(CellFlags.BlockedStructure, grid.GetFlagsByIndex(grid.ToIndex(2, 2)));

            // Removing the first structure must leave the overlapping cell (2, 2) blocked.
            grid.SetStructureFootprint(1, 1, 2, 2, false);
            Assert.IsTrue(grid.IsWalkable(1, 1));
            Assert.IsFalse(grid.IsWalkable(2, 2));
            Assert.IsFalse(grid.IsWalkable(3, 3));

            grid.SetStructureFootprint(2, 2, 2, 2, false);
            Assert.IsTrue(grid.IsWalkable(2, 2));
            Assert.IsTrue(grid.IsWalkable(3, 3));
        }

        /// <summary>
        /// Verifies that partially out-of-bounds structure footprints clamp cleanly without throwing.
        /// </summary>
        [Test]
        public void SetStructureFootprint_OutOfBoundsOverlap_ClampsSafely()
        {
            GridMap grid = new GridMap(4, 4, 1f, Vector3.zero);

            Assert.DoesNotThrow(() => grid.SetStructureFootprint(-1, -1, 3, 3, true));
            Assert.IsFalse(grid.IsWalkable(0, 0));
            Assert.IsFalse(grid.IsWalkable(1, 1));
            Assert.IsTrue(grid.IsWalkable(2, 2));
        }

        /// <summary>
        /// Verifies that traversal costs below 1 are clamped to 1.
        /// </summary>
        [Test]
        public void SetCost_ZeroCost_ClampsToMinimumOne()
        {
            GridMap grid = new GridMap(3, 3, 1f, Vector3.zero);
            grid.SetCost(1, 1, 0);

            Assert.AreEqual(1, grid.GetCostByIndex(grid.ToIndex(1, 1)));
        }
    }
}