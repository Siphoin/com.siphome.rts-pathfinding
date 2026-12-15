using NUnit.Framework;
using Siphome.RtsPathfinding.Avoidance;
using Siphome.RtsPathfinding.Grid;
using Siphome.RtsPathfinding.Pathfinding;
using UnityEngine;

namespace Siphome.RtsPathfinding.Tests
{
    /// <summary>
    /// Unit tests verifying <see cref="CrowdSimulator"/> lifecycle, deadlock breaking, wall clamping, and flow steering.
    /// </summary>
    [TestFixture]
    public sealed class CrowdSimulatorTests
    {
        /// <summary>
        /// Verifies O(1) add/remove lifecycle and stable agent handle preservation across swap-remove.
        /// </summary>
        [Test]
        public void AddAndRemoveAgent_MaintainsStableIdsOnSwapRemove()
        {
            CrowdSimulator simulator = new CrowdSimulator();
            int id0 = simulator.AddAgent(new Vector2(1f, 1f), 0.4f, 5f);
            int id1 = simulator.AddAgent(new Vector2(3f, 3f), 0.4f, 5f);
            int id2 = simulator.AddAgent(new Vector2(5f, 5f), 0.4f, 5f);

            Assert.AreEqual(3, simulator.ActiveCount);
            Assert.IsTrue(simulator.RemoveAgent(id1));
            Assert.AreEqual(2, simulator.ActiveCount);

            Assert.IsFalse(simulator.IsValidAgent(id1));
            Assert.IsTrue(simulator.IsValidAgent(id0));
            Assert.IsTrue(simulator.IsValidAgent(id2));
            Assert.AreEqual(new Vector2(5f, 5f), simulator.GetAgent(id2).Position);

            int idReused = simulator.AddAgent(new Vector2(7f, 7f), 0.4f, 5f);
            Assert.AreEqual(id1, idReused);
            Assert.AreEqual(3, simulator.ActiveCount);
        }

        /// <summary>
        /// Verifies that two agents placed at the exact same coordinate separate cleanly without NaN values.
        /// </summary>
        [Test]
        public void Step_CoincidentAgents_SeparateWithoutNaN()
        {
            GridMap grid = new GridMap(10, 10, 1f, Vector3.zero);
            CrowdSimulator simulator = new CrowdSimulator();

            int a = simulator.AddAgent(new Vector2(5f, 5f), 0.5f, 4f);
            int b = simulator.AddAgent(new Vector2(5f, 5f), 0.5f, 4f);

            for (int i = 0; i < 15; i++)
            {
                simulator.Step(grid, 1f / 60f);
            }

            Vector2 posA = simulator.GetAgent(a).Position;
            Vector2 posB = simulator.GetAgent(b).Position;

            Assert.IsFalse(float.IsNaN(posA.x) || float.IsNaN(posA.y));
            Assert.IsFalse(float.IsNaN(posB.x) || float.IsNaN(posB.y));
            Assert.GreaterOrEqual(Vector2.Distance(posA, posB), 0.95f);
        }

        /// <summary>
        /// Verifies that head-on approaching agents steer laterally past each other without deadlocking.
        /// </summary>
        [Test]
        public void Step_HeadOnAgents_PassEachOtherViaTangentialBias()
        {
            GridMap grid = new GridMap(16, 10, 1f, Vector3.zero);
            CrowdSimulator simulator = new CrowdSimulator();

            int left = simulator.AddAgent(new Vector2(3f, 5f), 0.4f, 5f);
            int right = simulator.AddAgent(new Vector2(11f, 5f), 0.4f, 5f);

            simulator.SetDesiredDirection(left, Vector2.right);
            simulator.SetDesiredDirection(right, Vector2.left);

            for (int i = 0; i < 150; i++)
            {
                simulator.Step(grid, 1f / 60f);
            }

            Vector2 posLeft = simulator.GetAgent(left).Position;
            Vector2 posRight = simulator.GetAgent(right).Position;

            Assert.Greater(posLeft.x, 8f);
            Assert.Less(posRight.x, 6f);
            Assert.GreaterOrEqual(Vector2.Distance(posLeft, posRight), 0.78f);
        }

        /// <summary>
        /// Verifies that agents cannot be pushed into blocked structure cells or outside grid boundaries.
        /// </summary>
        [Test]
        public void Step_AgentDrivenIntoBlockedCell_ClampsOutsideObstacle()
        {
            GridMap grid = new GridMap(8, 8, 1f, Vector3.zero);
            grid.SetStructureFootprint(4, 3, 2, 2, true);

            CrowdSimulator simulator = new CrowdSimulator();
            float radius = 0.4f;
            int agent = simulator.AddAgent(new Vector2(3.2f, 4f), radius, 6f);
            simulator.SetDesiredDirection(agent, Vector2.right);

            for (int i = 0; i < 90; i++)
            {
                simulator.Step(grid, 1f / 60f);
            }

            Vector2 pos = simulator.GetAgent(agent).Position;
            Assert.LessOrEqual(pos.x, 4f - radius + 1e-3f);
            Assert.GreaterOrEqual(pos.x, radius - 1e-3f);
            Assert.GreaterOrEqual(pos.y, radius - 1e-3f);
        }

        /// <summary>
        /// Verifies that a group of 25 agents steered by a <see cref="FlowField"/> reaches the target area cleanly.
        /// </summary>
        [Test]
        public void Step_FlowFieldDrivenCrowd_ConvergesAroundObstacles()
        {
            GridMap grid = new GridMap(20, 20, 1f, Vector3.zero);
            grid.SetStructureFootprint(9, 4, 2, 12, true);

            FlowFieldGenerator generator = new FlowFieldGenerator(grid.CellCount);
            FlowField flowField = new FlowField(grid.CellCount);
            GridCoord targetCoord = new GridCoord(16, 10);
            Assert.IsTrue(generator.Generate(grid, targetCoord, flowField));

            Vector3 targetWorld3 = grid.GridToWorld(targetCoord);
            Vector2 targetWorld = new Vector2(targetWorld3.x, targetWorld3.z);

            CrowdSimulator simulator = new CrowdSimulator();
            int[] agents = new int[25];
            for (int i = 0; i < 25; i++)
            {
                int row = i / 5;
                int col = i % 5;
                Vector2 spawn = new Vector2(2f + col * 1.1f, 8f + row * 1.1f);
                agents[i] = simulator.AddAgent(spawn, 0.4f, 6f);
            }

            const float stopRadius = 2.6f;
            for (int frame = 0; frame < 420; frame++)
            {
                for (int i = 0; i < agents.Length; i++)
                {
                    Vector2 pos = simulator.GetAgent(agents[i]).Position;
                    if (Vector2.Distance(pos, targetWorld) <= stopRadius)
                    {
                        simulator.SetDesiredDirection(agents[i], Vector2.zero);
                    }
                    else
                    {
                        Vector2 dir = flowField.SampleDirectionWorld(grid, new Vector3(pos.x, 0f, pos.y));
                        simulator.SetDesiredDirection(agents[i], dir);
                    }
                }

                simulator.Step(grid, 1f / 60f);
            }

            for (int i = 0; i < agents.Length; i++)
            {
                Vector2 pos = simulator.GetAgent(agents[i]).Position;
                GridCoord cell = grid.WorldToGrid(new Vector3(pos.x, 0f, pos.y));

                Assert.IsTrue(grid.IsWalkable(cell.X, cell.Y));
                Assert.LessOrEqual(Vector2.Distance(pos, targetWorld), 4.5f);
            }
        }
    }
}