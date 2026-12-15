using UnityEngine;

namespace Siphome.RtsPathfinding.Avoidance
{
    /// <summary>
    /// Represents the planar kinematic state and steering input of a single crowd agent on the XZ plane.
    /// </summary>
    public struct CrowdAgent
    {
        private Vector2 _position;
        private Vector2 _velocity;
        private Vector2 _desiredDirection;
        private float _radius;
        private float _maxSpeed;
        private bool _isSettled;
        private bool _isKinematic;
        private int _orderGroupId;

        private Vector2 _desiredFacing;

        /// <summary>
        /// Gets or sets the optional normalized facing direction aligned when the agent is settled in formation.
        /// </summary>
        public Vector2 DesiredFacing
        {
            get => _desiredFacing;
            set => _desiredFacing = value;
        }

        /// <summary>
        /// Gets or sets the agent center position on the XZ plane.
        /// </summary>
        public Vector2 Position
        {
            get => _position;
            set => _position = value;
        }

        /// <summary>
        /// Gets or sets the current planar velocity in world units per second.
        /// </summary>
        public Vector2 Velocity
        {
            get => _velocity;
            set => _velocity = value;
        }

        /// <summary>
        /// Gets or sets the desired normalized movement direction (or zero when idle).
        /// </summary>
        public Vector2 DesiredDirection
        {
            get => _desiredDirection;
            set => _desiredDirection = value;
        }

        /// <summary>
        /// Gets or sets the collision radius of the agent.
        /// </summary>
        public float Radius
        {
            get => _radius;
            set => _radius = value;
        }

        /// <summary>
        /// Gets or sets the maximum movement speed in world units per second.
        /// </summary>
        public float MaxSpeed
        {
            get => _maxSpeed;
            set => _maxSpeed = value;
        }

        /// <summary>
        /// Gets or sets a value indicating whether the agent has settled at its destination.
        /// </summary>
        public bool IsSettled
        {
            get => _isSettled;
            set => _isSettled = value;
        }

        /// <summary>
        /// Gets or sets a value indicating whether the agent is immovable by crowd collision pushes.
        /// </summary>
        public bool IsKinematic
        {
            get => _isKinematic;
            set => _isKinematic = value;
        }

        /// <summary>
        /// Gets or sets the active movement order group identifier used to scope arrival propagation per squad.
        /// </summary>
        public int OrderGroupId
        {
            get => _orderGroupId;
            set => _orderGroupId = value;
        }

        /// <summary>
        /// Initializes a new <see cref="CrowdAgent"/> state.
        /// </summary>
        /// <param name="position">Initial XZ world position.</param>
        /// <param name="radius">Agent collision radius.</param>
        /// <param name="maxSpeed">Maximum movement speed.</param>
        /// <param name="isKinematic">True if the agent cannot be pushed by neighbors.</param>
        public CrowdAgent(Vector2 position, float radius, float maxSpeed, bool isKinematic = false)
        {
            _position = position;
            _velocity = Vector2.zero;
            _desiredDirection = Vector2.zero;
            _radius = radius;
            _maxSpeed = maxSpeed;
            _isSettled = false;
            _isKinematic = isKinematic;
            _orderGroupId = 0;
            _desiredFacing = Vector2.zero;
        }
    }
}