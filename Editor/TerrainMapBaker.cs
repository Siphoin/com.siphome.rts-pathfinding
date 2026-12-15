using System;
using Siphome.RtsPathfinding.Components;
using Siphome.RtsPathfinding.Grid;
using UnityEngine;

namespace Siphome.RtsPathfinding.Editor
{
    /// <summary>
    /// Configuration options controlling how a Unity <see cref="Terrain"/>, <see cref="RtsStaticObstacleComponent"/>s,
    /// and static scene colliders are baked into a <see cref="GridMap"/>.
    /// </summary>
    [Serializable]
    public sealed class TerrainBakeSettings
    {
        /// <summary>
        /// World-space side length of each grid cell.
        /// </summary>
        public float CellSize = 0.5f;

        /// <summary>
        /// Maximum terrain slope angle (in degrees) considered walkable.
        /// </summary>
        public float MaxWalkableSlopeAngle = 32f;

        /// <summary>
        /// Slope angle (in degrees) above which traversal cost increases to discourage hill climbing.
        /// </summary>
        public float SteepSlopeCostAngle = 18f;

        /// <summary>
        /// Maximum vertical height delta allowed between two adjacent cardinal cells without blocking as a cliff.
        /// </summary>
        public float MaxCardinalStepHeight = 0.65f;

        /// <summary>
        /// Minimum walkable world Y height when <see cref="UseMinHeightCutoff"/> is enabled.
        /// </summary>
        public float MinWalkableHeight = 0f;

        /// <summary>
        /// Whether to block cells below <see cref="MinWalkableHeight"/>.
        /// </summary>
        public bool UseMinHeightCutoff;

        /// <summary>
        /// Base collision radius applied around each <see cref="TerrainData.treeInstances"/> tree trunk.
        /// </summary>
        public float TreeBlockRadius = 0.55f;

        /// <summary>
        /// Layer mask queried for static collider props. Buildings, units, and TerrainCollider are ignored.
        /// </summary>
        public LayerMask ObstacleLayerMask = ~0;

        /// <summary>
        /// Vertical clearance box height used when checking static colliders above the terrain surface.
        /// </summary>
        public float ObstacleCheckHeight = 3f;
    }

    /// <summary>
    /// Static editor utility that samples Unity <see cref="Terrain"/> heights, slopes, trees,
    /// <see cref="RtsStaticObstacleComponent"/> footprints, and static colliders into a baked <see cref="GridMap"/>.
    /// </summary>
    public static class TerrainMapBaker
    {
        private static readonly Collider[] ColliderBuffer = new Collider[8];

        /// <summary>
        /// Bakes a <see cref="GridMap"/> covering the full world bounds of <paramref name="terrain"/>.
        /// </summary>
        /// <param name="terrain">Source Unity Terrain.</param>
        /// <param name="settings">Bake settings.</param>
        /// <returns>Baked <see cref="GridMap"/> containing flags, costs, and terrain heights.</returns>
        public static GridMap BakeFromTerrain(Terrain terrain, TerrainBakeSettings settings)
        {
            if (terrain == null || terrain.terrainData == null)
            {
                throw new ArgumentNullException(nameof(terrain));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            Physics.SyncTransforms();

            TerrainData data = terrain.terrainData;
            Vector3 terrainPos = terrain.transform.position;
            float cellSize = Mathf.Max(0.25f, settings.CellSize);

            int width = Mathf.Max(4, Mathf.RoundToInt(data.size.x / cellSize));
            int height = Mathf.Max(4, Mathf.RoundToInt(data.size.z / cellSize));

            GridMap grid = new GridMap(width, height, cellSize, terrainPos);
            float[] heights = new float[grid.CellCount];
            CellFlags[] flags = new CellFlags[grid.CellCount];
            byte[] costs = new byte[grid.CellCount];

            float invSizeX = 1f / data.size.x;
            float invSizeZ = 1f / data.size.z;
            Vector3 boxHalfExtents = new Vector3(cellSize * 0.45f, settings.ObstacleCheckHeight * 0.5f, cellSize * 0.45f);

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int index = y * width + x;
                    Vector3 cellWorld = grid.GridToWorld(new GridCoord(x, y));
                    float surfaceY = terrain.SampleHeight(cellWorld);
                    heights[index] = surfaceY;

                    float u = Mathf.Clamp01((cellWorld.x - terrainPos.x) * invSizeX);
                    float v = Mathf.Clamp01((cellWorld.z - terrainPos.z) * invSizeZ);
                    Vector3 normal = data.GetInterpolatedNormal(u, v);
                    float slopeAngle = Vector3.Angle(normal, Vector3.up);

                    bool blocked = slopeAngle > settings.MaxWalkableSlopeAngle ||
                                   (settings.UseMinHeightCutoff && surfaceY < settings.MinWalkableHeight);

                    byte cost = 1;
                    if (!blocked && slopeAngle > settings.SteepSlopeCostAngle)
                    {
                        cost = 3;
                    }

                    if (!blocked && settings.ObstacleLayerMask.value != 0)
                    {
                        Vector3 checkCenter = new Vector3(cellWorld.x, surfaceY + settings.ObstacleCheckHeight * 0.5f + 0.05f, cellWorld.z);
                        int hitCount = Physics.OverlapBoxNonAlloc(
                            checkCenter,
                            boxHalfExtents,
                            ColliderBuffer,
                            Quaternion.identity,
                            settings.ObstacleLayerMask,
                            QueryTriggerInteraction.Ignore);

                        for (int h = 0; h < hitCount; h++)
                        {
                            Collider hitCol = ColliderBuffer[h];
                            if (hitCol is TerrainCollider ||
                                hitCol.GetComponentInParent<RtsBuildingComponent>() != null ||
                                hitCol.GetComponentInParent<RtsObstacleComponent>() != null ||
                                hitCol.GetComponentInParent<RtsAgentComponent>() != null ||
                                hitCol.GetComponentInParent<RtsStaticObstacleComponent>() != null)
                            {
                                continue;
                            }

                            blocked = true;
                            break;
                        }
                    }

                    flags[index] = blocked ? CellFlags.BlockedTerrain : CellFlags.None;
                    costs[index] = cost;
                }
            }

            MarkCliffSteps(width, height, heights, flags, settings.MaxCardinalStepHeight);
            MarkTerrainTrees(grid, terrain, settings.TreeBlockRadius, flags);
            MarkStaticObstacleComponents(grid, flags);

            grid.ApplyBakedData(flags, costs, heights);
            return grid;
        }

        private static void MarkStaticObstacleComponents(GridMap grid, CellFlags[] flags)
        {
            RtsStaticObstacleComponent[] obstacles = UnityEngine.Object.FindObjectsByType<RtsStaticObstacleComponent>(FindObjectsSortMode.None);
            for (int i = 0; i < obstacles.Length; i++)
            {
                RtsStaticObstacleComponent obs = obstacles[i];
                if (!obs.isActiveAndEnabled || !obs.BakeIntoMapAsset)
                {
                    continue;
                }

                GridCoord minCell = obs.ComputeMinCell(grid);
                int startX = Math.Max(0, minCell.X);
                int startY = Math.Max(0, minCell.Y);
                int maxX = Math.Min(grid.Width, minCell.X + obs.SizeX);
                int maxY = Math.Min(grid.Height, minCell.Y + obs.SizeY);

                for (int y = startY; y < maxY; y++)
                {
                    int rowOffset = y * grid.Width;
                    for (int x = startX; x < maxX; x++)
                    {
                        flags[rowOffset + x] |= CellFlags.BlockedTerrain;
                    }
                }
            }
        }

        private static void MarkCliffSteps(int width, int height, float[] heights, CellFlags[] flags, float maxStepHeight)
        {
            if (maxStepHeight <= 0f)
            {
                return;
            }

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int index = y * width + x;
                    if ((flags[index] & CellFlags.BlockedTerrain) != CellFlags.None)
                    {
                        continue;
                    }

                    float h = heights[index];
                    bool cliff =
                        (x + 1 < width && Mathf.Abs(h - heights[index + 1]) > maxStepHeight) ||
                        (x > 0 && Mathf.Abs(h - heights[index - 1]) > maxStepHeight) ||
                        (y + 1 < height && Mathf.Abs(h - heights[index + width]) > maxStepHeight) ||
                        (y > 0 && Mathf.Abs(h - heights[index - width]) > maxStepHeight);

                    if (cliff)
                    {
                        flags[index] |= CellFlags.BlockedTerrain;
                    }
                }
            }
        }

        private static void MarkTerrainTrees(GridMap grid, Terrain terrain, float baseRadius, CellFlags[] flags)
        {
            if (baseRadius <= 0f)
            {
                return;
            }

            TerrainData data = terrain.terrainData;
            TreeInstance[] trees = data.treeInstances;
            Vector3 terrainPos = terrain.transform.position;
            Vector3 terrainSize = data.size;

            for (int i = 0; i < trees.Length; i++)
            {
                TreeInstance tree = trees[i];
                Vector3 worldPos = new Vector3(
                    terrainPos.x + tree.position.x * terrainSize.x,
                    0f,
                    terrainPos.z + tree.position.z * terrainSize.z);

                float radius = baseRadius * Mathf.Max(0.5f, tree.widthScale);
                float radiusSq = radius * radius;
                GridCoord center = grid.WorldToGrid(worldPos);
                int span = Mathf.Max(1, Mathf.CeilToInt(radius / grid.CellSize));

                int minX = Mathf.Max(0, center.X - span);
                int maxX = Mathf.Min(grid.Width - 1, center.X + span);
                int minY = Mathf.Max(0, center.Y - span);
                int maxY = Mathf.Min(grid.Height - 1, center.Y + span);

                for (int y = minY; y <= maxY; y++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        Vector3 cellCenter = grid.GridToWorld(new GridCoord(x, y));
                        float dx = cellCenter.x - worldPos.x;
                        float dz = cellCenter.z - worldPos.z;
                        if (dx * dx + dz * dz <= radiusSq)
                        {
                            flags[y * grid.Width + x] |= CellFlags.BlockedTerrain;
                        }
                    }
                }
            }
        }
    }
}