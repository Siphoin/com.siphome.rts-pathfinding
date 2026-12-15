using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Siphome.RtsPathfinding.Editor
{
    /// <summary>
    /// Editor utility that generates a multi-elevation <see cref="Terrain"/> asset, water plane,
    /// and static collider buildings directly into the active scene for baking with <see cref="TerrainMapBaker"/>.
    /// </summary>
    public sealed class ComplexTerrainSceneBuilder : EditorWindow
    {
        private const string OutputFolder = "Assets/GeneratedTerrain";

        private int _seed = 1337;
        private float _worldWidth = 40f;
        private float _worldLength = 40f;
        private float _maxHeight = 14f;
        private float _waterLevelNormalized = 0.20f;
        private float _maxWalkableSlope = 32f;
        private int _heightmapResolution = 257;
        private int _alphamapResolution = 256;

        /// <summary>
        /// Opens the scene terrain builder window.
        /// </summary>
        [MenuItem("Tools/RTS Pathfinding/Build Complex Terrain Scene")]
        public static void ShowWindow()
        {
            GetWindow<ComplexTerrainSceneBuilder>("Terrain Scene Builder");
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("World & Terrain Dimensions", EditorStyles.boldLabel);
            _seed = EditorGUILayout.IntField("Seed", _seed);
            _worldWidth = EditorGUILayout.FloatField("World Width (m)", Mathf.Max(10f, _worldWidth));
            _worldLength = EditorGUILayout.FloatField("World Length (m)", Mathf.Max(10f, _worldLength));
            _maxHeight = EditorGUILayout.FloatField("Max Terrain Height (m)", Mathf.Max(2f, _maxHeight));
            _waterLevelNormalized = EditorGUILayout.Slider("Water Level (Normalized)", _waterLevelNormalized, 0f, 0.6f);
            _maxWalkableSlope = EditorGUILayout.Slider("Cliff Paint Angle (deg)", _maxWalkableSlope, 15f, 60f);

            EditorGUILayout.Space(10f);
            if (GUILayout.Button("Generate Terrain & Obstacles in Scene", GUILayout.Height(34f)))
            {
                BuildSceneObjects();
            }
        }

        private void BuildSceneObjects()
        {
            if (!Directory.Exists(OutputFolder))
            {
                Directory.CreateDirectory(OutputFolder);
            }

            GameObject existingRoot = GameObject.Find("GeneratedRtsEnvironment");
            if (existingRoot != null)
            {
                Undo.DestroyObjectImmediate(existingRoot);
            }

            GameObject root = new GameObject("GeneratedRtsEnvironment");
            Undo.RegisterCreatedObjectUndo(root, "Generate RTS Terrain Scene");

            int hmRes = Mathf.ClosestPowerOfTwo(_heightmapResolution - 1) + 1;
            int alphaRes = Mathf.ClosestPowerOfTwo(_alphamapResolution);

            TerrainData terrainData = CreateOrReplaceAsset(
                $"{OutputFolder}/RtsSandboxTerrainData.asset",
                () => new TerrainData());

            terrainData.heightmapResolution = hmRes;
            terrainData.alphamapResolution = alphaRes;
            terrainData.size = new Vector3(_worldWidth, _maxHeight, _worldLength);

            TerrainLayer[] layers =
            {
                CreateOrReplaceTerrainLayer("Grass", new Color(0.21f, 0.34f, 0.18f), 6f),
                CreateOrReplaceTerrainLayer("Road", new Color(0.45f, 0.40f, 0.33f), 4f),
                CreateOrReplaceTerrainLayer("Cliff", new Color(0.30f, 0.29f, 0.31f), 8f),
                CreateOrReplaceTerrainLayer("Sand", new Color(0.58f, 0.53f, 0.38f), 5f)
            };
            terrainData.terrainLayers = layers;

            float[,] heights = new float[hmRes, hmRes];
            float offsetX = (_seed * 17.31f) % 1000f;
            float offsetZ = (_seed * 29.17f) % 1000f;

            for (int z = 0; z < hmRes; z++)
            {
                float nz = (float)z / (hmRes - 1);
                for (int x = 0; x < hmRes; x++)
                {
                    float nx = (float)x / (hmRes - 1);
                    heights[z, x] = EvaluateNormalizedHeight(nx, nz, offsetX, offsetZ);
                }
            }

            terrainData.SetHeights(0, 0, heights);
            PaintSplatmap(terrainData, alphaRes);

            Vector3 origin = new Vector3(-_worldWidth * 0.5f, 0f, -_worldLength * 0.5f);
            GameObject terrainGo = Terrain.CreateTerrainGameObject(terrainData);
            terrainGo.name = "RtsTerrain";
            terrainGo.transform.SetParent(root.transform, false);
            terrainGo.transform.position = origin;

            Terrain terrain = terrainGo.GetComponent<Terrain>();
            terrain.drawInstanced = true;

            float waterWorldY = origin.y + _waterLevelNormalized * _maxHeight;
            CreateWaterPlane(root.transform, origin, waterWorldY);
            PlaceStaticBuildings(root.transform, terrain, origin);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Selection.activeGameObject = terrainGo;

            Debug.Log($"[ComplexTerrainSceneBuilder] Generated Terrain ({_worldWidth}x{_worldLength}m). Water Y = {waterWorldY:F2}m. Ready for TerrainMapBaker.");
        }

        private float EvaluateNormalizedHeight(float nx, float nz, float offsetX, float offsetZ)
        {
            float h = 0.34f;
            h += (Mathf.PerlinNoise(nx * 3.2f + offsetX, nz * 3.2f + offsetZ) - 0.5f) * 0.24f;
            h += (Mathf.PerlinNoise(nx * 7.5f + offsetX * 1.7f, nz * 7.5f + offsetZ * 1.7f) - 0.5f) * 0.08f;

            float edgeDist = Mathf.Min(Mathf.Min(nx, 1f - nx), Mathf.Min(nz, 1f - nz));
            if (edgeDist < 0.08f)
            {
                float rim = 1f - edgeDist / 0.08f;
                h += rim * rim * 0.55f;
            }

            h = Mathf.Lerp(h, 0.62f, SmoothRadialMask(nx, nz, 0.24f, 0.74f, 0.14f, 0.22f));
            h = Mathf.Lerp(h, 0.58f, SmoothRadialMask(nx, nz, 0.78f, 0.24f, 0.12f, 0.20f));

            float ridgeDistZ = Mathf.Abs(nz - 0.50f);
            if (ridgeDistZ < 0.09f)
            {
                float ridgeMask = 1f - ridgeDistZ / 0.09f;
                float westPass = SmoothRadialMask(nx, nz, 0.18f, 0.50f, 0.05f, 0.11f);
                float centerPass = SmoothRadialMask(nx, nz, 0.50f, 0.50f, 0.04f, 0.09f);
                float eastPass = SmoothRadialMask(nx, nz, 0.82f, 0.50f, 0.05f, 0.11f);
                float passCut = Mathf.Max(westPass, Mathf.Max(centerPass, eastPass));
                h += 0.76f * ridgeMask * (1f - passCut);
            }

            float riverCenterX = 0.36f + 0.14f * Mathf.Sin(nz * Mathf.PI * 2.2f);
            float riverDist = Mathf.Abs(nx - riverCenterX);
            if (riverDist < 0.055f)
            {
                float riverMask = 1f - riverDist / 0.055f;
                float southBridge = SmoothRadialMask(nx, nz, riverCenterX, 0.24f, 0.03f, 0.065f);
                float northBridge = SmoothRadialMask(nx, nz, riverCenterX, 0.76f, 0.03f, 0.065f);
                float bridgeMask = Mathf.Max(southBridge, northBridge);
                h = Mathf.Lerp(h, Mathf.Lerp(0.08f, 0.33f, bridgeMask), riverMask * riverMask);
            }

            h = Mathf.Lerp(h, 0.34f, SmoothRadialMask(nx, nz, 0.14f, 0.30f, 0.07f, 0.13f));
            h = Mathf.Lerp(h, 0.36f, SmoothRadialMask(nx, nz, 0.84f, 0.72f, 0.08f, 0.14f));

            return Mathf.Clamp01(h);
        }

        private void PaintSplatmap(TerrainData terrainData, int alphaRes)
        {
            float[,,] splatmap = new float[alphaRes, alphaRes, 4];

            for (int z = 0; z < alphaRes; z++)
            {
                float nz = (float)z / (alphaRes - 1);
                for (int x = 0; x < alphaRes; x++)
                {
                    float nx = (float)x / (alphaRes - 1);
                    float heightNorm = terrainData.GetInterpolatedHeight(nx, nz) / _maxHeight;
                    float steepness = terrainData.GetSteepness(nx, nz);

                    float roadWeight = EvaluateRoadMask(nx, nz);
                    float cliffWeight = Mathf.InverseLerp(_maxWalkableSlope * 0.75f, _maxWalkableSlope * 1.15f, steepness);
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

            terrainData.SetAlphamaps(0, 0, splatmap);
        }

        private static float EvaluateRoadMask(float nx, float nz)
        {
            float southRoad = 1f - Mathf.Clamp01(Mathf.Abs(nz - 0.24f) / 0.032f);
            float northRoad = 1f - Mathf.Clamp01(Mathf.Abs(nz - 0.76f) / 0.032f);
            float centerAvenue = 1f - Mathf.Clamp01(Mathf.Abs(nx - 0.50f) / 0.032f);

            float horizontalRoads = (nx > 0.10f && nx < 0.90f) ? Mathf.Max(southRoad, northRoad) : 0f;
            float verticalRoad = (nz > 0.14f && nz < 0.86f) ? centerAvenue : 0f;
            return Mathf.Clamp01(Mathf.Max(horizontalRoads, verticalRoad));
        }

        private void CreateWaterPlane(Transform parent, Vector3 origin, float waterWorldY)
        {
            GameObject water = GameObject.CreatePrimitive(PrimitiveType.Plane);
            water.name = "WaterSurface";
            water.transform.SetParent(parent, false);
            water.transform.position = new Vector3(origin.x + _worldWidth * 0.5f, waterWorldY, origin.z + _worldLength * 0.5f);
            water.transform.localScale = new Vector3(_worldWidth * 0.1f, 1f, _worldLength * 0.1f);

            DestroyImmediate(water.GetComponent<Collider>());

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material waterMat = CreateOrReplaceAsset($"{OutputFolder}/WaterMaterial.mat", () => new Material(litShader)
            {
                color = new Color(0.12f, 0.38f, 0.58f, 1f)
            });
            water.GetComponent<MeshRenderer>().sharedMaterial = waterMat;
        }

        private void PlaceStaticBuildings(Transform parent, Terrain terrain, Vector3 origin)
        {
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material wallMat = CreateOrReplaceAsset($"{OutputFolder}/BuildingMaterial.mat", () => new Material(litShader)
            {
                color = new Color(0.55f, 0.46f, 0.38f, 1f)
            });

            Vector2[] normalizedLocations =
            {
                new Vector2(0.62f, 0.68f),
                new Vector2(0.62f, 0.18f),
                new Vector2(0.22f, 0.68f),
                new Vector2(0.76f, 0.56f)
            };

            for (int i = 0; i < normalizedLocations.Length; i++)
            {
                Vector2 norm = normalizedLocations[i];
                float worldX = origin.x + norm.x * _worldWidth;
                float worldZ = origin.z + norm.y * _worldLength;
                float groundY = terrain.SampleHeight(new Vector3(worldX, 0f, worldZ)) + origin.y;

                GameObject building = GameObject.CreatePrimitive(PrimitiveType.Cube);
                building.name = $"StaticFortress_{i}";
                building.isStatic = true;
                building.transform.SetParent(parent, false);
                building.transform.position = new Vector3(worldX, groundY + 1.25f, worldZ);
                building.transform.localScale = new Vector3(2.4f, 2.5f, 2.4f);
                building.GetComponent<MeshRenderer>().sharedMaterial = wallMat;
            }
        }

        private static TerrainLayer CreateOrReplaceTerrainLayer(string layerName, Color color, float tileSize)
        {
            string texPath = $"{OutputFolder}/{layerName}_Tex.asset";
            string layerPath = $"{OutputFolder}/{layerName}_Layer.terrainlayer";

            Texture2D tex = CreateOrReplaceAsset(texPath, () =>
            {
                Texture2D t = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat };
                t.SetPixels(new[] { color, color, color, color });
                t.Apply();
                return t;
            });

            TerrainLayer layer = CreateOrReplaceAsset(layerPath, () => new TerrainLayer());
            layer.diffuseTexture = tex;
            layer.tileSize = new Vector2(tileSize, tileSize);
            EditorUtility.SetDirty(layer);
            return layer;
        }

        private static T CreateOrReplaceAsset<T>(string path, Func<T> factory) where T : UnityEngine.Object
        {
            if (AssetDatabase.LoadAssetAtPath<T>(path) != null)
            {
                AssetDatabase.DeleteAsset(path);
            }

            T created = factory();
            AssetDatabase.CreateAsset(created, path);
            return created;
        }

        private static float SmoothRadialMask(float nx, float nz, float cx, float cz, float innerRadius, float outerRadius)
        {
            float dist = Mathf.Sqrt((nx - cx) * (nx - cx) + (nz - cz) * (nz - cz));
            return 1f - Mathf.SmoothStep(innerRadius, outerRadius, dist);
        }
    }
}