using System.Collections.Generic;
using Siphome.RtsPathfinding;
using Siphome.RtsPathfinding.Avoidance;
using Siphome.RtsPathfinding.Grid;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace RtsPathfindingSandbox
{
    /// <summary>
    /// Primitive-based interactive sandbox spawning cube units and structures driven by <see cref="RtsCrowdWorld"/>.
    /// Left click sets the crowd target; right click toggles a 2x2 obstacle cube.
    /// </summary>
    public sealed class CubeCrowdSandbox : MonoBehaviour
    {
        private static readonly int BaseColorPropertyId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorPropertyId = Shader.PropertyToID("_Color");

        [Header("Dependencies")]
        [SerializeField]
        private RtsCrowdWorld _crowdWorld;

        [Header("Unit Spawning")]
        [SerializeField, Min(1)]
        private int _unitCount = 36;

        [SerializeField, Min(0.15f)]
        private float _unitRadius = 0.4f;

        [SerializeField, Min(0.5f)]
        private float _unitSpeed = 5.5f;

        [SerializeField]
        private float _turnSpeed = 12f;

        [Header("Colors")]
        [SerializeField]
        private Color _groundColor = new Color(0.16f, 0.18f, 0.22f);

        [SerializeField]
        private Color _unitColor = new Color(0.25f, 0.65f, 0.95f);

        [SerializeField]
        private Color _structureColor = new Color(0.75f, 0.28f, 0.25f);

        [SerializeField]
        private Color _targetMarkerColor = new Color(0.25f, 0.9f, 0.4f);

        private Camera _mainCamera;
        private MaterialPropertyBlock _propertyBlock;

        private int[] _agentIds;
        private Transform[] _unitTransforms;
        private Transform _targetMarker;
        private readonly Dictionary<GridCoord, GameObject> _structureVisuals = new Dictionary<GridCoord, GameObject>();

        private void Awake()
        {
            _mainCamera = Camera.main;
            _propertyBlock = new MaterialPropertyBlock();

            if (_crowdWorld == null && !TryGetComponent(out _crowdWorld))
            {
                Debug.LogError($"{nameof(CubeCrowdSandbox)} requires an {nameof(RtsCrowdWorld)} reference.", this);
                enabled = false;
                return;
            }

            _crowdWorld.EnsureInitialized();
        }

        private void Start()
        {
            BuildGroundVisual();
            BuildTargetMarker();
            PlaceInitialObstacles();
            SpawnUnitSquad();

            IGridMap grid = _crowdWorld.Grid;
            Vector3 initialGoal = grid.GridToWorld(new GridCoord(grid.Width - 4, grid.Height / 2));
            SetTargetAndMarker(initialGoal);
        }

        private void Update()
        {
            HandlePointerInput();
            SyncUnitTransforms();
        }

        private void BuildGroundVisual()
        {
            IGridMap grid = _crowdWorld.Grid;
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "SandboxGround";
            ground.transform.SetParent(transform, false);

            float width = grid.Width * grid.CellSize;
            float height = grid.Height * grid.CellSize;
            ground.transform.position = grid.Origin + new Vector3(width * 0.5f, -0.1f, height * 0.5f);
            ground.transform.localScale = new Vector3(width, 0.2f, height);

            if (ground.TryGetComponent(out Collider groundCollider))
            {
                Destroy(groundCollider);
            }

            ApplyColor(ground, _groundColor);
        }

        private void BuildTargetMarker()
        {
            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            marker.name = "TargetMarker";
            marker.transform.SetParent(transform, false);
            marker.transform.localScale = new Vector3(0.5f, 0.15f, 0.5f);

            if (marker.TryGetComponent(out Collider markerCollider))
            {
                Destroy(markerCollider);
            }

            ApplyColor(marker, _targetMarkerColor);
            _targetMarker = marker.transform;
        }

        private void PlaceInitialObstacles()
        {
            IGridMap grid = _crowdWorld.Grid;
            int midX = grid.Width / 2 - 1;
            int midY = grid.Height / 2;

            ToggleStructureAt(new GridCoord(midX, midY - 6));
            ToggleStructureAt(new GridCoord(midX, midY - 4));
            ToggleStructureAt(new GridCoord(midX, midY + 2));
            ToggleStructureAt(new GridCoord(midX, midY + 4));
        }

        private void SpawnUnitSquad()
        {
            IGridMap grid = _crowdWorld.Grid;
            _agentIds = new int[_unitCount];
            _unitTransforms = new Transform[_unitCount];

            int columns = Mathf.CeilToInt(Mathf.Sqrt(_unitCount));
            float spacing = _unitRadius * 2.4f;
            float unitHeight = _unitRadius * 2f;

            Vector3 anchor = grid.GridToWorld(new GridCoord(3, grid.Height / 2));
            Vector3 startOrigin = anchor - new Vector3(0f, 0f, (columns - 1) * spacing * 0.5f);

            for (int i = 0; i < _unitCount; i++)
            {
                int col = i % columns;
                int row = i / columns;

                Vector3 spawnPos = startOrigin + new Vector3(row * spacing, unitHeight * 0.5f, col * spacing);
                int agentId = _crowdWorld.SpawnAgent(spawnPos, _unitRadius, _unitSpeed);
                _agentIds[i] = agentId;

                GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = $"UnitCube_{i}";
                cube.transform.SetParent(transform, false);
                cube.transform.position = spawnPos;
                cube.transform.localScale = new Vector3(_unitRadius * 1.8f, unitHeight, _unitRadius * 1.8f);

                if (cube.TryGetComponent(out Collider unitCollider))
                {
                    Destroy(unitCollider);
                }

                ApplyColor(cube, _unitColor);
                _unitTransforms[i] = cube.transform;
            }
        }

        private void HandlePointerInput()
        {
            if (_mainCamera == null)
            {
                return;
            }

            if (WasLeftMousePressed() && TryRaycastGround(out Vector3 movePoint))
            {
                SetTargetAndMarker(movePoint);
            }

            if (WasRightMousePressed() && TryRaycastGround(out Vector3 buildPoint))
            {
                GridCoord cell = _crowdWorld.Grid.WorldToGrid(buildPoint);
                ToggleStructureAt(cell);
            }
        }

        private void SetTargetAndMarker(Vector3 worldPoint)
        {
            if (!_crowdWorld.SetMoveTarget(worldPoint))
            {
                return;
            }

            Vector3 snapped = _crowdWorld.Grid.GridToWorld(_crowdWorld.CurrentTarget, _crowdWorld.Grid.Origin.y + 0.08f);
            _targetMarker.position = snapped;
        }

        private void ToggleStructureAt(GridCoord minCell)
        {
            IGridMap grid = _crowdWorld.Grid;
            const int footprintSize = 2;

            if (minCell.X < 0 || minCell.Y < 0 || minCell.X + footprintSize > grid.Width || minCell.Y + footprintSize > grid.Height)
            {
                return;
            }

            if (_structureVisuals.TryGetValue(minCell, out GameObject existing))
            {
                _crowdWorld.SetStructureFootprint(minCell.X, minCell.Y, footprintSize, footprintSize, false);
                _structureVisuals.Remove(minCell);
                Destroy(existing);
                return;
            }

            _crowdWorld.SetStructureFootprint(minCell.X, minCell.Y, footprintSize, footprintSize, true);

            GameObject building = GameObject.CreatePrimitive(PrimitiveType.Cube);
            building.name = $"Building_{minCell.X}_{minCell.Y}";
            building.transform.SetParent(transform, false);

            float sizeWorld = footprintSize * grid.CellSize;
            float height = sizeWorld * 0.75f;
            Vector3 minCorner = grid.Origin + new Vector3(minCell.X * grid.CellSize, 0f, minCell.Y * grid.CellSize);
            building.transform.position = minCorner + new Vector3(sizeWorld * 0.5f, height * 0.5f, sizeWorld * 0.5f);
            building.transform.localScale = new Vector3(sizeWorld * 0.96f, height, sizeWorld * 0.96f);

            if (building.TryGetComponent(out Collider buildingCollider))
            {
                Destroy(buildingCollider);
            }

            ApplyColor(building, _structureColor);
            _structureVisuals.Add(minCell, building);
        }

        private void SyncUnitTransforms()
        {
            CrowdSimulator simulator = _crowdWorld.Simulator;
            float groundY = _crowdWorld.Grid.Origin.y;
            float halfHeight = _unitRadius;
            float rotStep = _turnSpeed * Time.deltaTime;

            for (int i = 0; i < _agentIds.Length; i++)
            {
                int agentId = _agentIds[i];
                if (!simulator.IsValidAgent(agentId))
                {
                    continue;
                }

                CrowdAgent agent = simulator.GetAgent(agentId);
                Transform unitTransform = _unitTransforms[i];
                unitTransform.position = new Vector3(agent.Position.x, groundY + halfHeight, agent.Position.y);

                if (agent.Velocity.sqrMagnitude > 0.05f)
                {
                    Vector3 forward = new Vector3(agent.Velocity.x, 0f, agent.Velocity.y);
                    Quaternion targetRot = Quaternion.LookRotation(forward, Vector3.up);
                    unitTransform.rotation = Quaternion.Slerp(unitTransform.rotation, targetRot, rotStep);
                }
            }
        }

        private bool TryRaycastGround(out Vector3 hitPoint)
        {
            Vector2 screenPos = GetPointerPosition();
            Ray ray = _mainCamera.ScreenPointToRay(screenPos);
            Plane groundPlane = new Plane(Vector3.up, _crowdWorld.Grid.Origin);

            if (groundPlane.Raycast(ray, out float enter))
            {
                hitPoint = ray.GetPoint(enter);
                return true;
            }

            hitPoint = Vector3.zero;
            return false;
        }

        private void ApplyColor(GameObject target, Color color)
        {
            if (!target.TryGetComponent(out Renderer targetRenderer))
            {
                return;
            }

            targetRenderer.GetPropertyBlock(_propertyBlock);
            _propertyBlock.SetColor(BaseColorPropertyId, color);
            _propertyBlock.SetColor(ColorPropertyId, color);
            targetRenderer.SetPropertyBlock(_propertyBlock);
        }

        private static bool WasLeftMousePressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetMouseButtonDown(0);
#else
            return false;
#endif
        }

        private static bool WasRightMousePressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetMouseButtonDown(1);
#else
            return false;
#endif
        }

        private static Vector2 GetPointerPosition()
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.mousePosition;
#else
            return Vector2.zero;
#endif
        }
    }
}