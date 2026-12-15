using NUnit.Framework;
using Siphome.RtsPathfinding.Grid;
using Siphome.RtsPathfinding.Pathfinding;
using UnityEngine;

namespace Siphome.RtsPathfinding.Tests
{
    /// <summary>
    /// Unit tests verifying multi-source perimeter flow fields around blocked buildings for 1x1 and 2x2 attackers.
    /// </summary>
    [TestFixture]
    public sealed class ObstacleAttackTests
    {
        /// <summary>
        /// Verifies that attackers on all four sides of a 6x6 building flow directly to their nearest wall face
        /// instead of walking around to a single point on the opposite side.
        /// </summary>
        [Test]
        public void FlowFieldCache_BuildingPerimeter1x1_AllFourSidesApproachNearestFace()
        {
            GridMap grid = new GridMap(24, 24, 0.5f, Vector3.zero);
            GridCoord buildingMin = new GridCoord(9, 9);
            grid.SetStructureFootprint(buildingMin.X, buildingMin.Y, 6, 6, true);

            ClearanceMap clearance = new ClearanceMap();
            clearance.EnsureUpToDate(grid);

            FlowFieldCache cache = new FlowFieldCache(4, grid.CellCount);
            Assert.IsTrue(cache.TryGetOrBuildForFootprint(grid, clearance, buildingMin, 6, 6, 1, out FlowField field));

            // West attacker flows East (+X); East attacker flows West (-X).
            Assert.Greater(field.GetDirection(4, 12).x, 0.5f);
            Assert.Less(field.GetDirection(19, 12).x, -0.5f);

            // South attacker flows North (+Y); North attacker flows South (-Y).
            Assert.Greater(field.GetDirection(12, 4).y, 0.5f);
            Assert.Less(field.GetDirection(12, 19).y, -0.5f);

            // Every face cell adjacent to the 6x6 footprint has zero integration cost.
            Assert.AreEqual(0, field.GetIntegrationCostByIndex(grid.ToIndex(8, 12)));
            Assert.AreEqual(0, field.GetIntegrationCostByIndex(grid.ToIndex(15, 12)));
            Assert.AreEqual(0, field.GetIntegrationCostByIndex(grid.ToIndex(12, 8)));
            Assert.AreEqual(0, field.GetIntegrationCostByIndex(grid.ToIndex(12, 15)));
        }

        /// <summary>
        /// Verifies that 2x2 Knights receive valid 2x2-cleared perimeter seeds around all four sides of a 4x4 building.
        /// </summary>
        [Test]
        public void FlowFieldCache_BuildingPerimeter2x2_KnightsApproachNearestFaceWithClearance()
        {
            GridMap grid = new GridMap(24, 24, 0.5f, Vector3.zero);
            GridCoord buildingMin = new GridCoord(10, 10);
            grid.SetStructureFootprint(buildingMin.X, buildingMin.Y, 4, 4, true);

            ClearanceMap clearance = new ClearanceMap();
            clearance.EnsureUpToDate(grid);

            FlowFieldCache cache = new FlowFieldCache(4, grid.CellCount);
            Assert.IsTrue(cache.TryGetOrBuildForFootprint(grid, clearance, buildingMin, 4, 4, 2, out FlowField field));

            // For a 2x2 unit, the West-touching anchor is x = minX - 2 = 8, East-touching anchor is x = minX + 4 = 14.
            Assert.AreEqual(0, field.GetIntegrationCostByIndex(grid.ToIndex(8, 11)));
            Assert.AreEqual(0, field.GetIntegrationCostByIndex(grid.ToIndex(14, 11)));
            Assert.Greater(field.GetDirection(4, 11).x, 0.5f);
            Assert.Less(field.GetDirection(18, 11).x, -0.5f);
        }
    }
}