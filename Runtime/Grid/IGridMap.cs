using UnityEngine;

namespace Siphome.RtsPathfinding.Grid
{
    /// <summary>
    /// Read-only view of the navigation grid consumed by pathfinding and avoidance systems.
    /// </summary>
    public interface IGridMap
    {
        /// <summary>
        /// Gets the number of cells along the X axis.
        /// </summary>
        int Width { get; }

        /// <summary>
        /// Gets the number of cells along the Z axis.
        /// </summary>
        int Height { get; }

        /// <summary>
        /// Gets the total number of cells in the grid.
        /// </summary>
        int CellCount { get; }

        /// <summary>
        /// Gets the world-space side length of a single square cell.
        /// </summary>
        float CellSize { get; }

        /// <summary>
        /// Gets the world-space bottom-left corner of cell (0, 0).
        /// </summary>
        Vector3 Origin { get; }

        /// <summary>
        /// Gets a monotonically increasing version counter incremented on any grid state mutation.
        /// </summary>
        int Version { get; }

        /// <summary>
        /// Gets a value indicating whether per-cell terrain height samples are stored on this grid.
        /// </summary>
        bool HasHeightData { get; }

        /// <summary>
        /// Checks whether the specified grid indices lie within grid bounds.
        /// </summary>
        /// <param name="x">Horizontal grid index.</param>
        /// <param name="y">Vertical grid index.</param>
        /// <returns>True if inside bounds; otherwise false.</returns>
        bool InBounds(int x, int y);

        /// <summary>
        /// Checks whether the specified coordinate lies within grid bounds.
        /// </summary>
        /// <param name="coord">Grid coordinate.</param>
        /// <returns>True if inside bounds; otherwise false.</returns>
        bool InBounds(GridCoord coord);

        /// <summary>
        /// Converts 2D grid indices into a flat 1D array index.
        /// </summary>
        /// <param name="x">Horizontal grid index.</param>
        /// <param name="y">Vertical grid index.</param>
        /// <returns>Flat array index.</returns>
        int ToIndex(int x, int y);

        /// <summary>
        /// Converts a flat 1D array index back into a 2D grid coordinate.
        /// </summary>
        /// <param name="index">Flat array index.</param>
        /// <returns>Corresponding 2D grid coordinate.</returns>
        GridCoord ToCoord(int index);

        /// <summary>
        /// Converts a world-space position on the XZ plane into a grid coordinate.
        /// </summary>
        /// <param name="worldPosition">World-space position.</param>
        /// <returns>Grid coordinate containing the position (may be out of bounds).</returns>
        GridCoord WorldToGrid(Vector3 worldPosition);

        /// <summary>
        /// Converts a grid coordinate into the world-space center of that cell.
        /// </summary>
        /// <param name="coord">Grid coordinate.</param>
        /// <param name="worldY">Optional world Y height.</param>
        /// <returns>World-space center position.</returns>
        Vector3 GridToWorld(GridCoord coord, float worldY = 0f);

        /// <summary>
        /// Determines whether the specified cell is in bounds and traversable.
        /// </summary>
        /// <param name="x">Horizontal grid index.</param>
        /// <param name="y">Vertical grid index.</param>
        /// <returns>True if walkable; otherwise false.</returns>
        bool IsWalkable(int x, int y);

        /// <summary>
        /// Determines whether the cell at the given flat index is traversable.
        /// </summary>
        /// <param name="index">Flat cell index within bounds.</param>
        /// <returns>True if walkable; otherwise false.</returns>
        bool IsWalkableByIndex(int index);

        /// <summary>
        /// Gets the bitmask flags for a cell at the specified flat index.
        /// </summary>
        /// <param name="index">Flat cell index within bounds.</param>
        /// <returns>Cell flags.</returns>
        CellFlags GetFlagsByIndex(int index);

        /// <summary>
        /// Gets the traversal cost multiplier for a cell at the specified flat index.
        /// </summary>
        /// <param name="index">Flat cell index within bounds.</param>
        /// <returns>Traversal cost (minimum 1).</returns>
        byte GetCostByIndex(int index);

        /// <summary>
        /// Gets the baked world-space surface height at the specified flat cell index.
        /// </summary>
        /// <param name="index">Flat cell index within bounds.</param>
        /// <returns>Surface height (or <see cref="Origin"/>.y if no height data is present).</returns>
        float GetHeightByIndex(int index);

        /// <summary>
        /// Samples a bilinearly interpolated terrain surface height at a world-space XZ coordinate.
        /// </summary>
        /// <param name="worldX">World X coordinate.</param>
        /// <param name="worldZ">World Z coordinate.</param>
        /// <returns>Interpolated surface height in world space.</returns>
        float SampleHeightWorld(float worldX, float worldZ);
    }
}