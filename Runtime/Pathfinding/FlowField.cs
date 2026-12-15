using System;
using Siphome.RtsPathfinding.Grid;
using UnityEngine;

namespace Siphome.RtsPathfinding.Pathfinding
{
    /// <summary>
    /// Stores precomputed Dijkstra integration costs and normalized 2D movement directions for a target cell.
    /// </summary>
    public sealed class FlowField
    {
        private int[] _integrationCosts;
        private Vector2[] _directions;

        /// <summary>
        /// Gets the grid width associated with this flow field.
        /// </summary>
        public int Width { get; private set; }

        /// <summary>
        /// Gets the grid height associated with this flow field.
        /// </summary>
        public int Height { get; private set; }

        /// <summary>
        /// Gets the <see cref="IGridMap.Version"/> snapshot from when this flow field was generated.
        /// </summary>
        public int GridVersion { get; private set; }

        /// <summary>
        /// Gets the discrete square footprint size (in cells) this flow field was built for.
        /// </summary>
        public int FootprintSize { get; private set; } = 1;

        /// <summary>
        /// Gets the target anchor cell coordinate for which this flow field was built.
        /// </summary>
        public GridCoord Target { get; private set; }

        internal int[] IntegrationCostsBuffer => _integrationCosts;
        internal Vector2[] DirectionsBuffer => _directions;

        /// <summary>
        /// Initializes a new <see cref="FlowField"/> with an optional initial cell capacity.
        /// </summary>
        /// <param name="initialCapacity">Initial buffer capacity in cells.</param>
        public FlowField(int initialCapacity = 256)
        {
            int capacity = Math.Max(16, initialCapacity);
            _integrationCosts = new int[capacity];
            _directions = new Vector2[capacity];
        }

        /// <summary>
        /// Gets the integration distance cost for the specified flat cell index.
        /// </summary>
        /// <param name="index">Flat cell index within bounds.</param>
        /// <returns>Integration cost, or <see cref="int.MaxValue"/> if unreachable.</returns>
        public int GetIntegrationCostByIndex(int index)
        {
            return _integrationCosts[index];
        }

        /// <summary>
        /// Checks whether the specified grid anchor cell can reach <see cref="Target"/>.
        /// </summary>
        /// <param name="x">Horizontal grid index.</param>
        /// <param name="y">Vertical grid index.</param>
        /// <returns>True if in bounds and reachable; otherwise false.</returns>
        public bool IsReachable(int x, int y)
        {
            if ((uint)x >= (uint)Width || (uint)y >= (uint)Height)
            {
                return false;
            }

            return _integrationCosts[y * Width + x] < int.MaxValue;
        }

        /// <summary>
        /// Gets the normalized XZ movement direction stored for the specified anchor cell.
        /// </summary>
        /// <param name="x">Horizontal grid index.</param>
        /// <param name="y">Vertical grid index.</param>
        /// <returns>Normalized direction vector (X, Z), or zero if out of bounds, target, or unreachable.</returns>
        public Vector2 GetDirection(int x, int y)
        {
            if ((uint)x >= (uint)Width || (uint)y >= (uint)Height)
            {
                return Vector2.zero;
            }

            return _directions[y * Width + x];
        }

        /// <summary>
        /// Samples the discrete flow direction at a world-space unit center using the field's <see cref="FootprintSize"/>.
        /// </summary>
        /// <param name="grid">Navigation grid used for coordinate conversion.</param>
        /// <param name="worldPosition">World-space unit center position.</param>
        /// <returns>Normalized direction vector (X, Z).</returns>
        public Vector2 SampleDirectionWorld(IGridMap grid, Vector3 worldPosition)
        {
            GridCoord coord = FootprintSize <= 1
                ? grid.WorldToGrid(worldPosition)
                : ClearanceMap.WorldToAnchor(grid, worldPosition, FootprintSize);

            return GetDirection(coord.X, coord.Y);
        }

        /// <summary>
        /// Samples a bilinearly smoothed flow direction in open areas while falling back to corner-safe
        /// discrete cell directions adjacent to obstacles or the target cell.
        /// </summary>
        /// <param name="grid">Navigation grid used for coordinate conversion.</param>
        /// <param name="worldPosition">World-space unit center position.</param>
        /// <returns>Normalized direction vector (X, Z).</returns>
        public Vector2 SampleDirectionSmoothWorld(IGridMap grid, Vector3 worldPosition)
        {
            float invCell = 1f / grid.CellSize;
            float anchorShift = FootprintSize * 0.5f;

            float gx = (worldPosition.x - grid.Origin.x) * invCell - anchorShift;
            float gy = (worldPosition.z - grid.Origin.z) * invCell - anchorShift;

            int x0 = Mathf.FloorToInt(gx);
            int y0 = Mathf.FloorToInt(gy);
            int x1 = x0 + 1;
            int y1 = y0 + 1;

            if (!IsReachable(x0, y0) || !IsReachable(x1, y0) || !IsReachable(x0, y1) || !IsReachable(x1, y1))
            {
                return SampleDirectionWorld(grid, worldPosition);
            }

            if ((x0 == Target.X || x1 == Target.X) && (y0 == Target.Y || y1 == Target.Y))
            {
                return SampleDirectionWorld(grid, worldPosition);
            }

            float tx = gx - x0;
            float ty = gy - y0;
            float invTx = 1f - tx;
            float invTy = 1f - ty;

            Vector2 d00 = _directions[y0 * Width + x0];
            Vector2 d10 = _directions[y0 * Width + x1];
            Vector2 d01 = _directions[y1 * Width + x0];
            Vector2 d11 = _directions[y1 * Width + x1];

            Vector2 blended =
                d00 * (invTx * invTy) +
                d10 * (tx * invTy) +
                d01 * (invTx * ty) +
                d11 * (tx * ty);

            float sqrMag = blended.sqrMagnitude;
            if (sqrMag < 1e-4f)
            {
                return SampleDirectionWorld(grid, worldPosition);
            }

            return blended / Mathf.Sqrt(sqrMag);
        }

        internal void Reset(int width, int height, int gridVersion, GridCoord target, int footprintSize)
        {
            int requiredCount = width * height;
            if (_integrationCosts.Length < requiredCount)
            {
                _integrationCosts = new int[requiredCount];
                _directions = new Vector2[requiredCount];
            }

            Width = width;
            Height = height;
            GridVersion = gridVersion;
            Target = target;
            FootprintSize = footprintSize;

            Array.Fill(_integrationCosts, int.MaxValue, 0, requiredCount);
            Array.Fill(_directions, Vector2.zero, 0, requiredCount);
        }
    }
}