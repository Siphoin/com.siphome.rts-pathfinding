using Siphome.RtsPathfinding.Grid;
using UnityEngine;

namespace Siphome.RtsPathfinding.Pathfinding
{
    /// <summary>
    /// Shared 8-directional neighbor offsets, fixed-point step costs, and normalized vectors.
    /// </summary>
    internal static class GridNeighbors
    {
        /// <summary>
        /// Cardinal movement cost in fixed-point integer units.
        /// </summary>
        public const int CardinalCost = 10;

        /// <summary>
        /// Diagonal movement cost in fixed-point integer units (approximates 10 * sqrt(2)).
        /// </summary>
        public const int DiagonalCost = 14;

        /// <summary>
        /// Total number of neighbor directions in 8-way grid connectivity.
        /// </summary>
        public const int Count = 8;

        private const float InvSqrt2 = 0.70710678f;

        /// <summary>
        /// Horizontal step offsets for 8-way neighbors.
        /// </summary>
        public static readonly int[] OffsetsX = { 1, -1, 0, 0, 1, 1, -1, -1 };

        /// <summary>
        /// Vertical step offsets for 8-way neighbors.
        /// </summary>
        public static readonly int[] OffsetsY = { 0, 0, 1, -1, 1, -1, 1, -1 };

        /// <summary>
        /// Base fixed-point step costs aligned with <see cref="OffsetsX"/> and <see cref="OffsetsY"/>.
        /// </summary>
        public static readonly int[] StepCosts =
        {
            CardinalCost, CardinalCost, CardinalCost, CardinalCost,
            DiagonalCost, DiagonalCost, DiagonalCost, DiagonalCost
        };

        /// <summary>
        /// Pre-normalized 2D direction vectors on the XZ plane aligned with neighbor offsets.
        /// </summary>
        public static readonly Vector2[] Directions =
        {
            new Vector2(1f, 0f),
            new Vector2(-1f, 0f),
            new Vector2(0f, 1f),
            new Vector2(0f, -1f),
            new Vector2(InvSqrt2, InvSqrt2),
            new Vector2(InvSqrt2, -InvSqrt2),
            new Vector2(-InvSqrt2, InvSqrt2),
            new Vector2(-InvSqrt2, -InvSqrt2)
        };

        /// <summary>
        /// Checks whether stepping from (fromX, fromY) by (dx, dy) is allowed without cutting blocked corners.
        /// </summary>
        /// <param name="grid">Navigation grid.</param>
        /// <param name="fromX">Origin X coordinate.</param>
        /// <param name="fromY">Origin Y coordinate.</param>
        /// <param name="dx">Horizontal delta (-1, 0, or 1).</param>
        /// <param name="dy">Vertical delta (-1, 0, or 1).</param>
        /// <returns>True if cardinal or both adjacent cardinal cells are walkable for a diagonal step.</returns>
        public static bool CanTraverseDirection(IGridMap grid, int fromX, int fromY, int dx, int dy)
        {
            if (dx == 0 || dy == 0)
            {
                return true;
            }

            return grid.IsWalkable(fromX + dx, fromY) && grid.IsWalkable(fromX, fromY + dy);
        }
    }
}