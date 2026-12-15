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
    /// WC3-style Knights (2x2 footprint) surround sandbox demonstrating clearance-aware pathing,
    /// turn-rate limited steering, and 360-degree ring encirclement around a kinematic Hero target.
    /// </summary>
    public sealed class KnightsSurroundSandbox : MonoBehaviour
    {
        private static readonly int BaseColorPropertyId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorPropertyId = Shader.PropertyToID("_Color");

        [Header("Dependencies")]
        [SerializeField]
        private RtsCrowdWorld _crowdWorld;

        [Header("Knights Squad (2x2 Scale)")]
        [SerializeField, Min(4)]
        private int _knightCount = 12;

        [SerializeField, Min(0.2f)]
        private float _knightRadius = 0.45f;

        [SerializeField, Min(1f)]
        private float _knightSpeed = 6.8f;

        [SerializeField, Min(60f)]
        private float _visualTurnDegreesPerSecond = 400f;

        [Header("Hero Target (2x2 Scale)")]
        [SerializeField, Min(0.2f)]
        private float _heroRadius = 0.48f;

        [Header("Colors")]
        [SerializeField]
        private Color _groundColor = new Color(0.15f, 0.17f, 0.21f);

        [SerializeField]
        private Color _knightColor = new Color(0.22f, 0.58f, 0.96f);

        [SerializeField]
        private Color _heroColor = new Color(0.95f, 0.78f, 0.18f);

        [SerializeField]
        private Color _structureColor = new Color(0.72f, 0.27f, 0.24f);

        private Camera _mainCamera;
        private MaterialPropertyBlock _propertyBlock;

        private int[] _knightIds;
        private Transform[] _knightTransforms;
        private int _heroId;
        private Transform _heroTransform;
        private readonly Dictionary<GridCoord, GameObject> _structureVisuals = new Dictionary<GridCoord, GameObject>();

        private void Awake()
        {
            _mainCamera = Camera.main;
            _propertyBlock = new MaterialPropertyBlock();

            if (_crowdWorld == null && !TryGetComponent(out _crowdWorld))
            {
                Debug.LogError($"{nameof(KnightsSurroundSandbox)} requires an {nameof(RtsCrowdWorld)} reference.", this);
                enabled = false;
                return;
            }

            _crowdWorld.EnsureInitialized();
        }

        private void Start()
        {
            BuildGroundVisual();
            PlaceTestWallsWithNarrowAndWideGaps();
            SpawnHero();
            SpawnKnightsOnWestFlank();
            _crowdWorld.SetSurroundTarget(_heroId);
        }

        private void Update()
        {
            HandleInput();
            SyncVisualTransforms();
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

        private void PlaceTestWallsWithNarrowAndWideGaps()
        {
            IGridMap grid = _crowdWorld.Grid;
            int wallX = grid.Width / 2 - 2;
            int midY = grid.Height / 2;

            // Leave a narrow 1-cell gap (0.5m) at midY and wider 4-cell gaps above and below.
            for (int y = 6; y < midY - 2; y += 4)
            {
                if (y + 4 <= midY - 1)
                {
                    ToggleBuilding4x4(new GridCoord(wallX, y));
                }
            }

            // Two 4x4 pillars separated by a 1-cell gap (0.5m): 2x2 Knights must bypass this gap.
            ToggleBuilding4x4(new GridCoord(wallX, midY - 4));
            ToggleBuilding4x4(new GridCoord(wallX, midY + 1));

            for (int y = midY + 8; y <= grid.Height - 10; y += 4)
            {
                ToggleBuilding4x4(new GridCoord(wallX, y));
            }
        }

        private void SpawnHero()
        {
            IGridMap grid = _crowdWorld.Grid;
            Vector3 heroPos = grid.GridToWorld(new GridCoord(grid.Width - 12, grid.Height / 2), _heroRadius);
            _heroId = _crowdWorld.SpawnAgent(heroPos, _heroRadius, 0f, isKinematic: true);

            GameObject heroCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            heroCube.name = "HeroTarget";
            heroCube.transform.SetParent(transform, false);
            heroCube.transform.position = heroPos;
            heroCube.transform.localScale = new Vector3(_heroRadius * 2f, _heroRadius * 2.4f, _heroRadius * 2f);

            if (heroCube.TryGetComponent(out Collider heroCollider))
            {
                Destroy(heroCollider);
            }

            ApplyColor(heroCube, _heroColor);
            _heroTransform = heroCube.transform;
        }

        private void SpawnKnightsOnWestFlank()
        {
            _knightIds = new int[_knightCount];
            _knightTransforms = new Transform[_knightCount];

            for (int i = 0; i < _knightCount; i++)
            {
                Vector3 pos = GetKnightSpawnPosition(i);
                _knightIds[i] = _crowdWorld.SpawnAgent(pos, _knightRadius, _knightSpeed);

                GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = $"Knight_{i}";
                cube.transform.SetParent(transform, false);
                cube.transform.position = pos;
                // Slightly elongated body along local +Z like cavalry.
                cube.transform.localScale = new Vector3(_knightRadius * 1.75f, _knightRadius * 1.6f, _knightRadius * 2.05f);

                if (cube.TryGetComponent(out Collider knightCollider))
                {
                    Destroy(knightCollider);
                }

                ApplyColor(cube, _knightColor);
                _knightTransforms[i] = cube.transform;
            }
        }

        private Vector3 GetKnightSpawnPosition(int index)
        {
            IGridMap grid = _crowdWorld.Grid;
            int cols = 3;
            float spacing = _knightRadius * 2.3f;
            Vector3 anchor = grid.GridToWorld(new GridCoord(6, grid.Height / 2));

            int col = index % cols;
            int row = index / cols;
            int totalRows = Mathf.CeilToInt((float)_knightCount / cols);

            float offsetX = (col - (cols - 1) * 0.5f) * spacing;
            float offsetZ = (row - (totalRows - 1) * 0.5f) * spacing;
            return anchor + new Vector3(offsetX, _knightRadius * 0.8f, offsetZ);
        }

        private void HandleInput()
        {
            if (_mainCamera == null)
            {
                return;
            }

            if (WasKeyPressed(Key.E))
            {
                _crowdWorld.SetSurroundTarget(_heroId);
            }

            if (WasKeyPressed(Key.R))
            {
                ResetKnightsPosition();
            }

            if (WasLeftMousePressed() && TryRaycastGround(out Vector3 movePoint))
            {
                CrowdAgent hero = _crowdWorld.Simulator.GetAgent(_heroId);
                Vector2 clickPlanar = new Vector2(movePoint.x, movePoint.z);
                if (Vector2.Distance(clickPlanar, hero.Position) <= 1.3f)
                {
                    _crowdWorld.SetSurroundTarget(_heroId);
                }
                else
                {
                    _crowdWorld.SetMoveTarget(movePoint);
                }
            }

            if (WasRightMousePressed() && TryRaycastGround(out Vector3 buildPoint))
            {
                GridCoord minCell = _crowdWorld.Grid.WorldToGrid(buildPoint);
                ToggleBuilding4x4(minCell);
            }
        }

        private void ResetKnightsPosition()
        {
            for (int i = 0; i < _knightIds.Length; i++)
            {
                Vector3 pos = GetKnightSpawnPosition(i);
                _crowdWorld.Simulator.SetPosition(_knightIds[i], new Vector2(pos.x, pos.z));
                _crowdWorld.Simulator.SetSettled(_knightIds[i], false);
            }

            _crowdWorld.SetSurroundTarget(_heroId);
        }

        private void ToggleBuilding4x4(GridCoord minCell)
        {
            IGridMap grid = _crowdWorld.Grid;
            const int footprintSize = 4;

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
            building.name = $"Building4x4_{minCell.X}_{minCell.Y}";
            building.transform.SetParent(transform, false);

            float sizeWorld = footprintSize * grid.CellSize;
            float height = sizeWorld * 0.7f;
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

        private void SyncVisualTransforms()
        {
            CrowdSimulator simulator = _crowdWorld.Simulator;
            float groundY = _crowdWorld.Grid.Origin.y;
            float maxTurnStep = _visualTurnDegreesPerSecond * Time.deltaTime;

            if (_heroTransform != null && simulator.IsValidAgent(_heroId))
            {
                CrowdAgent hero = simulator.GetAgent(_heroId);
                _heroTransform.position = new Vector3(hero.Position.x, groundY + _heroRadius * 1.2f, hero.Position.y);
            }

            for (int i = 0; i < _knightIds.Length; i++)
            {
                int id = _knightIds[i];
                if (!simulator.IsValidAgent(id))
                {
                    continue;
                }

                CrowdAgent knight = simulator.GetAgent(id);
                Transform knightTransform = _knightTransforms[i];
                knightTransform.position = new Vector3(knight.Position.x, groundY + _knightRadius * 0.8f, knight.Position.y);

                if (knight.Velocity.sqrMagnitude > 0.08f)
                {
                    Vector3 forward = new Vector3(knight.Velocity.x, 0f, knight.Velocity.y);
                    Quaternion targetRot = Quaternion.LookRotation(forward, Vector3.up);
                    knightTransform.rotation = Quaternion.RotateTowards(knightTransform.rotation, targetRot, maxTurnStep);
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

        private static bool WasKeyPressed(Key key)
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current[key].wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return key == Key.E ? Input.GetKeyDown(KeyCode.E) : Input.GetKeyDown(KeyCode.R);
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