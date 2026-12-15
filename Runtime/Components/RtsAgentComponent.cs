using Siphome.RtsPathfinding.Avoidance;
using UnityEngine;

namespace Siphome.RtsPathfinding.Components
{
    /// <summary>
    /// Prefab bridge component that registers a Unity GameObject as an agent in <see cref="RtsCrowdWorld"/>
    /// and synchronizes its Transform with the planar crowd simulation and baked terrain heights.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RtsAgentComponent : MonoBehaviour
    {
        [Header("Navigation Profile")]
        [SerializeField]
        private RtsUnitProfile _profile;

        [Header("Fallback Parameters (Used When Profile Is Null)")]
        [SerializeField, Min(0.1f)]
        private float _collisionRadius = 0.45f;

        [SerializeField, Min(0f)]
        private float _moveSpeed = 6.5f;

        [SerializeField, Min(30f)]
        private float _visualTurnDegreesPerSecond = 400f;

        [SerializeField]
        private bool _isKinematic;

        [Header("Visual Alignment")]
        [SerializeField]
        private float _heightOffset = 0.4f;

        [SerializeField]
        private bool _rotateTowardVelocity = true;

        [SerializeField, Range(1, 4)]
        private int _footprintSize = 2;

        private RtsCrowdWorld _world;
        private Transform _cachedTransform;
        private int _agentId = -1;
        private int _boundListIndex = -1;

        /// <summary>
        /// Gets the active agent identifier inside <see cref="CrowdSimulator"/>, or -1 if unregistered.
        /// </summary>
        public int AgentId => _agentId;

        /// <summary>
        /// Gets the active collision radius resolved from <see cref="RtsUnitProfile"/> or local fallback fields.
        /// </summary>
        public float CollisionRadius => _profile != null ? _profile.CollisionRadius : _collisionRadius;

        /// <summary>
        /// Gets the active move speed resolved from <see cref="RtsUnitProfile"/> or local fallback fields.
        /// </summary>
        public float MoveSpeed => _profile != null ? _profile.MoveSpeed : _moveSpeed;

        /// <summary>
        /// Gets a value indicating whether this agent is immovable by neighbor pushes.
        /// </summary>
        public bool IsKinematic => _profile != null ? _profile.IsKinematic : _isKinematic;

        /// <summary>
        /// Gets the discrete square footprint size in grid cells resolved from <see cref="RtsUnitProfile"/> or local fallback.
        /// </summary>
        public int FootprintSize => _profile != null ? _profile.FootprintSize : _footprintSize;

        internal int BoundListIndex
        {
            get => _boundListIndex;
            set => _boundListIndex = value;
        }

        private void Awake()
        {
            _cachedTransform = transform;
        }

        private void Start()
        {
            if (_agentId < 0)
            {
                if (_world == null)
                {
                    _world = RtsCrowdWorld.Current;
                }

                if (_world != null)
                {
                    RegisterInWorld(_world);
                }
            }
        }

        private void OnEnable()
        {
            if (_world == null)
            {
                _world = RtsCrowdWorld.Current;
            }

            if (_world != null)
            {
                RegisterInWorld(_world);
            }
        }

        private void OnDisable()
        {
            UnregisterFromWorld();
        }

        /// <summary>
        /// Explicitly injects the target <see cref="RtsCrowdWorld"/> (recommended for pooled or factory-spawned prefabs).
        /// </summary>
        /// <param name="world">Target navigation world.</param>
        public void BindWorld(RtsCrowdWorld world)
        {
            if (_world == world && _agentId >= 0)
            {
                return;
            }

            UnregisterFromWorld();
            _world = world;

            if (isActiveAndEnabled && _world != null)
            {
                RegisterInWorld(_world);
            }
        }

        /// <summary>
        /// Teleports both the Transform and the underlying simulation agent to a new world position.
        /// </summary>
        /// <param name="worldPosition">Target world-space position.</param>
        public void Warp(Vector3 worldPosition)
        {
            _cachedTransform.position = worldPosition;
            if (_world != null && _agentId >= 0)
            {
                _world.Simulator.SetPosition(_agentId, new Vector2(worldPosition.x, worldPosition.z));
                _world.Simulator.SetSettled(_agentId, false);
            }
        }

        internal void SyncFromSimulation(CrowdAgent agent, float groundY, float deltaTime)
        {
            _cachedTransform.position = new Vector3(agent.Position.x, groundY + _heightOffset, agent.Position.y);

            if (!_rotateTowardVelocity)
            {
                return;
            }

            float turnRate = _profile != null ? _profile.VisualTurnDegreesPerSecond : _visualTurnDegreesPerSecond;
            if (!agent.IsSettled && agent.Velocity.sqrMagnitude > 0.25f)
            {
                Vector3 forward = new Vector3(agent.Velocity.x, 0f, agent.Velocity.y);
                Quaternion targetRot = Quaternion.LookRotation(forward, Vector3.up);
                _cachedTransform.rotation = Quaternion.RotateTowards(_cachedTransform.rotation, targetRot, turnRate * deltaTime);
            }
            else if (agent.IsSettled && agent.DesiredFacing.sqrMagnitude > 0.01f)
            {
                Vector3 facingForward = new Vector3(agent.DesiredFacing.x, 0f, agent.DesiredFacing.y);
                Quaternion targetRot = Quaternion.LookRotation(facingForward, Vector3.up);
                _cachedTransform.rotation = Quaternion.RotateTowards(_cachedTransform.rotation, targetRot, turnRate * deltaTime);
            }
        }

        private void RegisterInWorld(RtsCrowdWorld world)
        {
            if (_agentId >= 0)
            {
                return;
            }

            _agentId = world.SpawnAgent(_cachedTransform.position, CollisionRadius, MoveSpeed, IsKinematic, FootprintSize);
            world.RegisterAgentComponent(this);
        }

        /// <summary>
        /// Orders this unit to move to a world-space point using its own footprint clearance.
        /// </summary>
        /// <param name="worldPosition">Destination in world space.</param>
        /// <returns>True if a reachable path was assigned.</returns>
        public bool OrderMove(Vector3 worldPosition)
        {
            return _world != null && _agentId >= 0 && _world.OrderMove(_agentId, worldPosition);
        }

        /// <summary>
        /// Orders this unit to surround another target unit in a 360-degree melee ring.
        /// </summary>
        /// <param name="targetAgentId">Target agent identifier.</param>
        /// <returns>True if surround steering started.</returns>
        public bool OrderSurround(int targetAgentId)
        {
            return _world != null && _agentId >= 0 && _world.OrderSurround(_agentId, targetAgentId);
        }

        /// <summary>
        /// Immediately stops this unit's current navigation order.
        /// </summary>
        public void OrderStop()
        {
            if (_world != null && _agentId >= 0)
            {
                _world.OrderStop(_agentId);
            }
        }

        private void UnregisterFromWorld()
        {
            if (_world == null)
            {
                _agentId = -1;
                return;
            }

            _world.UnregisterAgentComponent(this);
            if (_agentId >= 0)
            {
                _world.RemoveAgent(_agentId);
                _agentId = -1;
            }
        }
    }
}