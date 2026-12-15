using NUnit.Framework;
using Siphome.RtsPathfinding.Avoidance;
using Siphome.RtsPathfinding.Grid;
using Siphome.RtsPathfinding.Pathfinding;
using UnityEngine;

namespace Siphome.RtsPathfinding.Tests
{
    /// <summary>
    /// Unit tests verifying <see cref="FlowFieldCache"/> LRU caching/invalidation,
    /// cross-squad <see cref="CrowdAgent.OrderGroupId"/> isolation, and mixed 1x1/2x2 flow fields.
    /// </summary>
    [TestFixture]
    public sealed class MultiSquadFlowFieldTests
    {
        /// <summary>
        /// Verifies cache hits, grid-version invalidation, and LRU eviction without reallocating pooled fields.
        /// </summary>
        [Test]
        public void FlowFieldCache_HitsInvalidationAndLruEviction_WorkAsExpected()
        {
            GridMap grid = new GridMap(10, 10, 1f, Vector3.zero);
            ClearanceMap clearance = new ClearanceMap();
            clearance.EnsureUpToDate(grid);

            FlowFieldCache cache = new FlowFieldCache(maxCachedFields: 2, initialCellCapacity: grid.CellCount);

            Assert.IsTrue(cache.TryGetOrBuild(grid, clearance, new GridCoord(8, 8), 1, out FlowField fieldA));
            Assert.AreEqual(1, cache.CacheMisses);
            Assert.AreEqual(0, cache.CacheHits);

            Assert.IsTrue(cache.TryGetOrBuild(grid, clearance, new GridCoord(8, 8), 1, out FlowField fieldAHit));
            Assert.AreSame(fieldA, fieldAHit);
            Assert.AreEqual(1, cache.CacheHits);

            // Second distinct key fills capacity 2.
            Assert.IsTrue(cache.TryGetOrBuild(grid, clearance, new GridCoord(2, 2), 2, out FlowField fieldB));
            Assert.AreNotSame(fieldA, fieldB);
            Assert.AreEqual(2, cache.CacheMisses);

            // Mutating the grid invalidates fieldA and rebuilds it in place (same buffer instance).
            grid.SetTerrainBlocked(5, 5, true);
            clearance.EnsureUpToDate(grid);

            Assert.IsTrue(cache.TryGetOrBuild(grid, clearance, new GridCoord(8, 8), 1, out FlowField fieldARebuilt));
            Assert.AreSame(fieldA, fieldARebuilt);
            Assert.AreEqual(grid.Version, fieldARebuilt.GridVersion);
            Assert.AreEqual(3, cache.CacheMisses);

            // Third distinct key evicts the least recently used entry (fieldB) and reuses its buffer.
            Assert.IsTrue(cache.TryGetOrBuild(grid, clearance, new GridCoord(1, 8), 1, out FlowField fieldC));
            Assert.AreSame(fieldB, fieldC);
            Assert.AreEqual(4, cache.CacheMisses);
        }

        /// <summary>
        /// Verifies that a moving squad does not trigger blocked-by-settled arrival propagation against an idle squad from another order group.
        /// </summary>
        [Test]
        public void CrowdSimulator_DifferentOrderGroups_DoNotTriggerCrossSquadSettling()
        {
            GridMap grid = new GridMap(16, 10, 1f, Vector3.zero);
            CrowdSimulator simulator = new CrowdSimulator();

            int squadAIdle = simulator.AddAgent(new Vector2(6f, 5f), 0.45f, 5f);
            simulator.SetOrderGroupId(squadAIdle, 1);
            simulator.SetSettled(squadAIdle, true);

            int squadBRunner = simulator.AddAgent(new Vector2(4.9f, 5f), 0.45f, 5f);
            simulator.SetOrderGroupId(squadBRunner, 2);
            simulator.SetDesiredDirection(squadBRunner, Vector2.right);

            simulator.Step(grid, 1f / 60f);

            // Squad B has a different OrderGroupId, so it must NOT report blocked-by-settled against Squad A.
            Assert.IsFalse(simulator.IsBlockedBySettledNeighbor(squadBRunner));

            // Now move an agent from the SAME OrderGroupId (1) into Squad A -> must report blocked.
            int squadAMember = simulator.AddAgent(new Vector2(5.05f, 5f), 0.45f, 5f);
            simulator.SetOrderGroupId(squadAMember, 1);
            simulator.SetDesiredDirection(squadAMember, Vector2.right);

            simulator.Step(grid, 1f / 60f);
            Assert.IsTrue(simulator.IsBlockedBySettledNeighbor(squadAMember));
        }

        /// <summary>
        /// Verifies that 1x1 and 2x2 flow fields for the same target anchor coexist in <see cref="FlowFieldCache"/> with distinct routes.
        /// </summary>
        [Test]
        public void FlowFieldCache_Mixed1x1And2x2SameTarget_ProduceDistinctRoutes()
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
            clearance.EnsureUpToDate(grid);

            FlowFieldCache cache = new FlowFieldCache(4, grid.CellCount);
            GridCoord target = new GridCoord(7, 5);

            Assert.IsTrue(cache.TryGetOrBuild(grid, clearance, target, 1, out FlowField field1x1));
            Assert.IsTrue(cache.TryGetOrBuild(grid, clearance, target, 2, out FlowField field2x2));

            Assert.AreNotSame(field1x1, field2x2);
            Assert.IsTrue(field1x1.IsReachable(5, 5));
            Assert.IsFalse(field2x2.IsReachable(5, 5));
            Assert.IsTrue(field2x2.IsReachable(5, 1));
        }
    }
}