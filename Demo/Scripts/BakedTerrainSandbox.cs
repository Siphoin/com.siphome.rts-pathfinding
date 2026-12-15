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
    /// Runtime sandbox operating on a pre-baked <see cref="NavigationMapAsset"/> loaded by <see cref="RtsCrowdWorld"/>,
    /// placing Knights and a WASD-controllable Hero directly onto baked terrain elevations.
    /// </summary>
    public sealed class BakedTerrainSandbox : MonoBehaviour
    {
        private static readonly int BaseColorPropertyId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorPropertyId = Shader.PropertyToID("_Color");

        [Header("Dependencies")]
        [SerializeField]
        private RtsCrowdWorld _crowdWorld;

        [SerializeField]
        private Terrain _sceneTerrain;

        [Header("Knights Squad (2x2 Scale)")]
        [SerializeField, Min(4)]
        private int _knightCount = 14;

        [SerializeField, Min(0.2f)]
        private float _knightRadius = 0.45f;

        [SerializeField, Min(1f)]
        private float _knightSpeed = 6.8f;

        [SerializeField, Min(60f)]
        private float _visualTurnDegreesPerSecond = 400f;

        [Header("Hero (WASD Controllable)")]
        [SerializeField, Min(0.2f)]
        private float _heroRadius = 0.48f;

        [SerializeField, Min(1f)]
        private float _heroMoveSpeed = 4.6f;

        [Header("Colors")]
        [SerializeField]
        private Color _knightColor = new Color(0.22f, 0.58f, 0.96f);

        [SerializeField]
        private Color _heroColor = new Color(0.96f, 0.78f, 0.16f);

        [SerializeField]
        private Color _dynamicBuildingColor = new Color(0.68f, 0.23f, 0.20f);

        private Camera _mainCamera;
        private MaterialPropertyBlock _propertyBlock;

        private int[] _knightIds;
        private Transform[] _knightTransforms;
        private int _heroId;
        private Transform _heroTransform;
        private readonly Dictionary<GridCoord, GameObject> _dynamicBuildings = new Dictionary<GridCoord, GameObject>();

        private void Awake()
        {
            _mainCamera = Camera.main;
            _propertyBlock = new MaterialPropertyBlock();

            if (_sceneTerrain == null)
            {
                _sceneTerrain = Terrain.activeTerrain;
            }

            if (_crowdWorld == null && !TryGetComponent(out _crowdWorld))
            {
                Debug.LogError($"{nameof(BakedTerrainSandbox)} requires an {nameof(RtsCrowdWorld)} reference.", this);
                enabled = false;
                return;
            }

            _crowdWorld.EnsureInitialized();
        }

        private void Start()
        {
            SpawnHero();
            SpawnKnights();
            _crowdWorld.SetSurroundTarget(_heroId);
        }

        private void Update()
        {
            HandleHeroMovementInput();
            HandlePointerAndCommandInput();
            SyncVisualTransforms();
        }

        private void SpawnHero()
        {
            IGridMap grid = _crowdWorld.Grid;
            GridCoord preferred = new GridCoord(Mathf.RoundToInt(grid.Width * 0.82f), Mathf.RoundToInt(grid.Height * 0.72f));
            GridCoord heroCell = FindNearestWalkableAnchor(preferred, 2);

            Vector3 heroPos = ClearanceMap.AnchorToWorldCenter(grid, heroCell, 2);
            heroPos.y = SampleGroundHeight(heroPos.x, heroPos.z) + _heroRadius * 1.2f;

            _heroId = _crowdWorld.SpawnAgent(heroPos, _heroRadius, _heroMoveSpeed, isKinematic: true);

            GameObject heroCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            heroCube.name = "HeroTarget";
            heroCube.transform.SetParent(transform, false);
            heroCube.transform.position = heroPos;
            heroCube.transform.localScale = new Vector3(_heroRadius * 2f, _heroRadius * 2.4f, _heroRadius * 2f);
            RemoveCollider(heroCube);
            ApplyColor(heroCube, _heroColor);
            _heroTransform = heroCube.transform;
        }

        private void SpawnKnights()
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
                cube.transform.localScale = new Vector3(_knightRadius * 1.75f, _knightRadius * 1.6f, _knightRadius * 2.05f);
                RemoveCollider(cube);
                ApplyColor(cube, _knightColor);
                _knightTransforms[i] = cube.transform;
            }
        }

        private Vector3 GetKnightSpawnPosition(int index)
        {
            IGridMap grid = _crowdWorld.Grid;
            int cols = 3;
            float spacing = _knightRadius * 2.35f;
            GridCoord preferred = new GridCoord(Mathf.RoundToInt(grid.Width * 0.14f), Mathf.RoundToInt(grid.Height * 0.30f));
            GridCoord anchorCell = FindNearestWalkableAnchor(preferred, 2);
            Vector3 anchor = ClearanceMap.AnchorToWorldCenter(grid, anchorCell, 2);

            int col = index % cols;
            int row = index / cols;
            int totalRows = Mathf.CeilToInt((float)_knightCount / cols);

            float offsetX = (col - (cols - 1) * 0.5f) * spacing;
            float offsetZ = (row - (totalRows - 1) * 0.5f) * spacing;
            float worldX = anchor.x + offsetX;
            float worldZ = anchor.z + offsetZ;
            float worldY = SampleGroundHeight(worldX, worldZ) + _knightRadius * 0.8f;

            return new Vector3(worldX, worldY, worldZ);
        }

        private GridCoord FindNearestWalkableAnchor(GridCoord preferred, int footprint)
        {
            IGridMap grid = _crowdWorld.Grid;
            for (int radius = 0; radius < 16; radius++)
            {
                for (int dy = -radius; dy <= radius; dy++)
                {
                    for (int dx = -radius; dx <= radius; dx++)
                    {
                        int ax = preferred.X + dx;
                        int ay = preferred.Y + dy;
                        if (IsFootprintWalkable(grid, ax, ay, footprint))
                        {
                            return new GridCoord(ax, ay);
                        }
                    }
                }
            }

            return preferred;
        }

        private static bool IsFootprintWalkable(IGridMap grid, int minX, int minY, int size)
        {
            for (int y = minY; y < minY + size; y++)
            {
                for (int x = minX; x < minX + size; x++)
                {
                    if (!grid.IsWalkable(x, y))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private void HandleHeroMovementInput()
        {
            if (!_crowdWorld.Simulator.IsValidAgent(_heroId))
            {
                return;
            }

            Vector2 moveInput = ReadHeroMoveAxes();
            if (moveInput.sqrMagnitude > 1f)
            {
                moveInput.Normalize();
            }

            _crowdWorld.Simulator.SetDesiredDirection(_heroId, moveInput);
        }

        private void HandlePointerAndCommandInput()
        {
            if (_mainCamera == null)
            {
                return;
            }

            if (WasKeyPressed(KeyCode.E))
            {
                _crowdWorld.SetSurroundTarget(_heroId);
            }

            if (WasKeyPressed(KeyCode.R))
            {
                ResetSimulation();
            }

            if (WasLeftMousePressed() && TryRaycastTerrain(out Vector3 movePoint))
            {
                CrowdAgent hero = _crowdWorld.Simulator.GetAgent(_heroId);
                if (Vector2.Distance(new Vector2(movePoint.x, movePoint.z), hero.Position) <= 1.5f)
                {
                    _crowdWorld.SetSurroundTarget(_heroId);
                }
                else
                {
                    _crowdWorld.SetMoveTarget(movePoint);
                }
            }

            if (WasRightMousePressed() && TryRaycastTerrain(out Vector3 buildPoint))
            {
                ToggleDynamicBuilding4x4(_crowdWorld.Grid.WorldToGrid(buildPoint));
            }
        }

        private void ResetSimulation()
        {
            IGridMap grid = _crowdWorld.Grid;
            GridCoord preferred = new GridCoord(Mathf.RoundToInt(grid.Width * 0.82f), Mathf.RoundToInt(grid.Height * 0.72f));
            GridCoord heroCell = FindNearestWalkableAnchor(preferred, 2);
            Vector3 heroPos = ClearanceMap.AnchorToWorldCenter(grid, heroCell, 2);
            _crowdWorld.Simulator.SetPosition(_heroId, new Vector2(heroPos.x, heroPos.z));

            for (int i = 0; i < _knightIds.Length; i++)
            {
                Vector3 pos = GetKnightSpawnPosition(i);
                _crowdWorld.Simulator.SetPosition(_knightIds[i], new Vector2(pos.x, pos.z));
                _crowdWorld.Simulator.SetSettled(_knightIds[i], false);
            }

            _crowdWorld.SetSurroundTarget(_heroId);
        }

        private void ToggleDynamicBuilding4x4(GridCoord minCell)
        {
            IGridMap grid = _crowdWorld.Grid;
            const int footprintSize = 4;

            if (minCell.X < 0 || minCell.Y < 0 || minCell.X + footprintSize > grid.Width || minCell.Y + footprintSize > grid.Height)
            {
                return;
            }

            if (_dynamicBuildings.TryGetValue(minCell, out GameObject existing))
            {
                _crowdWorld.SetStructureFootprint(minCell.X, minCell.Y, footprintSize, footprintSize, false);
                _dynamicBuildings.Remove(minCell);
                Destroy(existing);
                return;
            }

            _crowdWorld.SetStructureFootprint(minCell.X, minCell.Y, footprintSize, footprintSize, true);

            float sizeWorld = footprintSize * grid.CellSize;
            float height = sizeWorld * 0.75f;
            float centerX = grid.Origin.x + (minCell.X + footprintSize * 0.5f) * grid.CellSize;
            float centerZ = grid.Origin.z + (minCell.Y + footprintSize * 0.5f) * grid.CellSize;
            float groundY = SampleGroundHeight(centerX, centerZ);

            GameObject building = GameObject.CreatePrimitive(PrimitiveType.Cube);
            building.name = $"DynamicBuilding_{minCell.X}_{minCell.Y}";
            building.transform.SetParent(transform, false);
            building.transform.position = new Vector3(centerX, groundY + height * 0.5f, centerZ);
            building.transform.localScale = new Vector3(sizeWorld * 0.94f, height, sizeWorld * 0.94f);
            RemoveCollider(building);
            ApplyColor(building, _dynamicBuildingColor);

            _dynamicBuildings.Add(minCell, building);
        }

        private void SyncVisualTransforms()
        {
            CrowdSimulator simulator = _crowdWorld.Simulator;
            float maxTurnStep = _visualTurnDegreesPerSecond * Time.deltaTime;

            if (_heroTransform != null && simulator.IsValidAgent(_heroId))
            {
                CrowdAgent hero = simulator.GetAgent(_heroId);
                float heroGroundY = SampleGroundHeight(hero.Position.x, hero.Position.y);
                _heroTransform.position = new Vector3(hero.Position.x, heroGroundY + _heroRadius * 1.2f, hero.Position.y);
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
                float groundY = SampleGroundHeight(knight.Position.x, knight.Position.y);
                knightTransform.position = new Vector3(knight.Position.x, groundY + _knightRadius * 0.8f, knight.Position.y);

                if (knight.Velocity.sqrMagnitude > 0.08f)
                {
                    Vector3 forward = new Vector3(knight.Velocity.x, 0f, knight.Velocity.y);
                    Quaternion targetRot = Quaternion.LookRotation(forward, Vector3.up);
                    knightTransform.rotation = Quaternion.RotateTowards(knightTransform.rotation, targetRot, maxTurnStep);
                }
            }
        }

        private float SampleGroundHeight(float worldX, float worldZ)
        {
            if (_sceneTerrain != null)
            {
                return _sceneTerrain.SampleHeight(new Vector3(worldX, 0f, worldZ)) + _sceneTerrain.transform.position.y;
            }

            IGridMap grid = _crowdWorld.Grid;
            if (grid != null && grid.HasHeightData)
            {
                GridCoord cell = grid.WorldToGrid(new Vector3(worldX, 0f, worldZ));
                if (grid.InBounds(cell))
                {
                    return grid.Origin.y + grid.GetHeightByIndex(grid.ToIndex(cell.X, cell.Y));
                }
            }

            return grid != null ? grid.Origin.y : 0f;
        }

        private bool TryRaycastTerrain(out Vector3 hitPoint)
        {
            Ray ray = _mainCamera.ScreenPointToRay(GetPointerPosition());
            if (_sceneTerrain != null && _sceneTerrain.TryGetComponent(out TerrainCollider terrainCollider))
            {
                if (terrainCollider.Raycast(ray, out RaycastHit hit, 500f))
                {
                    hitPoint = hit.point;
                    return true;
                }
            }

            Plane fallbackPlane = new Plane(Vector3.up, _crowdWorld.Grid.Origin);
            if (fallbackPlane.Raycast(ray, out float enter))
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

        private static void RemoveCollider(GameObject target)
        {
            if (target.TryGetComponent(out Collider col))
            {
                Destroy(col);
            }
        }

        private static Vector2 ReadHeroMoveAxes()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            if (kb == null)
            {
                return Vector2.zero;
            }

            float x = (kb.dKey.isPressed || kb.rightArrowKey.isPressed ? 1f : 0f) -
                      (kb.aKey.isPressed || kb.leftArrowKey.isPressed ? 1f : 0f);
            float y = (kb.wKey.isPressed || kb.upArrowKey.isPressed ? 1f : 0f) -
                      (kb.sKey.isPressed || kb.downArrowKey.isPressed ? 1f : 0f);
            return new Vector2(x, y);
#elif ENABLE_LEGACY_INPUT_MANAGER
            return new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
#else
            return Vector2.zero;
#endif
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

        private static bool WasKeyPressed(KeyCode keyCode)
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            if (kb == null)
            {
                return false;
            }

            return keyCode == KeyCode.E ? kb.eKey.wasPressedThisFrame : kb.rKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(keyCode);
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