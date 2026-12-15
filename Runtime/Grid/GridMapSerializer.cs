using System;
using System.IO;
using UnityEngine;

namespace Siphome.RtsPathfinding.Grid
{
    /// <summary>
    /// Binary serializer and deserializer for <see cref="GridMap"/> data including flags, costs, and heightmaps.
    /// </summary>
    public static class GridMapSerializer
    {
        private const uint MagicHeader = 0x53545253; // "SRTS" in little-endian
        private const ushort FormatVersion = 1;

        /// <summary>
        /// Serializes an <see cref="IGridMap"/> into a compact binary byte array.
        /// </summary>
        /// <param name="grid">Source grid to serialize.</param>
        /// <returns>Binary payload ready for asset or file storage.</returns>
        public static byte[] Serialize(IGridMap grid)
        {
            if (grid == null)
            {
                throw new ArgumentNullException(nameof(grid));
            }

            using MemoryStream stream = new MemoryStream(grid.CellCount * (grid.HasHeightData ? 6 : 2) + 32);
            using BinaryWriter writer = new BinaryWriter(stream);

            writer.Write(MagicHeader);
            writer.Write(FormatVersion);
            writer.Write(grid.Width);
            writer.Write(grid.Height);
            writer.Write(grid.CellSize);
            writer.Write(grid.Origin.x);
            writer.Write(grid.Origin.y);
            writer.Write(grid.Origin.z);
            writer.Write(grid.HasHeightData);

            int cellCount = grid.CellCount;
            for (int i = 0; i < cellCount; i++)
            {
                writer.Write((byte)grid.GetFlagsByIndex(i));
            }

            for (int i = 0; i < cellCount; i++)
            {
                writer.Write(grid.GetCostByIndex(i));
            }

            if (grid.HasHeightData)
            {
                for (int i = 0; i < cellCount; i++)
                {
                    writer.Write(grid.GetHeightByIndex(i));
                }
            }

            writer.Flush();
            return stream.ToArray();
        }

        /// <summary>
        /// Reconstructs a <see cref="GridMap"/> from a binary payload produced by <see cref="Serialize"/>.
        /// </summary>
        /// <param name="data">Binary payload bytes.</param>
        /// <returns>Populated <see cref="GridMap"/> instance.</returns>
        public static GridMap Deserialize(byte[] data)
        {
            if (data == null || data.Length < 29)
            {
                throw new ArgumentException("Baked navigation data is null or truncated.", nameof(data));
            }

            using MemoryStream stream = new MemoryStream(data, writable: false);
            using BinaryReader reader = new BinaryReader(stream);

            uint magic = reader.ReadUInt32();
            if (magic != MagicHeader)
            {
                throw new InvalidDataException("Invalid navigation map binary header.");
            }

            ushort version = reader.ReadUInt16();
            if (version != FormatVersion)
            {
                throw new InvalidDataException($"Unsupported navigation map binary version: {version}.");
            }

            int width = reader.ReadInt32();
            int height = reader.ReadInt32();
            float cellSize = reader.ReadSingle();
            Vector3 origin = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            bool hasHeights = reader.ReadBoolean();

            GridMap grid = new GridMap(width, height, cellSize, origin);
            int cellCount = grid.CellCount;

            CellFlags[] flags = new CellFlags[cellCount];
            for (int i = 0; i < cellCount; i++)
            {
                flags[i] = (CellFlags)reader.ReadByte();
            }

            byte[] costs = reader.ReadBytes(cellCount);
            float[] heights = null;
            if (hasHeights)
            {
                heights = new float[cellCount];
                for (int i = 0; i < cellCount; i++)
                {
                    heights[i] = reader.ReadSingle();
                }
            }

            grid.ApplyBakedData(flags, costs, heights);
            return grid;
        }
    }
}