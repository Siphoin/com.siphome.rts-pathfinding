using System;
using NUnit.Framework;
using Siphome.RtsPathfinding.Grid;
using UnityEngine;

namespace Siphome.RtsPathfinding.Tests
{
    /// <summary>
    /// Unit tests verifying binary <see cref="GridMapSerializer"/> round-trips and terrain height interpolation.
    /// </summary>
    [TestFixture]
    public sealed class GridMapSerializerTests
    {
        /// <summary>
        /// Verifies that flags, costs, dimensions, and heightmaps survive binary serialization intact.
        /// </summary>
        [Test]
        public void SerializeAndDeserialize_WithHeightData_RoundTripsExactly()
        {
            GridMap original = new GridMap(6, 5, 0.5f, new Vector3(-3f, 2f, -4f));
            original.SetTerrainBlocked(1, 2, true);
            original.SetStructureFootprint(3, 1, 2, 2, true);
            original.SetCost(0, 0, 7);

            float[] heights = new float[original.CellCount];
            for (int i = 0; i < heights.Length; i++)
            {
                heights[i] = 2f + i * 0.25f;
            }

            original.SetHeights(heights);

            byte[] payload = GridMapSerializer.Serialize(original);
            GridMap restored = GridMapSerializer.Deserialize(payload);

            Assert.AreEqual(original.Width, restored.Width);
            Assert.AreEqual(original.Height, restored.Height);
            Assert.AreEqual(original.CellSize, restored.CellSize, 1e-5f);
            Assert.AreEqual(original.Origin, restored.Origin);
            Assert.IsTrue(restored.HasHeightData);

            for (int i = 0; i < original.CellCount; i++)
            {
                Assert.AreEqual(original.GetFlagsByIndex(i), restored.GetFlagsByIndex(i));
                Assert.AreEqual(original.GetCostByIndex(i), restored.GetCostByIndex(i));
                Assert.AreEqual(original.GetHeightByIndex(i), restored.GetHeightByIndex(i), 1e-5f);
            }
        }

        /// <summary>
        /// Verifies that <see cref="GridMap.SampleHeightWorld"/> bilinearly interpolates between cell centers.
        /// </summary>
        [Test]
        public void SampleHeightWorld_BetweenCellCenters_InterpolatesBilinearly()
        {
            GridMap grid = new GridMap(2, 2, 2f, Vector3.zero);
            grid.SetHeights(new[] { 0f, 4f, 2f, 6f });

            // Exact center between all 4 cells (x=2, z=2) should equal the average height (0+4+2+6)/4 = 3.
            float centerHeight = grid.SampleHeightWorld(2f, 2f);
            Assert.AreEqual(3f, centerHeight, 1e-4f);

            // Cell (0,0) center is at (1, 1) -> height 0.
            Assert.AreEqual(0f, grid.SampleHeightWorld(1f, 1f), 1e-4f);
        }

        /// <summary>
        /// Verifies that corrupted payloads are rejected safely.
        /// </summary>
        [Test]
        public void Deserialize_CorruptHeader_ThrowsInvalidDataException()
        {
            byte[] badPayload = new byte[40];
            Assert.Throws<System.IO.InvalidDataException>(() => GridMapSerializer.Deserialize(badPayload));
        }
    }
}