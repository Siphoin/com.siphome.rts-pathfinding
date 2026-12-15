using Siphome.RtsPathfinding.Grid;
using UnityEngine;

namespace Siphome.RtsPathfinding.Components
{
    /// <summary>
    /// Prefab bridge component for dynamic barricades and destructible obstacles that occupies
    /// and frees a discrete WC3-style rectangular grid footprint and tracks runtime transform movement.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RtsObstacleComponent : MonoBehaviour, IRtsDynamicFootprint
    {
        [Header("Discrete Grid Footprint (In Cells)")]
        [SerializeField, Min(1)]
        private int _sizeX = 5;

        [SerializeField, Min(1)]
        private int _sizeY = 5;

        private Transform _cachedTransform;
        private RtsCrowdWorld _world;
        private bool _isRegistered;
        private GridCoord _registeredMinCell;
        private int _boundListIndex = -1;

        /// <summary>
        /// Gets the horizontal footprint size in grid cells.
        /// </summary>
        public int SizeX => _sizeX;

        /// <summary>
        /// Gets the vertical footprint size in grid cells.
        /// </summary>
        public int SizeY => _sizeY;

        /// <summary>
        /// Gets a value indicating whether this obstacle is currently registered in <see cref="RtsCrowdWorld"/>.
        /// </summary>
        public bool IsRegistered => _isRegistered;

        int IRtsDynamicFootprint.BoundListIndex
        {
            get => _boundListIndex;
            set => _boundListIndex = value;
        }

        private void Awake()
        {
            _cachedTransform = transform;
        }

        private void OnEnable()
        {
            TryAutoRegister();
        }

        private void Start()
        {
            // Fallback if OnEnable ran before RtsCrowdWorld.Awake on scene load.
            if (!_isRegistered)
            {
                TryAutoRegister();
            }
        }

        private void OnDisable()
        {
            UnregisterFootprint();
        }

        /// <summary>
        /// Explicitly injects the target <see cref="RtsCrowdWorld"/> and occupies the grid footprint.
        /// </summary>
        /// <param name="world">Target navigation world.</param>
        public void BindWorld(RtsCrowdWorld world)
        {
            if (_world == world && _isRegistered)
            {
                return;
            }

            UnregisterFootprint();
            _world = world;

            if (isActiveAndEnabled && _world != null)
            {
                RegisterFootprint(_world);
            }
        }

        /// <summary>
        /// Computes the bottom-left grid anchor coordinate centered on this Transform's current XZ position.
        /// </summary>
        /// <param name="grid">Target navigation grid.</param>
        /// <returns>Bottom-left footprint cell coordinate.</returns>
        public GridCoord ComputeMinCell(IGridMap grid)
        {
            Transform targetTransform = _cachedTransform != null ? _cachedTransform : transform;
            Vector3 pos = targetTransform.position;
            float invCell = 1f / grid.CellSize;
            int minX = Mathf.RoundToInt((pos.x - grid.Origin.x) * invCell - _sizeX * 0.5f);
            int minY = Mathf.RoundToInt((pos.z - grid.Origin.z) * invCell - _sizeY * 0.5f);
            return new GridCoord(minX, minY);
        }

        void IRtsDynamicFootprint.SyncIfTransformMoved()
        {
            if (!_isRegistered || _world == null || !_cachedTransform.hasChanged)
            {
                return;
            }

            _cachedTransform.hasChanged = false;
            GridCoord nextMinCell = ComputeMinCell(_world.Grid);
            if (nextMinCell == _registeredMinCell)
            {
                return;
            }

            _world.SetStructureFootprint(_registeredMinCell.X, _registeredMinCell.Y, _sizeX, _sizeY, occupy: false);
            _registeredMinCell = nextMinCell;
            _world.SetStructureFootprint(_registeredMinCell.X, _registeredMinCell.Y, _sizeX, _sizeY, occupy: true);
        }

        private void TryAutoRegister()
        {
            if (_cachedTransform == null)
            {
                _cachedTransform = transform;
            }

            if (_world == null)
            {
                _world = RtsCrowdWorld.Current;
            }

            if (_world != null)
            {
                RegisterFootprint(_world);
            }
        }

        private void RegisterFootprint(RtsCrowdWorld world)
        {
            if (_isRegistered)
            {
                return;
            }

            world.EnsureInitialized();
            _registeredMinCell = ComputeMinCell(world.Grid);
            world.SetStructureFootprint(_registeredMinCell.X, _registeredMinCell.Y, _sizeX, _sizeY, occupy: true);
            _cachedTransform.hasChanged = false;
            _isRegistered = true;
            world.RegisterDynamicFootprint(this);
        }

        private void UnregisterFootprint()
        {
            if (_world != null)
            {
                _world.UnregisterDynamicFootprint(this);
            }

            if (!_isRegistered || _world == null)
            {
                _isRegistered = false;
                return;
            }

            _world.SetStructureFootprint(_registeredMinCell.X, _registeredMinCell.Y, _sizeX, _sizeY, occupy: false);
            _isRegistered = false;
        }
    }
}