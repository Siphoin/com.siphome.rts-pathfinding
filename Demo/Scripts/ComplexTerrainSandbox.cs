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
    /// Procedurally generates a multi-elevation Unity <see cref="Terrain"/> with ridges, plateaus,
    /// river valley, paved roads, impassable cliffs, and height-sampled RTS crowd navigation.
    /// </summary>
    public sealed class ComplexTerrainSandbox : MonoBehaviour
    {
        private static readonly int BaseColorPropertyId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorPropertyId = Shader.PropertyToID("_Color");

        [Header("Dependencies")]
        [SerializeField]
        private RtsCrowdWorld _crowdWorld;

        [Header("Terrain Dimensions & Relief")]
        [SerializeField]
        private int _seed = 1337;

        [SerializeField, Min(4f)]
        private float _maxTerrainHeight = 14f;

        [SerializeField, Range(0f, 1f)]
        private float _waterLevelNormalized = 0.20f;

        [SerializeField, Range(15f, 65f)]
        private float _maxWalkableSlopeDegrees = 34f;

        [SerializeField, Min(65)]
        private int _heightmapResolution = 257;

        [SerializeField, Min(64)]
        private int _alphamapResolution = 256;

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

        [Header("Palette")]
        [SerializeField]
        private Color _grassColor = new Color(0.21f, 0.34f, 0.18f);

        [SerializeField]
        private Color _roadColor = new Color(0.45f, 0.40f, 0.33f);

        [SerializeField]
        private Color _cliffColor = new Color(0.30f, 0.29f, 0.31f);

        [SerializeField]
        private Color _sandColor = new Color(0.58f, 0.53f, 0.38f);

        [SerializeField]
        private Color _waterColor = new Color(0.12f, 0.36f, 0.56f, 0.78f);

        [SerializeField]
        private Color _buildingColor = new Color(0.56f, 0.47f, 0.39f);

        [SerializeField]
        private Color _roofColor = new Color(0.68f, 0.23f, 0.20f);

        [SerializeField]
        private Color _knightColor = new Color(0.22f, 0.58f, 0.96f);

        [SerializeField]
        private Color _heroColor = new Color(0.96f, 0.78f, 0.16f);

        private Camera _mainCamera;
        private MaterialPropertyBlock _propertyBlock;
        private Terrain _terrain;
        private TerrainData _terrainData;
        private float _waterWorldY;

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
                Debug.LogError($"{nameof(ComplexTerrainSandbox)} requires an {nameof(RtsCrowdWorld)} reference.", this);
                enabled = false;
                return;
            }

            _crowdWorld.EnsureInitialized();
        }

        private void Start()
        {
            GenerateProceduralTerrain();
            CreateWaterSurface();
            SyncTerrainWalkabilityAndCosts();
            PlaceLandmarksAndObstacles();
            SpawnHero();
            SpawnKnights();
            _crowdWorld.SetSurroundTarget(_heroId);
        }

        private void OnDestroy()
        {
            if (_terrainData != null)
            {
                Destroy(_terrainData);
            }
        }

        private void Update()
        {
            HandleHeroMovementInput();
            HandlePointerAndCommandInput();
            SyncVisualTransforms();
        }

        private void GenerateProceduralTerrain()
        {
            IGridMap grid = _crowdWorld.Grid;
            float worldWidth = grid.Width * grid.CellSize;
            float worldLength = grid.Height * grid.CellSize;

            int hmRes = Mathf.ClosestPowerOfTwo(_heightmapResolution - 1) + 1;
            int alphaRes = Mathf.ClosestPowerOfTwo(_alphamapResolution);

            _terrainData = new TerrainData
            {
                heightmapResolution = hmRes,
                alphamapResolution = alphaRes,
                size = new Vector3(worldWidth, _maxTerrainHeight, worldLength)
            };

            TerrainLayer[] layers =
            {
                CreateSolidColorLayer("GrassLayer", _grassColor, 6f),
                CreateSolidColorLayer("RoadLayer", _roadColor, 4f),
                CreateSolidColorLayer("CliffLayer", _cliffColor, 8f),
                CreateSolidColorLayer("SandLayer", _sandColor, 5f)
            };
            _terrainData.terrainLayers = layers;

            float[,] heights = new float[hmRes, hmRes];
            float seedOffsetX = (_seed * 17.31f) % 1000f;
            float seedOffsetZ = (_seed * 29.17f) % 1000f;

            for (int z = 0; z < hmRes; z++)
            {
                float nz = (float)z / (hmRes - 1);
                for (int x = 0; x < hmRes; x++)
                {
                    float nx = (float)x / (hmRes - 1);
                    heights[z, x] = EvaluateNormalizedHeight(nx, nz, seedOffsetX, seedOffsetZ);
                }
            }

            _terrainData.SetHeights(0, 0, heights);
            PaintTerrainSplatmap(alphaRes);

            GameObject terrainObject = Terrain.CreateTerrainGameObject(_terrainData);
            terrainObject.name = "ProceduralRtsTerrain";
            terrainObject.transform.SetParent(transform, false);
            terrainObject.transform.position = grid.Origin;

            _terrain = terrainObject.GetComponent<Terrain>();
            _terrain.drawInstanced = true;
            _waterWorldY = grid.Origin.y + _waterLevelNormalized * _maxTerrainHeight;
        }

        private float EvaluateNormalizedHeight(float nx, float nz, float offsetX, float offsetZ)
        {
            // Multi-octave Perlin base relief.
            float h = 0.34f;
            h += (Mathf.PerlinNoise(nx * 3.2f + offsetX, nz * 3.2f + offsetZ) - 0.5f) * 0.24f;
            h += (Mathf.PerlinNoise(nx * 7.5f + offsetX * 1.7f, nz * 7.5f + offsetZ * 1.7f) - 0.5f) * 0.08f;

            // Perimeter mountain ridge enclosing the map edges.
            float edgeDist = Mathf.Min(Mathf.Min(nx, 1f - nx), Mathf.Min(nz, 1f - nz));
            if (edgeDist < 0.08f)
            {
                float rim = 1f - edgeDist / 0.08f;
                h += rim * rim * 0.55f;
            }

            // North-West high plateau and South-East fortified hill.
            float nwPlateau = SmoothRadialMask(nx, nz, 0.24f, 0.74f, 0.14f, 0.22f);
            float seHill = SmoothRadialMask(nx, nz, 0.78f, 0.24f, 0.12f, 0.20f);
            h = Mathf.Lerp(h, 0.62f, nwPlateau);
            h = Mathf.Lerp(h, 0.58f, seHill);

            // Central canyon ridge splitting North and South valleys, leaving West/East passes and a central bridge corridor.
            float ridgeDistZ = Mathf.Abs(nz - 0.50f);
            if (ridgeDistZ < 0.09f)
            {
                float ridgeMask = 1f - ridgeDistZ / 0.09f;
                float westPass = SmoothRadialMask(nx, nz, 0.18f, 0.50f, 0.05f, 0.11f);
                float centerPass = SmoothRadialMask(nx, nz, 0.50f, 0.50f, 0.04f, 0.09f);
                float eastPass = SmoothRadialMask(nx, nz, 0.82f, 0.50f, 0.05f, 0.11f);
                float passCut = Mathf.Max(westPass, Mathf.Max(centerPass, eastPass));

                float cliffHeight = 0.76f * ridgeMask * (1f - passCut);
                h += cliffHeight;
            }

            // Winding river channel running diagonally across the South-West to North-East sector, crossed by road bridges.
            float riverCenterX = 0.36f + 0.14f * Mathf.Sin(nz * Mathf.PI * 2.2f);
            float riverDist = Mathf.Abs(nx - riverCenterX);
            if (riverDist < 0.055f)
            {
                float riverMask = 1f - riverDist / 0.055f;
                float southBridge = SmoothRadialMask(nx, nz, riverCenterX, 0.24f, 0.03f, 0.065f);
                float northBridge = SmoothRadialMask(nx, nz, riverCenterX, 0.76f, 0.03f, 0.065f);
                float bridgeMask = Mathf.Max(southBridge, northBridge);

                float bedHeight = Mathf.Lerp(0.08f, 0.33f, bridgeMask);
                h = Mathf.Lerp(h, bedHeight, riverMask * riverMask);
            }

            // Flatten East staging plaza and West spawn terrace for clean squad formations.
            float westTerrace = SmoothRadialMask(nx, nz, 0.14f, 0.30f, 0.07f, 0.13f);
            float eastPlaza = SmoothRadialMask(nx, nz, 0.84f, 0.72f, 0.08f, 0.14f);
            h = Mathf.Lerp(h, 0.34f, westTerrace);
            h = Mathf.Lerp(h, 0.36f, eastPlaza);

            return Mathf.Clamp01(h);
        }

        private void PaintTerrainSplatmap(int alphaRes)
        {
            float[,,] splatmap = new float[alphaRes, alphaRes, 4];

            for (int z = 0; z < alphaRes; z++)
            {
                float nz = (float)z / (alphaRes - 1);
                for (int x = 0; x < alphaRes; x++)
                {
                    float nx = (float)x / (alphaRes - 1);
                    float heightNorm = _terrainData.GetInterpolatedHeight(nx, nz) / _maxTerrainHeight;
                    float steepness = _terrainData.GetSteepness(nx, nz);

                    float roadWeight = EvaluateRoadMask(nx, nz);
                    float cliffWeight = Mathf.InverseLerp(_maxWalkableSlopeDegrees * 0.72f, _maxWalkableSlopeDegrees * 1.15f, steepness);
                    float sandWeight = heightNorm <= _waterLevelNormalized + 0.045f ? 1f : 0f;

                    float grassWeight = Mathf.Max(0.01f, 1f - Mathf.Max(roadWeight, Mathf.Max(cliffWeight, sandWeight)));
                    if (cliffWeight > 0.5f)
                    {
                        roadWeight *= 0.2f;
                        sandWeight *= 0.2f;
                    }

                    float sum = grassWeight + roadWeight + cliffWeight + sandWeight;
                    splatmap[z, x, 0] = grassWeight / sum;
                    splatmap[z, x, 1] = roadWeight / sum;
                    splatmap[z, x, 2] = cliffWeight / sum;
                    splatmap[z, x, 3] = sandWeight / sum;
                }
            }

            _terrainData.SetAlphamaps(0, 0, splatmap);
        }

        private static float EvaluateRoadMask(float nx, float nz)
        {
            // South highway (z ~ 0.24), North highway (z ~ 0.76), and Central North-South avenue (x ~ 0.50).
            float southRoad = 1f - Mathf.Clamp01(Mathf.Abs(nz - 0.24f) / 0.032f);
            float northRoad = 1f - Mathf.Clamp01(Mathf.Abs(nz - 0.76f) / 0.032f);
            float centerAvenue = 1f - Mathf.Clamp01(Mathf.Abs(nx - 0.50f) / 0.032f);

            float inBoundsX = nx > 0.10f && nx < 0.90f ? 1f : 0f;
            float inBoundsZ = nz > 0.14f && nz < 0.86f ? 1f : 0f;

            float horizontalRoads = Mathf.Max(southRoad, northRoad) * inBoundsX;
            float verticalRoad = centerAvenue * inBoundsZ;
            return Mathf.Clamp01(Mathf.Max(horizontalRoads, verticalRoad));
        }

        private void CreateWaterSurface()
        {
            IGridMap grid = _crowdWorld.Grid;
            float worldWidth = grid.Width * grid.CellSize;
            float worldLength = grid.Height * grid.CellSize;

            GameObject waterPlane = GameObject.CreatePrimitive(PrimitiveType.Plane);
            waterPlane.name = "RiverWaterSurface";
            waterPlane.transform.SetParent(transform, false);
            waterPlane.transform.position = new Vector3(
                grid.Origin.x + worldWidth * 0.5f,
                _waterWorldY,
                grid.Origin.z + worldLength * 0.5f);
            waterPlane.transform.localScale = new Vector3(worldWidth * 0.1f, 1f, worldLength * 0.1f);

            RemoveCollider(waterPlane);
            ApplyColor(waterPlane, _waterColor);
        }

        private void SyncTerrainWalkabilityAndCosts()
        {
            if (!(_crowdWorld.Grid is GridMap mutableGrid))
            {
                return;
            }

            float invWidth = 1f / mutableGrid.Width;
            float invHeight = 1f / mutableGrid.Height;

            for (int y = 0; y < mutableGrid.Height; y++)
            {
                float nz = (y + 0.5f) * invHeight;
                for (int x = 0; x < mutableGrid.Width; x++)
                {
                    float nx = (x + 0.5f) * invWidth;
                    float heightNorm = _terrainData.GetInterpolatedHeight(nx, nz) / _maxTerrainHeight;
                    float steepness = _terrainData.GetSteepness(nx, nz);

                    bool submerged = heightNorm < _waterLevelNormalized;
                    bool tooSteep = steepness > _maxWalkableSlopeDegrees;
                    bool blocked = submerged || tooSteep;

                    mutableGrid.SetTerrainBlocked(x, y, blocked);
                    if (!blocked)
                    {
                        float roadWeight = EvaluateRoadMask(nx, nz);
                        byte cost = roadWeight > 0.45f ? (byte)1 : (byte)4;
                        mutableGrid.SetCost(x, y, cost);
                    }
                }
            }
        }

        private void PlaceLandmarksAndObstacles()
        {
            IGridMap grid = _crowdWorld.Grid;
            int w = grid.Width;
            int h = grid.Height;

            // Place fortified structures on accessible flat zones aligned to grid coordinates.
            TryPlaceBuilding(new GridCoord(Mathf.RoundToInt(w * 0.62f), Mathf.RoundToInt(h * 0.68f)), 4, 4);
            TryPlaceBuilding(new GridCoord(Mathf.RoundToInt(w * 0.62f), Mathf.RoundToInt(h * 0.18f)), 4, 4);
            TryPlaceBuilding(new GridCoord(Mathf.RoundToInt(w * 0.22f), Mathf.RoundToInt(h * 0.68f)), 4, 4);
        }

        private void TryPlaceBuilding(GridCoord minCell, int sizeX, int sizeY)
        {
            IGridMap grid = _crowdWorld.Grid;
            if (minCell.X < 0 || minCell.Y < 0 || minCell.X + sizeX > grid.Width || minCell.Y + sizeY > grid.Height)
            {
                return;
            }

            for (int y = minCell.Y; y < minCell.Y + sizeY; y++)
            {
                for (int x = minCell.X; x < minCell.X + sizeX; x++)
                {
                    if (!grid.IsWalkable(x, y))
                    {
                        return;
                    }
                }
            }

            ToggleBuilding4x4(minCell);
        }

        private void SpawnHero()
        {
            IGridMap grid = _crowdWorld.Grid;
            GridCoord heroCell = FindNearestWalkableAnchor(new GridCoord(Mathf.RoundToInt(grid.Width * 0.82f), Mathf.RoundToInt(grid.Height * 0.72f)), 2);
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
            GridCoord spawnAnchorCell = FindNearestWalkableAnchor(new GridCoord(Mathf.RoundToInt(grid.Width * 0.14f), Mathf.RoundToInt(grid.Height * 0.30f)), 2);
            Vector3 anchor = ClearanceMap.AnchorToWorldCenter(grid, spawnAnchorCell, 2);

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
            for (int radius = 0; radius < 12; radius++)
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
                ToggleBuilding4x4(_crowdWorld.Grid.WorldToGrid(buildPoint));
            }
        }

        private void ResetSimulation()
        {
            IGridMap grid = _crowdWorld.Grid;
            GridCoord heroCell = FindNearestWalkableAnchor(new GridCoord(Mathf.RoundToInt(grid.Width * 0.82f), Mathf.RoundToInt(grid.Height * 0.72f)), 2);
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

        private void ToggleBuilding4x4(GridCoord minCell)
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

            GameObject root = new GameObject($"TerrainBuilding_{minCell.X}_{minCell.Y}");
            root.transform.SetParent(transform, false);
            root.transform.position = new Vector3(centerX, groundY, centerZ);

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, height * 0.35f, 0f);
            body.transform.localScale = new Vector3(sizeWorld * 0.94f, height * 0.9f, sizeWorld * 0.94f);
            RemoveCollider(body);
            ApplyColor(body, _buildingColor);

            GameObject roof = GameObject.CreatePrimitive(PrimitiveType.Cube);
            roof.transform.SetParent(root.transform, false);
            roof.transform.localPosition = new Vector3(0f, height * 0.88f, 0f);
            roof.transform.localScale = new Vector3(sizeWorld * 0.78f, height * 0.25f, sizeWorld * 0.78f);
            RemoveCollider(roof);
            ApplyColor(roof, _roofColor);

            _dynamicBuildings.Add(minCell, root);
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
            if (_terrain == null)
            {
                return _crowdWorld.Grid.Origin.y;
            }

            return _terrain.SampleHeight(new Vector3(worldX, 0f, worldZ)) + _terrain.transform.position.y;
        }

        private bool TryRaycastTerrain(out Vector3 hitPoint)
        {
            Ray ray = _mainCamera.ScreenPointToRay(GetPointerPosition());
            if (_terrain != null && _terrain.TryGetComponent(out TerrainCollider terrainCollider))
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

        private static TerrainLayer CreateSolidColorLayer(string layerName, Color color, float tileSize)
        {
            Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                name = $"{layerName}_Tex",
                wrapMode = TextureWrapMode.Repeat
            };

            Color[] pixels = { color, color, color, color };
            tex.SetPixels(pixels);
            tex.Apply();

            return new TerrainLayer
            {
                name = layerName,
                diffuseTexture = tex,
                tileSize = new Vector2(tileSize, tileSize)
            };
        }

        private static float SmoothRadialMask(float nx, float nz, float cx, float cz, float innerRadius, float outerRadius)
        {
            float dist = Mathf.Sqrt((nx - cx) * (nx - cx) + (nz - cz) * (nz - cz));
            return 1f - Mathf.SmoothStep(innerRadius, outerRadius, dist);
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