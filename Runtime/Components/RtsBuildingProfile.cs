using UnityEngine;

namespace Siphome.RtsPathfinding.Components
{
    /// <summary>
    /// Reusable ScriptableObject defining discrete WC3-style building footprint and targeting properties.
    /// </summary>
    [CreateAssetMenu(fileName = "BuildingProfile", menuName = "Siphome/RTS Pathfinding/Building Profile")]
    public sealed class RtsBuildingProfile : ScriptableObject
    {
        [SerializeField, Min(1)]
        private int _sizeX = 4;

        [SerializeField, Min(1)]
        private int _sizeY = 4;

        [SerializeField]
        private bool _isTargetable = true;

        [SerializeField, Min(0.1f)]
        private float _defaultMeleeApproachRange = 0.35f;

        /// <summary>
        /// Gets the horizontal footprint size in grid cells (e.g. 4 for Farm, 6 for Barracks, 8 for Town Hall).
        /// </summary>
        public int SizeX => _sizeX;

        /// <summary>
        /// Gets the vertical footprint size in grid cells.
        /// </summary>
        public int SizeY => _sizeY;

        /// <summary>
        /// Gets a value indicating whether units can target this building for attack/repair perimeter approach.
        /// </summary>
        public bool IsTargetable => _isTargetable;

        /// <summary>
        /// Gets the default melee approach range from the outer wall of this building.
        /// </summary>
        public float DefaultMeleeApproachRange => _defaultMeleeApproachRange;
    }
}