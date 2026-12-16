using System;
using NUnit.Framework;
using Siphome.RtsPathfinding.Avoidance;
using Siphome.RtsPathfinding.Grid;
using UnityEngine;

namespace Siphome.RtsPathfinding.Tests
{
    /// <summary>
    /// Unit tests verifying zero-GC spatial contact, radius, closest-agent, and range queries on <see cref="CrowdSimulator"/>.
    /// </summary>
    [TestFixture]
    public sealed class SpatialQueryTests
    {
        /// <summary>
        /// Verifies that <see cref="CrowdSimulator.QueryTouchingAgents"/> returns only touching or in-range neighbors.
        /// </summary>
        [Test]
        public void QueryTouchingAgents_ReturnsOnlyNeighborsWithinRange()
        {
            GridMap grid = new GridMap(20, 20, 1f, Vector3.zero);
            CrowdSimulator sim = new CrowdSimulator();

            int attacker = sim.AddAgent(new Vector2(5f, 5f), 0.4f, 5f);
            int touchingEnemy = sim.AddAgent(new Vector2(5.82f, 5f), 0.4f, 5f); // Edge gap = 0.02m
            int farEnemy = sim.AddAgent(new Vector2(9f, 5f), 0.4f, 5f);

            Span<int> buffer = stackalloc int[8];
            int count = sim.QueryTouchingAgents(attacker, extraRange: 0.05f, buffer);

            Assert.AreEqual(1, count);
            Assert.AreEqual(touchingEnemy, buffer[0]);

            Assert.IsTrue(sim.AreAgentsInRange(attacker, touchingEnemy, 0.05f));
            Assert.IsFalse(sim.AreAgentsInRange(attacker, farEnemy, 0.5f));

            sim.Step(grid, 1f / 60f);
            Assert.IsTrue(sim.TryGetClosestAgent(new Vector2(5f, 5f), 2f, out int closestId, out _, excludeAgentId: attacker));
            Assert.AreEqual(touchingEnemy, closestId);
        }

        /// <summary>
        /// Verifies building AABB range queries and blocked cell contact detection.
        /// </summary>
        [Test]
        public void BuildingAndObstacleCollision_DetectsMeleeRangeAndWallContact()
        {
            GridMap grid = new GridMap(20, 20, 0.5f, Vector3.zero);
            GridCoord buildingMin = new GridCoord(8, 8); // World AABB: [4..6, 4..6]
            grid.SetStructureFootprint(buildingMin.X, buildingMin.Y, 4, 4, true);

            CrowdSimulator sim = new CrowdSimulator();
            Vector2 aabbMin = new Vector2(4f, 4f);
            Vector2 aabbMax = new Vector2(6f, 6f);

            int meleeUnit = sim.AddAgent(new Vector2(3.55f, 5f), 0.4f, 5f); // Edge gap to x=4 is 0.05m
            int rangedUnit = sim.AddAgent(new Vector2(2.0f, 5f), 0.4f, 5f); // Edge gap to x=4 is 1.60m

            Assert.IsTrue(sim.IsAgentInAabbRange(meleeUnit, aabbMin, aabbMax, 0.10f));
            Assert.IsFalse(sim.IsAgentInAabbRange(rangedUnit, aabbMin, aabbMax, 0.50f));
            Assert.IsTrue(sim.IsAgentInAabbRange(rangedUnit, aabbMin, aabbMax, 2.00f));

            Assert.IsTrue(sim.IsAgentTouchingBlockedCell(grid, meleeUnit, 0.08f, out GridCoord hitCell));
            Assert.AreEqual(8, hitCell.X);
            Assert.IsFalse(sim.IsAgentTouchingBlockedCell(grid, rangedUnit, 0.08f, out _));

            Span<int> hits = stackalloc int[8];
            int count = sim.QueryAgentsInAabbRange(aabbMin, aabbMax, 0.25f, hits);
            Assert.AreEqual(1, count);
            Assert.AreEqual(meleeUnit, hits[0]);
        }
    }
}