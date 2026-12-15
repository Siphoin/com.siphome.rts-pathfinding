using Siphome.RtsPathfinding.Grid;
using UnityEngine;

namespace Siphome.RtsPathfinding.Components
{
    /// <summary>
    /// Authoring component for non-attackable static environment obstacles (rocks, ruins, fences, cliffs).
    /// Baked directly into <see cref="NavigationMapAsset"/> as <see cref="CellFlags.BlockedTerrain"/> with zero runtime overhead.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RtsStaticObstacleComponent : MonoBehaviour
    {
        [Header("Static Obstacle Footprint (In Cells)")]
        [SerializeField, Min(1)]
        private int _sizeX = 2;

        [SerializeField, Min(1)]
        private int _sizeY = 2;

        [SerializeField]
        private bool _bakeIntoMapAsset = true;

        /// <summary>
        /// Gets the horizontal static obstacle size in grid cells.
        /// </summary>
        public int SizeX => _sizeX;

        /// <summary>
        /// Gets the vertical static obstacle size in grid cells.
        /// </summary>
        public int SizeY => _sizeY;

        /// <summary>
        /// Gets a value indicating whether <see cref="Editor.TerrainMapBaker"/> bakes this obstacle into the map asset.
        /// </summary>
        public bool BakeIntoMapAsset => _bakeIntoMapAsset;

        private bool _runtimeRegistered;
        private RtsCrowdWorld _world;
        private GridCoord _minCell;

        private void Start()
        {
            if (_bakeIntoMapAsset)
            {
                return;
            }

            _world = RtsCrowdWorld.Current;
            if (_world != null)
            {
                _world.EnsureInitialized();
                _minCell = ComputeMinCell(_world.Grid);
                _world.SetStructureFootprint(_minCell.X, _minCell.Y, _sizeX, _sizeY, occupy: true);
                _runtimeRegistered = true;
            }
        }

        private void OnDisable()
        {
            if (_runtimeRegistered && _world != null)
            {
                _world.SetStructureFootprint(_minCell.X, _minCell.Y, _sizeX, _sizeY, occupy: false);
                _runtimeRegistered = false;
            }
        }

        /// <summary>
        /// Computes the bottom-left grid coordinate centered on this obstacle's XZ position.
        /// </summary>
        /// <param name="grid">Navigation grid.</param>
        /// <returns>Bottom-left footprint cell coordinate.</returns>
        public GridCoord ComputeMinCell(IGridMap grid)
        {
            Vector3 pos = transform.position;
            float invCell = 1f / grid.CellSize;
            int minX = Mathf.RoundToInt((pos.x - grid.Origin.x) * invCell - _sizeX * 0.5f);
            int minY = Mathf.RoundToInt((pos.z - grid.Origin.z) * invCell - _sizeY * 0.5f);
            return new GridCoord(minX, minY);
        }
    }
}