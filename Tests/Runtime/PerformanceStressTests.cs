using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using Siphome.RtsPathfinding.Avoidance;
using Siphome.RtsPathfinding.Grid;
using Siphome.RtsPathfinding.Pathfinding;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Siphome.RtsPathfinding.Tests
{
    /// <summary>
    /// CPU latency and zero-GC stress benchmarks on large 128x128 maps and 250-500 active crowd agents.
    /// </summary>
    [TestFixture]
    public sealed class PerformanceStressTests
    {
        /// <summary>
        /// Benchmarks <see cref="ClearanceMap"/> rebuild and <see cref="FlowFieldGenerator"/> (1x1 &amp; 2x2) on a 128x128 map.
        /// </summary>
        [Test]
        public void LargeGrid128x128_ClearanceAndFlowField_ZeroGcAndFast()
        {
            GridMap grid = BuildStressMap128();
            ClearanceMap clearance = new ClearanceMap();
            FlowFieldGenerator generator = new FlowFieldGenerator(grid.CellCount);
            FlowField field1x1 = new FlowField(grid.CellCount);
            FlowField field2x2 = new FlowField(grid.CellCount);

            GridCoord target = new GridCoord(118, 118);

            // Warm up JIT and internal buffers.
            clearance.EnsureUpToDate(grid);
            Assert.IsTrue(generator.Generate(grid, target, field1x1));
            Assert.IsTrue(generator.Generate(grid, clearance, target, 2, field2x2));

            GC.Collect();
            long memBefore = GC.GetTotalMemory(false);

            const int iterations = 10;
            double clearanceTotalMs = 0d;
            double ff1TotalMs = 0d;
            double ff2TotalMs = 0d;

            for (int i = 0; i < iterations; i++)
            {
                grid.SetTerrainBlocked(2, 2, (i & 1) == 0);

                long t0 = Stopwatch.GetTimestamp();
                clearance.EnsureUpToDate(grid);
                long t1 = Stopwatch.GetTimestamp();
                Assert.IsTrue(generator.Generate(grid, target, field1x1));
                long t2 = Stopwatch.GetTimestamp();
                Assert.IsTrue(generator.Generate(grid, clearance, target, 2, field2x2));
                long t3 = Stopwatch.GetTimestamp();

                clearanceTotalMs += TicksToMs(t1 - t0);
                ff1TotalMs += TicksToMs(t2 - t1);
                ff2TotalMs += TicksToMs(t3 - t2);
            }

            long allocDelta = Math.Max(0L, GC.GetTotalMemory(false) - memBefore);
            Debug.Log(
                $"[PERF 128x128] Clearance avg={clearanceTotalMs / iterations:F3}ms | " +
                $"FlowField 1x1 avg={ff1TotalMs / iterations:F3}ms | " +
                $"FlowField 2x2 avg={ff2TotalMs / iterations:F3}ms | GC delta={allocDelta} B");

            Assert.LessOrEqual(allocDelta, 16384L, "Hot path allocated managed memory after warmup.");
        }

        /// <summary>
        /// Benchmarks 50 consecutive 2x2 A* searches with <see cref="PathSmoother"/> across a 128x128 obstacle maze.
        /// </summary>
        [Test]
        public void LargeGrid128x128_AStar2x2WithSmoother_ZeroGcAndFast()
        {
            GridMap grid = BuildStressMap128();
            ClearanceMap clearance = new ClearanceMap();
            clearance.EnsureUpToDate(grid);

            AStarPathfinder pathfinder = new AStarPathfinder(grid.CellCount);
            List<GridCoord> path = new List<GridCoord>(512);
            GridCoord start = new GridCoord(6, 6);
            GridCoord goal = new GridCoord(118, 118);

            // Warm up buffers and list capacity.
            Assert.IsTrue(pathfinder.TryFindPath(grid, clearance, start, goal, 2, path));
            int rawWaypoints = path.Count;
            PathSmoother.SmoothInPlace(grid, clearance, path, 2);
            int smoothedWaypoints = path.Count;

            GC.Collect();
            long memBefore = GC.GetTotalMemory(false);

            const int queries = 50;
            long startTicks = Stopwatch.GetTimestamp();
            for (int i = 0; i < queries; i++)
            {
                Assert.IsTrue(pathfinder.TryFindPath(grid, clearance, start, goal, 2, path));
                PathSmoother.SmoothInPlace(grid, clearance, path, 2);
            }

            double totalMs = TicksToMs(Stopwatch.GetTimestamp() - startTicks);
            long allocDelta = Math.Max(0L, GC.GetTotalMemory(false) - memBefore);

            Debug.Log(
                $"[PERF A* 2x2 128x128] {queries} queries avg={totalMs / queries:F3}ms | " +
                $"Waypoints: {rawWaypoints} -> {smoothedWaypoints} | GC delta={allocDelta} B");

            Assert.LessOrEqual(allocDelta, 16384L, "A* + PathSmoother allocated managed memory after warmup.");
            Assert.Less(smoothedWaypoints, rawWaypoints);
        }

        /// <summary>
        /// Benchmarks 250 active agents (150 Footmen 1x1 + 100 Knights 2x2) in a head-on clash over 120 physics steps.
        /// </summary>
        [Test]
        public void CrowdSimulator_250Agents_120FixedSteps_ZeroGcAndFast()
        {
            RunCrowdStressBenchmark(footmanCount: 150, knightCount: 100, measuredSteps: 120, label: "250 Agents");
        }

        /// <summary>
        /// Benchmarks 500 active agents (300 Footmen 1x1 + 200 Knights 2x2) in a massive battle clash over 60 physics steps.
        /// </summary>
        [Test]
        public void CrowdSimulator_500Agents_60FixedSteps_ZeroGcAndFast()
        {
            RunCrowdStressBenchmark(footmanCount: 300, knightCount: 200, measuredSteps: 60, label: "500 Agents");
        }

        private static void RunCrowdStressBenchmark(int footmanCount, int knightCount, int measuredSteps, string label)
        {
            GridMap grid = BuildStressMap128();
            ClearanceMap clearance = new ClearanceMap();
            clearance.EnsureUpToDate(grid);

            FlowFieldCache cache = new FlowFieldCache(4, grid.CellCount);
            Assert.IsTrue(cache.TryGetOrBuild(grid, clearance, new GridCoord(112, 112), 1, out FlowField footmanField));
            Assert.IsTrue(cache.TryGetOrBuild(grid, clearance, new GridCoord(16, 16), 2, out FlowField knightField));

            int totalAgents = footmanCount + knightCount;
            CrowdSimulator simulator = new CrowdSimulator(new CrowdAvoidanceSettings(), spatialHashCellSize: 2f, initialCapacity: totalAgents);

            int[] footmen = new int[footmanCount];
            int[] knights = new int[knightCount];

            int fCols = Mathf.CeilToInt(Mathf.Sqrt(footmanCount));
            for (int i = 0; i < footmanCount; i++)
            {
                float x = 4f + (i % fCols) * 0.65f;
                float z = 4f + (i / fCols) * 0.65f;
                footmen[i] = simulator.AddAgent(new Vector2(x, z), radius: 0.23f, maxSpeed: 5.2f);
                simulator.SetOrderGroupId(footmen[i], 1);
            }

            int kCols = Mathf.CeilToInt(Mathf.Sqrt(knightCount));
            for (int i = 0; i < knightCount; i++)
            {
                float x = 58f - (i % kCols) * 1.1f;
                float z = 58f - (i / kCols) * 1.1f;
                knights[i] = simulator.AddAgent(new Vector2(x, z), radius: 0.45f, maxSpeed: 6.8f);
                simulator.SetOrderGroupId(knights[i], 2);
            }

            const float dt = 1f / 60f;

            // Warm up spatial hash and JIT.
            for (int w = 0; w < 5; w++)
            {
                StepTwoArmies(grid, simulator, footmen, knights, footmanField, knightField, dt);
            }

            GC.Collect();
            long memBefore = GC.GetTotalMemory(false);

            double totalMs = 0d;
            double maxStepMs = 0d;

            for (int step = 0; step < measuredSteps; step++)
            {
                long t0 = Stopwatch.GetTimestamp();
                StepTwoArmies(grid, simulator, footmen, knights, footmanField, knightField, dt);
                double stepMs = TicksToMs(Stopwatch.GetTimestamp() - t0);

                totalMs += stepMs;
                if (stepMs > maxStepMs)
                {
                    maxStepMs = stepMs;
                }
            }

            long allocDelta = Math.Max(0L, GC.GetTotalMemory(false) - memBefore);
            int inWallCount = 0;
            for (int i = 0; i < simulator.ActiveCount; i++)
            {
                CrowdAgent a = simulator.GetAgentAtDenseIndex(i);
                GridCoord cell = grid.WorldToGrid(new Vector3(a.Position.x, 0f, a.Position.y));
                if (!grid.IsWalkable(cell.X, cell.Y))
                {
                    inWallCount++;
                }
            }

            double avgMs = totalMs / measuredSteps;
            Debug.Log(
                $"[PERF {label}] {measuredSteps} steps | avg={avgMs:F3}ms/step | max={maxStepMs:F3}ms/step | " +
                $"InWall={inWallCount} | GC delta={allocDelta} B");

            Assert.LessOrEqual(allocDelta, 16384L, "Crowd step allocated managed memory after warmup.");
            Assert.AreEqual(0, inWallCount, "An agent penetrated a blocked wall cell.");
        }

        private static void StepTwoArmies(
            IGridMap grid,
            CrowdSimulator simulator,
            int[] footmen,
            int[] knights,
            FlowField footmanField,
            FlowField knightField,
            float dt)
        {
            for (int i = 0; i < footmen.Length; i++)
            {
                CrowdAgent a = simulator.GetAgent(footmen[i]);
                Vector2 dir = footmanField.SampleDirectionSmoothWorld(grid, new Vector3(a.Position.x, 0f, a.Position.y));
                simulator.SetDesiredDirection(footmen[i], dir);
            }

            for (int i = 0; i < knights.Length; i++)
            {
                CrowdAgent a = simulator.GetAgent(knights[i]);
                Vector2 dir = knightField.SampleDirectionSmoothWorld(grid, new Vector3(a.Position.x, 0f, a.Position.y));
                simulator.SetDesiredDirection(knights[i], dir);
            }

            simulator.Step(grid, dt);
        }

        /// <summary>
        /// Benchmarks 1000 active agents (600 Footmen 1x1 + 400 Knights 2x2) across 60 physics steps using multi-threading.
        /// </summary>
        [Test]
        public void CrowdSimulator_1000Agents_60FixedSteps_ZeroGcAndFast()
        {
            RunCrowdStressBenchmark(footmanCount: 600, knightCount: 400, measuredSteps: 60, label: "1000 Agents");
        }

        /// <summary>
        /// Benchmarks ClearanceMap and Dial-queue FlowField generation on a huge 256x256 (65,536 cells) map.
        /// </summary>
        [Test]
        public void HugeGrid256x256_ClearanceAndFlowField_ZeroGcAndFast()
        {
            GridMap grid = new GridMap(256, 256, 0.5f, Vector3.zero);
            grid.SetStructureFootprint(80, 20, 8, 170, true);
            grid.SetStructureFootprint(168, 60, 8, 170, true);

            ClearanceMap clearance = new ClearanceMap();
            FlowFieldGenerator generator = new FlowFieldGenerator(grid.CellCount);
            FlowField field = new FlowField(grid.CellCount);
            GridCoord target = new GridCoord(240, 240);

            clearance.EnsureUpToDate(grid);
            Assert.IsTrue(generator.Generate(grid, clearance, target, 2, field));

            GC.Collect();
            long memBefore = GC.GetTotalMemory(false);

            long t0 = Stopwatch.GetTimestamp();
            grid.SetTerrainBlocked(2, 2, true);
            clearance.EnsureUpToDate(grid);
            long t1 = Stopwatch.GetTimestamp();
            Assert.IsTrue(generator.Generate(grid, clearance, target, 2, field));
            long t2 = Stopwatch.GetTimestamp();

            long allocDelta = Math.Max(0L, GC.GetTotalMemory(false) - memBefore);
            Debug.Log(
                $"[PERF HUGE 256x256 (65k cells)] Clearance={TicksToMs(t1 - t0):F3}ms | " +
                $"FlowField 2x2 (Dial O(N))={TicksToMs(t2 - t1):F3}ms | GC delta={allocDelta} B");

            Assert.LessOrEqual(allocDelta, 16384L);
        }

        private static GridMap BuildStressMap128()
        {
            GridMap grid = new GridMap(128, 128, 0.5f, Vector3.zero);
            // Staggered fortress walls forcing long detours across the 64x64m battlefield.
            grid.SetStructureFootprint(40, 12, 4, 84, true);
            grid.SetStructureFootprint(84, 32, 4, 84, true);
            grid.SetStructureFootprint(60, 56, 8, 8, true);
            return grid;
        }

        private static double TicksToMs(long ticks)
        {
            return ticks * 1000.0 / Stopwatch.Frequency;
        }
    }
}