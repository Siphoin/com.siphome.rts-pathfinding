using System;
using UnityEngine;

namespace Siphome.RtsPathfinding.Grid
{
    /// <summary>
    /// Computes and caches square clearance values for each grid cell so multi-cell units (e.g. 2x2 Knights)
    /// only navigate through passages wide enough for their discrete footprint.
    /// </summary>
    public sealed class ClearanceMap
    {
        private byte[] _clearances;
        private int _width;
        private int _height;
        private int _cachedGridVersion = -1;

        /// <summary>
        /// Gets the grid width of the cached clearance map.
        /// </summary>
        public int Width => _width;

        /// <summary>
        /// Gets the grid height of the cached clearance map.
        /// </summary>
        public int Height => _height;

        /// <summary>
        /// Gets the <see cref="IGridMap.Version"/> snapshot from the last clearance computation.
        /// </summary>
        public int CachedGridVersion => _cachedGridVersion;

        internal byte[] ClearancesBuffer => _clearances;

        /// <summary>
        /// Rebuilds the clearance buffer if <paramref name="grid"/> has mutated since the last update.
        /// </summary>
        /// <param name="grid">Source navigation grid.</param>
        public void EnsureUpToDate(IGridMap grid)
        {
            if (grid == null)
            {
                throw new ArgumentNullException(nameof(grid));
            }

            if (_cachedGridVersion == grid.Version && _width == grid.Width && _height == grid.Height)
            {
                return;
            }

            _width = grid.Width;
            _height = grid.Height;
            int cellCount = grid.CellCount;

            if (_clearances == null || _clearances.Length < cellCount)
            {
                _clearances = new byte[cellCount];
            }

            // Backward DP pass: clearance[x, y] stores the largest KxK walkable square anchored at bottom-left (x, y).
            for (int y = _height - 1; y >= 0; y--)
            {
                int rowOffset = y * _width;
                bool isTopRow = y == _height - 1;

                for (int x = _width - 1; x >= 0; x--)
                {
                    int index = rowOffset + x;
                    if (!grid.IsWalkableByIndex(index))
                    {
                        _clearances[index] = 0;
                        continue;
                    }

                    if (isTopRow || x == _width - 1)
                    {
                        _clearances[index] = 1;
                        continue;
                    }

                    byte right = _clearances[index + 1];
                    byte up = _clearances[index + _width];
                    byte diag = _clearances[index + _width + 1];

                    byte minNeighbor = right < up ? right : up;
                    if (diag < minNeighbor)
                    {
                        minNeighbor = diag;
                    }

                    _clearances[index] = minNeighbor < byte.MaxValue ? (byte)(minNeighbor + 1) : byte.MaxValue;
                }
            }

            _cachedGridVersion = grid.Version;
        }

        /// <summary>
        /// Gets the maximum square footprint size (in cells) anchored at bottom-left (<paramref name="anchorX"/>, <paramref name="anchorY"/>).
        /// </summary>
        /// <param name="anchorX">Bottom-left anchor X index.</param>
        /// <param name="anchorY">Bottom-left anchor Y index.</param>
        /// <returns>Clearance size in cells (0 if blocked or out of bounds).</returns>
        public int GetClearance(int anchorX, int anchorY)
        {
            if ((uint)anchorX >= (uint)_width || (uint)anchorY >= (uint)_height)
            {
                return 0;
            }

            return _clearances[anchorY * _width + anchorX];
        }

        /// <summary>
        /// Checks whether a unit with a square <paramref name="footprintSize"/> can occupy the anchor cell.
        /// </summary>
        /// <param name="anchorX">Bottom-left anchor X index.</param>
        /// <param name="anchorY">Bottom-left anchor Y index.</param>
        /// <param name="footprintSize">Square unit footprint size in cells (e.g. 1 for 1x1, 2 for 2x2).</param>
        /// <returns>True if all cells within the footprint are walkable; otherwise false.</returns>
        public bool IsTraversable(int anchorX, int anchorY, int footprintSize)
        {
            return GetClearance(anchorX, anchorY) >= footprintSize;
        }

        /// <summary>
        /// Checks whether stepping diagonally or cardinally from an anchor cell keeps the full unit footprint clear of corners.
        /// </summary>
        /// <param name="fromX">Origin anchor X index.</param>
        /// <param name="fromY">Origin anchor Y index.</param>
        /// <param name="dx">Horizontal step delta (-1, 0, or 1).</param>
        /// <param name="dy">Vertical step delta (-1, 0, or 1).</param>
        /// <param name="footprintSize">Square unit footprint size in cells.</param>
        /// <returns>True if movement does not clip blocked corners.</returns>
        public bool CanTraverseDirection(int fromX, int fromY, int dx, int dy, int footprintSize)
        {
            if (dx == 0 || dy == 0)
            {
                return true;
            }

            return IsTraversable(fromX + dx, fromY, footprintSize) &&
                   IsTraversable(fromX, fromY + dy, footprintSize);
        }

        /// <summary>
        /// Converts a unit world-space center position into its bottom-left anchor cell coordinate for <paramref name="footprintSize"/>.
        /// </summary>
        /// <param name="grid">Navigation grid.</param>
        /// <param name="worldPosition">Unit world-space center.</param>
        /// <param name="footprintSize">Square unit footprint size in cells.</param>
        /// <returns>Bottom-left anchor grid coordinate.</returns>
        public static GridCoord WorldToAnchor(IGridMap grid, Vector3 worldPosition, int footprintSize)
        {
            float halfShift = (footprintSize - 1) * 0.5f;
            float invCell = 1f / grid.CellSize;
            int x = Mathf.FloorToInt((worldPosition.x - grid.Origin.x) * invCell - halfShift);
            int y = Mathf.FloorToInt((worldPosition.z - grid.Origin.z) * invCell - halfShift);
            return new GridCoord(x, y);
        }

        /// <summary>
        /// Converts a bottom-left anchor coordinate into the world-space center of the <paramref name="footprintSize"/> square.
        /// </summary>
        /// <param name="grid">Navigation grid.</param>
        /// <param name="anchor">Bottom-left anchor coordinate.</param>
        /// <param name="footprintSize">Square unit footprint size in cells.</param>
        /// <param name="worldY">Optional world Y height.</param>
        /// <returns>World-space center of the footprint.</returns>
        public static Vector3 AnchorToWorldCenter(IGridMap grid, GridCoord anchor, int footprintSize, float worldY = 0f)
        {
            float centerOffset = footprintSize * 0.5f;
            float wx = grid.Origin.x + (anchor.X + centerOffset) * grid.CellSize;
            float wz = grid.Origin.z + (anchor.Y + centerOffset) * grid.CellSize;
            return new Vector3(wx, worldY, wz);
        }
    }
}