using Siphome.RtsPathfinding.Grid;
using UnityEngine;

namespace Siphome.RtsPathfinding.Components
{
    /// <summary>
    /// Prefab bridge component for interactive RTS buildings (Town Halls, Barracks, Towers, Farms).
    /// Excluded from static terrain baking; occupies dynamic <see cref="CellFlags.BlockedStructure"/> cells,
    /// supports placement validation, grid snapping, and perimeter attack targeting.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RtsBuildingComponent : MonoBehaviour, IRtsDynamicFootprint
    {
        [Header("Building Profile")]
        [SerializeField]
        private RtsBuildingProfile _profile;

        [Header("Fallback Parameters (Used When Profile Is Null)")]
        [SerializeField, Min(1)]
        private int _sizeX = 4;

        [SerializeField, Min(1)]
        private int _sizeY = 4;

        [SerializeField]
        private bool _isTargetable = true;

        [SerializeField]
        private float _heightOffset = 1.25f;

        private Transform _cachedTransform;
        private RtsCrowdWorld _world;
        private bool _isRegistered;
        private GridCoord _registeredMinCell;
        private int _boundListIndex = -1;

        /// <summary>
        /// Gets the horizontal footprint size in grid cells.
        /// </summary>
        public int SizeX => _profile != null ? _profile.SizeX : _sizeX;

        /// <summary>
        /// Gets the vertical footprint size in grid cells.
        /// </summary>
        public int SizeY => _profile != null ? _profile.SizeY : _sizeY;

        /// <summary>
        /// Gets a value indicating whether units may approach this building's perimeter to attack or interact.
        /// </summary>
        public bool IsTargetable => _profile != null ? _profile.IsTargetable : _isTargetable;

        /// <summary>
        /// Gets the vertical offset added to terrain surface height when snapping this building to the grid.
        /// </summary>
        public float HeightOffset => _heightOffset;

        /// <summary>
        /// Gets a value indicating whether this building is currently occupying cells in <see cref="RtsCrowdWorld"/>.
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
        /// Explicitly binds this building to <paramref name="world"/> and registers its footprint.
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
        /// Computes the bottom-left grid coordinate centered on this building's current XZ position.
        /// </summary>
        /// <param name="grid">Navigation grid.</param>
        /// <returns>Bottom-left footprint coordinate.</returns>
        public GridCoord ComputeMinCell(IGridMap grid)
        {
            Transform t = _cachedTransform != null ? _cachedTransform : transform;
            Vector3 pos = t.position;
            float invCell = 1f / grid.CellSize;
            int minX = Mathf.RoundToInt((pos.x - grid.Origin.x) * invCell - SizeX * 0.5f);
            int minY = Mathf.RoundToInt((pos.z - grid.Origin.z) * invCell - SizeY * 0.5f);
            return new GridCoord(minX, minY);
        }

        /// <summary>
        /// Computes the grid-snapped world center position (including baked terrain height) for this building.
        /// </summary>
        /// <param name="grid">Navigation grid.</param>
        /// <returns>Snapped world-space position.</returns>
        public Vector3 ComputeSnappedWorldPosition(IGridMap grid)
        {
            GridCoord minCell = ComputeMinCell(grid);
            float centerX = grid.Origin.x + (minCell.X + SizeX * 0.5f) * grid.CellSize;
            float centerZ = grid.Origin.z + (minCell.Y + SizeY * 0.5f) * grid.CellSize;
            float groundY = grid.SampleHeightWorld(centerX, centerZ);
            return new Vector3(centerX, groundY + _heightOffset, centerZ);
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

            int sx = SizeX;
            int sy = SizeY;
            _world.SetStructureFootprint(_registeredMinCell.X, _registeredMinCell.Y, sx, sy, occupy: false);
            _registeredMinCell = nextMinCell;
            _world.SetStructureFootprint(_registeredMinCell.X, _registeredMinCell.Y, sx, sy, occupy: true);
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
            world.SetStructureFootprint(_registeredMinCell.X, _registeredMinCell.Y, SizeX, SizeY, occupy: true);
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

            _world.SetStructureFootprint(_registeredMinCell.X, _registeredMinCell.Y, SizeX, SizeY, occupy: false);
            _isRegistered = false;
        }
    }
}