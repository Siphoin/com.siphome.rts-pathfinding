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
    /// Complex WC3-style town map on a Plane with paved roads (cost 1), rough terrain (cost 4),
    /// multi-footprint buildings, 1x1/2x2 decor obstacles, and a WASD-controllable Hero target.
    /// </summary>
    public sealed class ComplexTownSandbox : MonoBehaviour
    {
        private static readonly int BaseColorPropertyId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorPropertyId = Shader.PropertyToID("_Color");

        [Header("Dependencies")]
        [SerializeField]
        private RtsCrowdWorld _crowdWorld;

        [Header("Knights Squad (2x2)")]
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

        [Header("Palette")]
        [SerializeField]
        private Color _terrainColor = new Color(0.20f, 0.27f, 0.19f);

        [SerializeField]
        private Color _roadColor = new Color(0.32f, 0.31f, 0.28f);

        [SerializeField]
        private Color _buildingColor = new Color(0.58f, 0.49f, 0.40f);

        [SerializeField]
        private Color _roofColor = new Color(0.68f, 0.24f, 0.21f);

        [SerializeField]
        private Color _treeTrunkColor = new Color(0.36f, 0.23f, 0.14f);

        [SerializeField]
        private Color _treeCanopyColor = new Color(0.14f, 0.42f, 0.18f);

        [SerializeField]
        private Color _decorRockColor = new Color(0.45f, 0.47f, 0.50f);

        [SerializeField]
        private Color _knightColor = new Color(0.22f, 0.58f, 0.96f);

        [SerializeField]
        private Color _heroColor = new Color(0.96f, 0.78f, 0.16f);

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

            if (_crowdWorld == null && !TryGetComponent(out _crowdWorld))
            {
                Debug.LogError($"{nameof(ComplexTownSandbox)} requires an {nameof(RtsCrowdWorld)} reference.", this);
                enabled = false;
                return;
            }

            _crowdWorld.EnsureInitialized();
        }

        private void Start()
        {
            BuildPlaneSurface();
            ConfigureTerrainCostsAndRoads();
            BuildTownLayoutAndDecor();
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

        private void BuildPlaneSurface()
        {
            IGridMap grid = _crowdWorld.Grid;
            float worldWidth = grid.Width * grid.CellSize;
            float worldHeight = grid.Height * grid.CellSize;

            GameObject plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
            plane.name = "TownGroundPlane";
            plane.transform.SetParent(transform, false);
            plane.transform.position = grid.Origin + new Vector3(worldWidth * 0.5f, 0f, worldHeight * 0.5f);
            // Unity's Plane primitive is 10x10 units at scale (1, 1, 1).
            plane.transform.localScale = new Vector3(worldWidth * 0.1f, 1f, worldHeight * 0.1f);

            if (plane.TryGetComponent(out Collider planeCollider))
            {
                Destroy(planeCollider);
            }

            ApplyColor(plane, _terrainColor);
        }

        private void ConfigureTerrainCostsAndRoads()
        {
            if (!(_crowdWorld.Grid is GridMap mutableGrid))
            {
                return;
            }

            // Default grass/mud outside paved streets costs 4x so paths strongly favor town roads.
            for (int y = 0; y < mutableGrid.Height; y++)
            {
                for (int x = 0; x < mutableGrid.Width; x++)
                {
                    mutableGrid.SetCost(x, y, 4);
                }
            }

            // Main East-West Avenue + North/South bypasses + West/East plazas.
            PaintRoadRect(mutableGrid, 4, 22, 11, 16);
            PaintRoadRect(mutableGrid, 44, 20, 12, 20);
            PaintRoadRect(mutableGrid, 15, 28, 30, 4);
            PaintRoadRect(mutableGrid, 15, 46, 30, 4);
            PaintRoadRect(mutableGrid, 15, 10, 30, 4);
            PaintRoadRect(mutableGrid, 15, 10, 4, 40);
            PaintRoadRect(mutableGrid, 41, 10, 4, 40);
        }

        private void PaintRoadRect(GridMap grid, int minX, int minY, int sizeX, int sizeY)
        {
            for (int y = minY; y < minY + sizeY; y++)
            {
                for (int x = minX; x < minX + sizeX; x++)
                {
                    grid.SetCost(x, y, 1);
                }
            }

            float w = sizeX * grid.CellSize;
            float h = sizeY * grid.CellSize;
            GameObject roadStrip = GameObject.CreatePrimitive(PrimitiveType.Cube);
            roadStrip.name = $"Road_{minX}_{minY}";
            roadStrip.transform.SetParent(transform, false);
            roadStrip.transform.position = grid.Origin + new Vector3(minX * grid.CellSize + w * 0.5f, 0.01f, minY * grid.CellSize + h * 0.5f);
            roadStrip.transform.localScale = new Vector3(w, 0.02f, h);

            if (roadStrip.TryGetComponent(out Collider roadCollider))
            {
                Destroy(roadCollider);
            }

            ApplyColor(roadStrip, _roadColor);
        }

        private void BuildTownLayoutAndDecor()
        {
            // Core town buildings with 1-cell narrow alleys and 4-cell main roads.
            PlaceBuilding(new GridCoord(26, 34), 8, 8, 3.2f, "TownHall");
            PlaceBuilding(new GridCoord(27, 18), 6, 6, 2.4f, "Barracks");
            PlaceBuilding(new GridCoord(20, 34), 4, 4, 1.6f, "Farm_NW1");
            PlaceBuilding(new GridCoord(20, 39), 4, 4, 1.6f, "Farm_NW2"); // Leaves 1-cell alley at y=38.
            PlaceBuilding(new GridCoord(36, 34), 4, 4, 1.6f, "Farm_NE");
            PlaceBuilding(new GridCoord(20, 23), 3, 3, 2.8f, "WatchTower_W");
            PlaceBuilding(new GridCoord(37, 23), 3, 3, 2.8f, "WatchTower_E");

            // 1x1 crate inside the 4-cell avenue (y=28..31), forcing 2x2 Knights onto the 2-cell lane y=30..31.
            PlaceDecorRock(new GridCoord(30, 29), 1);

            // Courtyard rocks and outer forest trees.
            PlaceDecorRock(new GridCoord(46, 25), 2);
            PlaceDecorRock(new GridCoord(46, 34), 2);
            PlaceDecorRock(new GridCoord(53, 22), 1);

            int[] treeCoords =
            {
                6, 52,  12, 53,  20, 52,  28, 53,  36, 52,  46, 52,  52, 53,
                6, 5,   12, 4,   20, 5,   28, 4,   36, 5,   46, 5,   52, 4,
                2, 44,  2, 14,   55, 44,  55, 14
            };

            for (int i = 0; i < treeCoords.Length; i += 2)
            {
                PlaceDecorTree(new GridCoord(treeCoords[i], treeCoords[i + 1]));
            }
        }

        private void PlaceBuilding(GridCoord minCell, int sizeX, int sizeY, float height, string buildingName)
        {
            IGridMap grid = _crowdWorld.Grid;
            _crowdWorld.SetStructureFootprint(minCell.X, minCell.Y, sizeX, sizeY, true);

            float w = sizeX * grid.CellSize;
            float d = sizeY * grid.CellSize;
            Vector3 centerBase = grid.Origin + new Vector3(minCell.X * grid.CellSize + w * 0.5f, 0f, minCell.Y * grid.CellSize + d * 0.5f);

            GameObject root = new GameObject(buildingName);
            root.transform.SetParent(transform, false);
            root.transform.position = centerBase;

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, height * 0.4f, 0f);
            body.transform.localScale = new Vector3(w * 0.94f, height * 0.8f, d * 0.94f);
            RemoveCollider(body);
            ApplyColor(body, _buildingColor);

            GameObject roof = GameObject.CreatePrimitive(PrimitiveType.Cube);
            roof.transform.SetParent(root.transform, false);
            roof.transform.localPosition = new Vector3(0f, height * 0.88f, 0f);
            roof.transform.localScale = new Vector3(w * 0.78f, height * 0.24f, d * 0.78f);
            RemoveCollider(roof);
            ApplyColor(roof, _roofColor);
        }

        private void PlaceDecorTree(GridCoord minCell)
        {
            IGridMap grid = _crowdWorld.Grid;
            _crowdWorld.SetStructureFootprint(minCell.X, minCell.Y, 2, 2, true);

            float sizeWorld = 2f * grid.CellSize;
            Vector3 baseCenter = grid.Origin + new Vector3(minCell.X * grid.CellSize + sizeWorld * 0.5f, 0f, minCell.Y * grid.CellSize + sizeWorld * 0.5f);

            GameObject tree = new GameObject($"Tree_{minCell.X}_{minCell.Y}");
            tree.transform.SetParent(transform, false);
            tree.transform.position = baseCenter;

            GameObject trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            trunk.transform.SetParent(tree.transform, false);
            trunk.transform.localPosition = new Vector3(0f, 0.55f, 0f);
            trunk.transform.localScale = new Vector3(sizeWorld * 0.35f, 0.55f, sizeWorld * 0.35f);
            RemoveCollider(trunk);
            ApplyColor(trunk, _treeTrunkColor);

            GameObject canopy = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            canopy.transform.SetParent(tree.transform, false);
            canopy.transform.localPosition = new Vector3(0f, 1.35f, 0f);
            canopy.transform.localScale = new Vector3(sizeWorld * 1.15f, sizeWorld * 1.05f, sizeWorld * 1.15f);
            RemoveCollider(canopy);
            ApplyColor(canopy, _treeCanopyColor);
        }

        private void PlaceDecorRock(GridCoord minCell, int footprintSize)
        {
            IGridMap grid = _crowdWorld.Grid;
            _crowdWorld.SetStructureFootprint(minCell.X, minCell.Y, footprintSize, footprintSize, true);

            float sizeWorld = footprintSize * grid.CellSize;
            float height = sizeWorld * 0.65f;
            Vector3 baseCenter = grid.Origin + new Vector3(minCell.X * grid.CellSize + sizeWorld * 0.5f, height * 0.5f, minCell.Y * grid.CellSize + sizeWorld * 0.5f);

            GameObject rock = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rock.name = $"DecorRock_{minCell.X}_{minCell.Y}";
            rock.transform.SetParent(transform, false);
            rock.transform.position = baseCenter;
            rock.transform.localScale = new Vector3(sizeWorld * 0.88f, height, sizeWorld * 0.88f);
            RemoveCollider(rock);
            ApplyColor(rock, _decorRockColor);
        }

        private void SpawnHero()
        {
            IGridMap grid = _crowdWorld.Grid;
            Vector3 heroPos = ClearanceMap.AnchorToWorldCenter(grid, new GridCoord(50, 30), 2, _heroRadius * 1.2f);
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
            Vector3 anchor = ClearanceMap.AnchorToWorldCenter(grid, new GridCoord(8, 30), 2);

            int col = index % cols;
            int row = index / cols;
            int totalRows = Mathf.CeilToInt((float)_knightCount / cols);

            float offsetX = (col - (cols - 1) * 0.5f) * spacing;
            float offsetZ = (row - (totalRows - 1) * 0.5f) * spacing;
            return anchor + new Vector3(offsetX, _knightRadius * 0.8f, offsetZ);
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

            if (WasLeftMousePressed() && TryRaycastGround(out Vector3 movePoint))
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

            if (WasRightMousePressed() && TryRaycastGround(out Vector3 buildPoint))
            {
                ToggleDynamicBuilding4x4(_crowdWorld.Grid.WorldToGrid(buildPoint));
            }
        }

        private void ResetSimulation()
        {
            IGridMap grid = _crowdWorld.Grid;
            Vector3 heroPos = ClearanceMap.AnchorToWorldCenter(grid, new GridCoord(50, 30), 2);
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

            GameObject building = GameObject.CreatePrimitive(PrimitiveType.Cube);
            building.name = $"DynamicBuilding_{minCell.X}_{minCell.Y}";
            building.transform.SetParent(transform, false);

            float sizeWorld = footprintSize * grid.CellSize;
            float height = sizeWorld * 0.75f;
            Vector3 minCorner = grid.Origin + new Vector3(minCell.X * grid.CellSize, 0f, minCell.Y * grid.CellSize);
            building.transform.position = minCorner + new Vector3(sizeWorld * 0.5f, height * 0.5f, sizeWorld * 0.5f);
            building.transform.localScale = new Vector3(sizeWorld * 0.95f, height, sizeWorld * 0.95f);
            RemoveCollider(building);
            ApplyColor(building, _roofColor);

            _dynamicBuildings.Add(minCell, building);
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
            Ray ray = _mainCamera.ScreenPointToRay(GetPointerPosition());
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