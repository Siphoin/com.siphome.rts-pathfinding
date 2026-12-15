using NUnit.Framework;
using Siphome.RtsPathfinding.Grid;
using Siphome.RtsPathfinding.Pathfinding;
using UnityEngine;

namespace Siphome.RtsPathfinding.Tests
{
    /// <summary>
    /// Unit tests verifying <see cref="FlowFieldGenerator"/> and <see cref="FlowField"/> traversal behavior.
    /// </summary>
    [TestFixture]
    public sealed class FlowFieldGeneratorTests
    {
        /// <summary>
        /// Verifies that generating a flow field for a blocked or out-of-bounds target returns false.
        /// </summary>
        [Test]
        public void Generate_InvalidTarget_ReturnsFalse()
        {
            GridMap grid = new GridMap(5, 5, 1f, Vector3.zero);
            grid.SetTerrainBlocked(2, 2, true);

            FlowFieldGenerator generator = new FlowFieldGenerator(grid.CellCount);
            FlowField field = new FlowField(grid.CellCount);

            Assert.IsFalse(generator.Generate(grid, new GridCoord(2, 2), field));
            Assert.IsFalse(generator.Generate(grid, new GridCoord(5, 0), field));
        }

        /// <summary>
        /// Verifies target zero cost, version snapshot, and unreachable island handling.
        /// </summary>
        [Test]
        public void Generate_UnreachableIsland_RemainsMarkedUnreachable()
        {
            GridMap grid = new GridMap(6, 6, 1f, Vector3.zero);
            for (int y = 0; y < 6; y++)
            {
                grid.SetTerrainBlocked(3, y, true);
            }

            FlowFieldGenerator generator = new FlowFieldGenerator(grid.CellCount);
            FlowField field = new FlowField(grid.CellCount);
            GridCoord target = new GridCoord(5, 5);

            Assert.IsTrue(generator.Generate(grid, target, field));
            Assert.AreEqual(grid.Version, field.GridVersion);
            Assert.AreEqual(0, field.GetIntegrationCostByIndex(grid.ToIndex(target.X, target.Y)));
            Assert.AreEqual(Vector2.zero, field.GetDirection(target.X, target.Y));

            Assert.IsTrue(field.IsReachable(4, 2));
            Assert.IsFalse(field.IsReachable(1, 2));
            Assert.AreEqual(int.MaxValue, field.GetIntegrationCostByIndex(grid.ToIndex(1, 2)));
            Assert.AreEqual(Vector2.zero, field.GetDirection(1, 2));
        }

        /// <summary>
        /// Verifies that flow directions respect corner-cutting rules around diagonal obstacles.
        /// </summary>
        [Test]
        public void Generate_BlockedCorner_DoesNotPointIntoWallCorner()
        {
            GridMap grid = new GridMap(3, 3, 1f, Vector3.zero);
            grid.SetTerrainBlocked(1, 0, true);

            FlowFieldGenerator generator = new FlowFieldGenerator(grid.CellCount);
            FlowField field = new FlowField(grid.CellCount);

            Assert.IsTrue(generator.Generate(grid, new GridCoord(1, 1), field));

            Vector2 dir = field.GetDirection(0, 0);
            Assert.AreEqual(0f, dir.x, 1e-4f);
            Assert.AreEqual(1f, dir.y, 1e-4f);
        }

        /// <summary>
        /// Verifies that following discrete flow directions from any reachable cell converges to the target.
        /// </summary>
        [Test]
        public void Generate_ComplexObstacleMap_FlowsToTargetWithoutLoops()
        {
            GridMap grid = new GridMap(10, 10, 1f, Vector3.zero);
            grid.SetStructureFootprint(4, 2, 2, 6, true);
            grid.SetStructureFootprint(2, 6, 2, 1, true);

            FlowFieldGenerator generator = new FlowFieldGenerator(grid.CellCount);
            FlowField field = new FlowField(grid.CellCount);
            GridCoord target = new GridCoord(8, 5);

            Assert.IsTrue(generator.Generate(grid, target, field));

            GridCoord cursor = new GridCoord(1, 4);
            int maxSteps = grid.CellCount;

            for (int step = 0; step < maxSteps; step++)
            {
                if (cursor == target)
                {
                    break;
                }

                Vector2 dir = field.GetDirection(cursor.X, cursor.Y);
                Assert.Greater(dir.sqrMagnitude, 0.5f);

                int nextX = cursor.X + Mathf.RoundToInt(dir.x);
                int nextY = cursor.Y + Mathf.RoundToInt(dir.y);
                cursor = new GridCoord(nextX, nextY);

                Assert.IsTrue(grid.IsWalkable(cursor.X, cursor.Y));
            }

            Assert.AreEqual(target, cursor);
        }
    }
}