using System;

namespace Siphome.RtsPathfinding.Grid
{
    /// <summary>
    /// Bitmask flags describing terrain and occupancy state of a grid cell.
    /// </summary>
    [Flags]
    public enum CellFlags : byte
    {
        /// <summary>
        /// Cell is clear and traversable.
        /// </summary>
        None = 0,

        /// <summary>
        /// Cell is permanently blocked by static terrain or cliffs.
        /// </summary>
        BlockedTerrain = 1 << 0,

        /// <summary>
        /// Cell is dynamically blocked by a structure or destructible obstacle.
        /// </summary>
        BlockedStructure = 1 << 1,

        /// <summary>
        /// Combined mask of all flags that prevent ground traversal.
        /// </summary>
        ImpassableMask = BlockedTerrain | BlockedStructure
    }
}