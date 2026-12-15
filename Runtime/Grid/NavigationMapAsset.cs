using UnityEngine;

namespace Siphome.RtsPathfinding.Grid
{
    /// <summary>
    /// Baked binary navigation map stored as a lightweight ScriptableObject asset for fast runtime loading.
    /// </summary>
    [CreateAssetMenu(fileName = "NavigationMap", menuName = "Siphome/RTS Pathfinding/Navigation Map Asset")]
    public sealed class NavigationMapAsset : ScriptableObject
    {
        [SerializeField, HideInInspector]
        private byte[] _binaryPayload;

        [SerializeField]
        private int _width;

        [SerializeField]
        private int _height;

        [SerializeField]
        private float _cellSize;

        [SerializeField]
        private Vector3 _origin;

        [SerializeField]
        private int _blockedCellCount;

        [SerializeField]
        private bool _hasHeightData;

        /// <summary>
        /// Gets the baked grid width in cells.
        /// </summary>
        public int Width => _width;

        /// <summary>
        /// Gets the baked grid height in cells.
        /// </summary>
        public int Height => _height;

        /// <summary>
        /// Gets the baked cell world size.
        /// </summary>
        public float CellSize => _cellSize;

        /// <summary>
        /// Gets the baked world-space origin.
        /// </summary>
        public Vector3 Origin => _origin;

        /// <summary>
        /// Gets the number of impassable cells recorded during baking.
        /// </summary>
        public int BlockedCellCount => _blockedCellCount;

        /// <summary>
        /// Gets a value indicating whether heightmap samples are included.
        /// </summary>
        public bool HasHeightData => _hasHeightData;

        /// <summary>
        /// Gets a value indicating whether valid baked binary data is stored in this asset.
        /// </summary>
        public bool HasValidData => _binaryPayload != null && _binaryPayload.Length > 0;

        /// <summary>
        /// Stores serialized grid data and Inspector metadata inside this asset.
        /// </summary>
        /// <param name="grid">Baked source grid.</param>
        public void StoreBakedGrid(IGridMap grid)
        {
            _width = grid.Width;
            _height = grid.Height;
            _cellSize = grid.CellSize;
            _origin = grid.Origin;
            _hasHeightData = grid.HasHeightData;

            int blocked = 0;
            for (int i = 0; i < grid.CellCount; i++)
            {
                if (!grid.IsWalkableByIndex(i))
                {
                    blocked++;
                }
            }

            _blockedCellCount = blocked;
            _binaryPayload = GridMapSerializer.Serialize(grid);
        }

        /// <summary>
        /// Creates a runtime <see cref="GridMap"/> instance populated from the baked binary payload.
        /// </summary>
        /// <returns>Loaded <see cref="GridMap"/> ready for pathfinding and avoidance.</returns>
        public GridMap CreateGridMap()
        {
            return GridMapSerializer.Deserialize(_binaryPayload);
        }
    }
}