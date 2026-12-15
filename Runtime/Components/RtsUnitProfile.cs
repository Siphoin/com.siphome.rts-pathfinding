using UnityEngine;

namespace Siphome.RtsPathfinding.Components
{
    /// <summary>
    /// Reusable ScriptableObject defining discrete WC3-style unit navigation and movement parameters.
    /// </summary>
    [CreateAssetMenu(fileName = "UnitProfile", menuName = "Siphome/RTS Pathfinding/Unit Profile")]
    public sealed class RtsUnitProfile : ScriptableObject
    {
        [SerializeField, Range(1, 4)]
        private int _footprintSize = 1;

        [SerializeField, Min(0.1f)]
        private float _collisionRadius = 0.23f;

        [SerializeField, Min(0f)]
        private float _moveSpeed = 5.5f;

        [SerializeField, Min(30f)]
        private float _visualTurnDegreesPerSecond = 420f;

        [SerializeField]
        private bool _isKinematic;

        /// <summary>
        /// Gets the discrete square pathing footprint in grid cells (e.g. 1 for Footman, 2 for Knight).
        /// </summary>
        public int FootprintSize => _footprintSize;

        /// <summary>
        /// Gets the local crowd avoidance collision radius in world units.
        /// </summary>
        public float CollisionRadius => _collisionRadius;

        /// <summary>
        /// Gets the maximum planar movement speed in world units per second.
        /// </summary>
        public float MoveSpeed => _moveSpeed;

        /// <summary>
        /// Gets the visual rotation speed in degrees per second.
        /// </summary>
        public float VisualTurnDegreesPerSecond => _visualTurnDegreesPerSecond;

        /// <summary>
        /// Gets a value indicating whether this unit is immovable by neighbor pushes.
        /// </summary>
        public bool IsKinematic => _isKinematic;
    }
}