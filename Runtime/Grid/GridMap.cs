using System;
using UnityEngine;

namespace Siphome.RtsPathfinding.Grid
{
    /// <summary>
    /// Flat-array 2D navigation grid supporting static terrain flags, traversal costs,
    /// optional baked terrain heights, and reference-counted dynamic structure footprints.
    /// </summary>
    public sealed class GridMap : IGridMap
    {
        private readonly CellFlags[] _flags;
        private readonly byte[] _costs;
        private readonly ushort[] _structureRefCounts;
        private readonly float _inverseCellSize;
        private float[] _heights;
        private byte _maxCellCost = 1;

        /// <inheritdoc />
        public int Width { get; }

        /// <inheritdoc />
        public int Height { get; }

        /// <inheritdoc />
        public int CellCount { get; }

        /// <inheritdoc />
        public float CellSize { get; }

        /// <inheritdoc />
        public Vector3 Origin { get; }

        /// <inheritdoc />
        public int Version { get; private set; }

        /// <inheritdoc />
        public bool HasHeightData => _heights != null;

        internal CellFlags[] FlagsBuffer => _flags;
        internal byte[] CostsBuffer => _costs;
        internal byte MaxCellCost => _maxCellCost;

        /// <summary>
        /// Initializes a new <see cref="GridMap"/> with uniform default traversal costs.
        /// </summary>
        /// <param name="width">Number of cells along the X axis.</param>
        /// <param name="height">Number of cells along the Z axis.</param>
        /// <param name="cellSize">World-space side length of a cell.</param>
        /// <param name="origin">World-space bottom-left corner of cell (0, 0).</param>
        public GridMap(int width, int height, float cellSize, Vector3 origin)
        {
            if (width <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(width), "Grid width must be positive.");
            }

            if (height <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(height), "Grid height must be positive.");
            }

            if (cellSize <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(cellSize), "Cell size must be positive.");
            }

            Width = width;
            Height = height;
            CellCount = width * height;
            CellSize = cellSize;
            _inverseCellSize = 1f / cellSize;
            Origin = origin;

            _flags = new CellFlags[CellCount];
            _costs = new byte[CellCount];
            _structureRefCounts = new ushort[CellCount];

            for (int i = 0; i < CellCount; i++)
            {
                _costs[i] = 1;
            }

            Version = 1;
        }

        /// <inheritdoc />
        public bool InBounds(int x, int y)
        {
            return (uint)x < (uint)Width && (uint)y < (uint)Height;
        }

        /// <inheritdoc />
        public bool InBounds(GridCoord coord)
        {
            return InBounds(coord.X, coord.Y);
        }

        /// <inheritdoc />
        public int ToIndex(int x, int y)
        {
            return y * Width + x;
        }

        /// <inheritdoc />
        public GridCoord ToCoord(int index)
        {
            int y = index / Width;
            int x = index - y * Width;
            return new GridCoord(x, y);
        }

        /// <inheritdoc />
        public GridCoord WorldToGrid(Vector3 worldPosition)
        {
            int x = Mathf.FloorToInt((worldPosition.x - Origin.x) * _inverseCellSize);
            int y = Mathf.FloorToInt((worldPosition.z - Origin.z) * _inverseCellSize);
            return new GridCoord(x, y);
        }

        /// <inheritdoc />
        public Vector3 GridToWorld(GridCoord coord, float worldY = 0f)
        {
            float worldX = Origin.x + (coord.X + 0.5f) * CellSize;
            float worldZ = Origin.z + (coord.Y + 0.5f) * CellSize;
            return new Vector3(worldX, worldY, worldZ);
        }

        /// <inheritdoc />
        public bool IsWalkable(int x, int y)
        {
            if (!InBounds(x, y))
            {
                return false;
            }

            return (_flags[y * Width + x] & CellFlags.ImpassableMask) == CellFlags.None;
        }

        /// <inheritdoc />
        public bool IsWalkableByIndex(int index)
        {
            return (_flags[index] & CellFlags.ImpassableMask) == CellFlags.None;
        }

        /// <inheritdoc />
        public CellFlags GetFlagsByIndex(int index)
        {
            return _flags[index];
        }

        /// <inheritdoc />
        public byte GetCostByIndex(int index)
        {
            return _costs[index];
        }

        /// <inheritdoc />
        public float GetHeightByIndex(int index)
        {
            return _heights != null ? _heights[index] : Origin.y;
        }

        /// <inheritdoc />
        public float SampleHeightWorld(float worldX, float worldZ)
        {
            if (_heights == null)
            {
                return Origin.y;
            }

            float gx = (worldX - Origin.x) * _inverseCellSize - 0.5f;
            float gy = (worldZ - Origin.z) * _inverseCellSize - 0.5f;

            int x0 = Mathf.Clamp(Mathf.FloorToInt(gx), 0, Width - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(gy), 0, Height - 1);
            int x1 = Mathf.Min(x0 + 1, Width - 1);
            int y1 = Mathf.Min(y0 + 1, Height - 1);

            float tx = Mathf.Clamp01(gx - x0);
            float ty = Mathf.Clamp01(gy - y0);

            float h00 = _heights[y0 * Width + x0];
            float h10 = _heights[y0 * Width + x1];
            float h01 = _heights[y1 * Width + x0];
            float h11 = _heights[y1 * Width + x1];

            float hx0 = h00 + (h10 - h00) * tx;
            float hx1 = h01 + (h11 - h01) * tx;
            return hx0 + (hx1 - hx0) * ty;
        }

        /// <summary>
        /// Assigns baked world-space surface height samples matching <see cref="CellCount"/>.
        /// </summary>
        /// <param name="heights">Flat height array indexed by <see cref="ToIndex"/>.</param>
        public void SetHeights(float[] heights)
        {
            if (heights == null)
            {
                _heights = null;
                Version++;
                return;
            }

            if (heights.Length != CellCount)
            {
                throw new ArgumentException($"Height array length ({heights.Length}) must equal CellCount ({CellCount}).", nameof(heights));
            }

            _heights = new float[CellCount];
            Array.Copy(heights, _heights, CellCount);
            Version++;
        }

        /// <summary>
        /// Bulk-applies pre-baked flags, costs, and optional height samples onto the grid.
        /// </summary>
        /// <param name="flags">Flat cell flags array.</param>
        /// <param name="costs">Flat cell cost array.</param>
        /// <param name="heights">Optional flat cell heights array, or null for flat grids.</param>
        public void ApplyBakedData(CellFlags[] flags, byte[] costs, float[] heights)
        {
            if (flags == null || flags.Length != CellCount)
            {
                throw new ArgumentException("Flags array length must match CellCount.", nameof(flags));
            }

            if (costs == null || costs.Length != CellCount)
            {
                throw new ArgumentException("Costs array length must match CellCount.", nameof(costs));
            }

            Array.Copy(flags, _flags, CellCount);
            _maxCellCost = 1;

            for (int i = 0; i < CellCount; i++)
            {
                byte clampedCost = costs[i] < 1 ? (byte)1 : costs[i];
                _costs[i] = clampedCost;
                if (clampedCost > _maxCellCost)
                {
                    _maxCellCost = clampedCost;
                }

                _structureRefCounts[i] = (_flags[i] & CellFlags.BlockedStructure) != CellFlags.None ? (ushort)1 : (ushort)0;
            }

            SetHeights(heights);
        }

        /// <summary>
        /// Sets or clears the static terrain obstacle flag for a cell.
        /// </summary>
        /// <param name="x">Horizontal grid index.</param>
        /// <param name="y">Vertical grid index.</param>
        /// <param name="blocked">True to mark as blocked terrain; false to clear.</param>
        public void SetTerrainBlocked(int x, int y, bool blocked)
        {
            if (!InBounds(x, y))
            {
                return;
            }

            int index = y * Width + x;
            CellFlags current = _flags[index];
            CellFlags updated = blocked
                ? current | CellFlags.BlockedTerrain
                : current & ~CellFlags.BlockedTerrain;

            if (updated != current)
            {
                _flags[index] = updated;
                Version++;
            }
        }

        /// <summary>
        /// Sets the traversal cost multiplier for a cell.
        /// </summary>
        /// <param name="x">Horizontal grid index.</param>
        /// <param name="y">Vertical grid index.</param>
        /// <param name="cost">Traversal cost (clamped to at least 1).</param>
        public void SetCost(int x, int y, byte cost)
        {
            if (!InBounds(x, y))
            {
                return;
            }

            byte clamped = cost < 1 ? (byte)1 : cost;
            int index = y * Width + x;
            if (_costs[index] != clamped)
            {
                _costs[index] = clamped;
                if (clamped > _maxCellCost)
                {
                    _maxCellCost = clamped;
                }

                Version++;
            }
        }

        /// <summary>
        /// Increments or decrements the dynamic structure occupancy over a rectangular footprint.
        /// </summary>
        /// <param name="minX">Minimum horizontal grid index (inclusive).</param>
        /// <param name="minY">Minimum vertical grid index (inclusive).</param>
        /// <param name="sizeX">Footprint width in cells.</param>
        /// <param name="sizeY">Footprint height in cells.</param>
        /// <param name="occupy">True when placing a structure; false when removing it.</param>
        public void SetStructureFootprint(int minX, int minY, int sizeX, int sizeY, bool occupy)
        {
            int maxX = Math.Min(Width, minX + sizeX);
            int maxY = Math.Min(Height, minY + sizeY);
            int startX = Math.Max(0, minX);
            int startY = Math.Max(0, minY);
            bool mutated = false;

            for (int y = startY; y < maxY; y++)
            {
                int rowOffset = y * Width;
                for (int x = startX; x < maxX; x++)
                {
                    int index = rowOffset + x;
                    if (occupy)
                    {
                        if (_structureRefCounts[index] == 0)
                        {
                            _flags[index] |= CellFlags.BlockedStructure;
                            mutated = true;
                        }

                        if (_structureRefCounts[index] < ushort.MaxValue)
                        {
                            _structureRefCounts[index]++;
                        }
                    }
                    else if (_structureRefCounts[index] > 0)
                    {
                        _structureRefCounts[index]--;
                        if (_structureRefCounts[index] == 0)
                        {
                            _flags[index] &= ~CellFlags.BlockedStructure;
                            mutated = true;
                        }
                    }
                }
            }

            if (mutated)
            {
                Version++;
            }
        }
    }
}