using System.Collections.Generic;
using NUnit.Framework;
using Siphome.RtsPathfinding.Avoidance;
using Siphome.RtsPathfinding.Grid;
using Siphome.RtsPathfinding.Pathfinding;
using UnityEngine;

namespace Siphome.RtsPathfinding.Tests
{
    /// <summary>
    /// Unit tests covering <see cref="ClearanceMap"/>, multi-cell (2x2) A* and FlowField routing,
    /// smooth flow sampling, kinematic anchors, and velocity turn-rate limiting.
    /// </summary>
    [TestFixture]
    public sealed class ClearanceAndSurroundTests
    {
        /// <summary>
        /// Verifies that <see cref="ClearanceMap"/> computes exact square footprint clearances around obstacles and grid borders.
        /// </summary>
        [Test]
        public void ClearanceMap_ObstacleAndBorders_ComputesExactSquareSizes()
        {
            GridMap grid = new GridMap(5, 5, 1f, Vector3.zero);
            grid.SetTerrainBlocked(2, 2, true);

            ClearanceMap clearance = new ClearanceMap();
            clearance.EnsureUpToDate(grid);

            Assert.AreEqual(grid.Version, clearance.CachedGridVersion);
            Assert.AreEqual(0, clearance.GetClearance(2, 2));
            Assert.AreEqual(1, clearance.GetClearance(1, 1));
            Assert.AreEqual(2, clearance.GetClearance(0, 0));
            Assert.AreEqual(2, clearance.GetClearance(3, 0));
            Assert.AreEqual(1, clearance.GetClearance(4, 4));
        }

        /// <summary>
        /// Verifies that anchor-world conversions round-trip accurately for 2x2 footprints.
        /// </summary>
        [Test]
        public void ClearanceMap_AnchorConversionsFor2x2_RoundTripAccurately()
        {
            GridMap grid = new GridMap(20, 20, 0.5f, new Vector3(-5f, 0f, -5f));
            GridCoord expectedAnchor = new GridCoord(7, 11);

            Vector3 worldCenter = ClearanceMap.AnchorToWorldCenter(grid, expectedAnchor, 2, 0.25f);
            GridCoord resolvedAnchor = ClearanceMap.WorldToAnchor(grid, worldCenter, 2);

            Assert.AreEqual(expectedAnchor, resolvedAnchor);
            Assert.AreEqual(0.25f, worldCenter.y, 1e-4f);
        }

        /// <summary>
        /// Verifies that 1x1 A* uses a 1-cell gap while 2x2 A* automatically routes around it through a 2-cell gap.
        /// </summary>
        [Test]
        public void AStarPathfinder_2x2Footprint_BypassesOneCellGap()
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
            List<GridCoord> path1x1 = new List<GridCoord>();
            List<GridCoord> path2x2 = new List<GridCoord>();

            GridCoord start = new GridCoord(3, 5);
            GridCoord goal = new GridCoord(7, 5);

            Assert.IsTrue(pathfinder.TryFindPath(grid, start, goal, path1x1));
            Assert.IsTrue(path1x1.Contains(new GridCoord(5, 5)));

            Assert.IsTrue(pathfinder.TryFindPath(grid, clearance, start, goal, 2, path2x2));
            Assert.IsFalse(path2x2.Contains(new GridCoord(5, 5)));
            Assert.IsTrue(path2x2.Contains(new GridCoord(5, 1)));
        }

        /// <summary>
        /// Verifies that a 2x2 flow field routes around a 1-cell gap and converges to the target anchor.
        /// </summary>
        [Test]
        public void FlowFieldGenerator_2x2Footprint_RoutesAroundOneCellGap()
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
            FlowFieldGenerator generator = new FlowFieldGenerator(grid.CellCount);
            FlowField field = new FlowField(grid.CellCount);
            GridCoord targetAnchor = new GridCoord(7, 5);

            Assert.IsTrue(generator.Generate(grid, clearance, targetAnchor, 2, field));
            Assert.AreEqual(2, field.FootprintSize);
            Assert.IsFalse(field.IsReachable(5, 5));
            Assert.IsTrue(field.IsReachable(5, 1));

            GridCoord cursor = new GridCoord(3, 5);
            for (int step = 0; step < grid.CellCount; step++)
            {
                if (cursor == targetAnchor)
                {
                    break;
                }

                Vector2 dir = field.GetDirection(cursor.X, cursor.Y);
                Assert.Greater(dir.sqrMagnitude, 0.5f);

                cursor = new GridCoord(cursor.X + Mathf.RoundToInt(dir.x), cursor.Y + Mathf.RoundToInt(dir.y));
                Assert.IsTrue(clearance.IsTraversable(cursor.X, cursor.Y, 2));
            }

            Assert.AreEqual(targetAnchor, cursor);
        }

        /// <summary>
        /// Verifies that smooth bilinear flow sampling returns normalized directions in open space.
        /// </summary>
        [Test]
        public void FlowField_SampleDirectionSmoothWorld_ReturnsNormalizedDirection()
        {
            GridMap grid = new GridMap(12, 12, 1f, Vector3.zero);
            FlowFieldGenerator generator = new FlowFieldGenerator(grid.CellCount);
            FlowField field = new FlowField(grid.CellCount);

            Assert.IsTrue(generator.Generate(grid, new GridCoord(9, 9), field));

            Vector2 dir = field.SampleDirectionSmoothWorld(grid, new Vector3(3.25f, 0f, 4.75f));
            Assert.AreEqual(1f, dir.magnitude, 1e-3f);
            Assert.Greater(dir.x, 0f);
            Assert.Greater(dir.y, 0f);
        }

        /// <summary>
        /// Verifies that a kinematic agent remains immovable while dynamic agents push outward around its collision circle.
        /// </summary>
        [Test]
        public void CrowdSimulator_KinematicTargetSurrounded_RemainsImmovable()
        {
            GridMap grid = new GridMap(12, 12, 1f, Vector3.zero);
            CrowdSimulator simulator = new CrowdSimulator();

            Vector2 heroOrigin = new Vector2(6f, 6f);
            int heroId = simulator.AddAgent(heroOrigin, 0.5f, 0f, isKinematic: true);

            int[] knights =
            {
                simulator.AddAgent(new Vector2(5.2f, 6f), 0.45f, 6f),
                simulator.AddAgent(new Vector2(6.8f, 6f), 0.45f, 6f),
                simulator.AddAgent(new Vector2(6f, 5.2f), 0.45f, 6f),
                simulator.AddAgent(new Vector2(6f, 6.8f), 0.45f, 6f)
            };

            Vector2[] inwardDirs = { Vector2.right, Vector2.left, Vector2.up, Vector2.down };
            for (int step = 0; step < 60; step++)
            {
                for (int i = 0; i < knights.Length; i++)
                {
                    simulator.SetDesiredDirection(knights[i], inwardDirs[i]);
                }

                simulator.Step(grid, 1f / 60f);
            }

            Assert.AreEqual(heroOrigin.x, simulator.GetAgent(heroId).Position.x, 1e-4f);
            Assert.AreEqual(heroOrigin.y, simulator.GetAgent(heroId).Position.y, 1e-4f);

            for (int i = 0; i < knights.Length; i++)
            {
                float dist = Vector2.Distance(simulator.GetAgent(knights[i]).Position, heroOrigin);
                Assert.GreaterOrEqual(dist, 0.92f);
            }
        }

        /// <summary>
        /// Verifies that <see cref="CrowdAvoidanceSettings.MaxTurnDegreesPerSecond"/> prevents instant 180-degree velocity snaps.
        /// </summary>
        [Test]
        public void CrowdSimulator_TurnRateLimited_PreventsInstantReversal()
        {
            GridMap grid = new GridMap(16, 16, 1f, Vector3.zero);
            CrowdAvoidanceSettings settings = new CrowdAvoidanceSettings
            {
                Acceleration = 40f,
                MaxTurnDegreesPerSecond = 180f
            };

            CrowdSimulator simulator = new CrowdSimulator(settings);
            int agentId = simulator.AddAgent(new Vector2(8f, 8f), 0.4f, 6f);

            simulator.SetDesiredDirection(agentId, Vector2.right);
            for (int i = 0; i < 30; i++)
            {
                simulator.Step(grid, 1f / 60f);
            }

            Assert.Greater(simulator.GetAgent(agentId).Velocity.x, 4f);

            // Issue an immediate 180-degree reversal and verify the velocity turns smoothly rather than snapping negative.
            simulator.SetDesiredDirection(agentId, Vector2.left);
            simulator.Step(grid, 1f / 60f);

            Assert.Greater(simulator.GetAgent(agentId).Velocity.x, 0f);
        }
    }
}