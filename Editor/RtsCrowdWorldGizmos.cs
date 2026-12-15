using Siphome.RtsPathfinding.Avoidance;
using Siphome.RtsPathfinding.Grid;
using Siphome.RtsPathfinding.Pathfinding;
using UnityEditor;
using UnityEngine;

namespace Siphome.RtsPathfinding.Editor
{
    /// <summary>
    /// Scene view gizmo renderer for <see cref="RtsCrowdWorld"/> showing terrain-draped grid occupancy,
    /// flow directions, and agent radii in both EditMode and PlayMode.
    /// </summary>
    public static class RtsCrowdWorldGizmos
    {
        private const int CircleSegments = 12;
        private static readonly Vector2[] UnitCircle = CreateUnitCircle();

        private static readonly Color GridLineColor = new Color(1f, 1f, 1f, 0.18f);
        private static readonly Color BlockedCellColor = new Color(0.95f, 0.22f, 0.22f, 0.50f);
        private static readonly Color SteepCellColor = new Color(0.95f, 0.78f, 0.20f, 0.28f);
        private static readonly Color FlowArrowColor = new Color(0.2f, 0.85f, 1f, 0.75f);
        private static readonly Color TargetCellColor = new Color(0.2f, 1f, 0.35f, 0.9f);
        private static readonly Color AgentCircleColor = new Color(1f, 0.85f, 0.2f, 0.9f);
        private static readonly Color AgentVelocityColor = new Color(0.3f, 1f, 0.4f, 0.9f);

        private static NavigationMapAsset _cachedPreviewAsset;
        private static GridMap _cachedPreviewGrid;
        private static int _cachedPreviewBlockedCount = -1;

        internal static IGridMap LastDrawnGrid { get; private set; }

        /// <summary>
        /// Clears the cached EditMode preview grid so Scene View updates immediately after re-baking.
        /// </summary>
        public static void InvalidatePreview()
        {
            _cachedPreviewAsset = null;
            _cachedPreviewGrid = null;
            _cachedPreviewBlockedCount = -1;
        }

        /// <summary>
        /// Draws navigation grid, flow field vectors, and crowd agent radii draped over terrain heights.
        /// </summary>
        /// <param name="world">Target <see cref="RtsCrowdWorld"/> instance.</param>
        /// <param name="gizmoType">Active gizmo display flags.</param>
        [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected | GizmoType.Pickable)]
        public static void DrawGizmos(RtsCrowdWorld world, GizmoType gizmoType)
        {
            IGridMap grid = world.Grid;
            LastDrawnGrid = grid;
            if (grid == null && !Application.isPlaying)
            {
                grid = GetOrCreateEditorPreview(world.BakedMap);
            }

            if (grid == null)
            {
                return;
            }

            DrawGridDraped(grid);

            if (Application.isPlaying)
            {
                if (world.HasActiveTarget)
                {
                    DrawFlowField(grid, world.CurrentFlowField, world.CurrentTarget, world.UnitFootprintSize);
                }

                if (world.Simulator != null)
                {
                    DrawAgents(grid, world.Simulator);
                }
            }
        }

        private static IGridMap GetOrCreateEditorPreview(NavigationMapAsset asset)
        {
            if (asset == null || !asset.HasValidData)
            {
                return null;
            }

            if (_cachedPreviewGrid == null ||
                _cachedPreviewAsset != asset ||
                _cachedPreviewBlockedCount != asset.BlockedCellCount)
            {
                _cachedPreviewAsset = asset;
                _cachedPreviewGrid = asset.CreateGridMap();
                _cachedPreviewBlockedCount = asset.BlockedCellCount;
            }

            return _cachedPreviewGrid;
        }

        private static void DrawGridDraped(IGridMap grid)
        {
            Vector3 origin = grid.Origin;
            float cellSize = grid.CellSize;
            int lineStride = grid.CellCount > 2500 ? 4 : 1;

            Gizmos.color = GridLineColor;
            for (int x = 0; x <= grid.Width; x += lineStride)
            {
                float wx = origin.x + x * cellSize;
                for (int y = 0; y < grid.Height; y += lineStride)
                {
                    int nextY = Mathf.Min(grid.Height, y + lineStride);
                    float z0 = origin.z + y * cellSize;
                    float z1 = origin.z + nextY * cellSize;
                    float h0 = grid.SampleHeightWorld(wx, z0) + 0.06f;
                    float h1 = grid.SampleHeightWorld(wx, z1) + 0.06f;
                    Gizmos.DrawLine(new Vector3(wx, h0, z0), new Vector3(wx, h1, z1));
                }
            }

            for (int y = 0; y <= grid.Height; y += lineStride)
            {
                float wz = origin.z + y * cellSize;
                for (int x = 0; x < grid.Width; x += lineStride)
                {
                    int nextX = Mathf.Min(grid.Width, x + lineStride);
                    float x0 = origin.x + x * cellSize;
                    float x1 = origin.x + nextX * cellSize;
                    float h0 = grid.SampleHeightWorld(x0, wz) + 0.06f;
                    float h1 = grid.SampleHeightWorld(x1, wz) + 0.06f;
                    Gizmos.DrawLine(new Vector3(x0, h0, wz), new Vector3(x1, h1, wz));
                }
            }

            Vector3 blockedSize = new Vector3(cellSize * 0.92f, 0.14f, cellSize * 0.92f);
            Vector3 steepSize = new Vector3(cellSize * 0.85f, 0.05f, cellSize * 0.85f);

            for (int y = 0; y < grid.Height; y++)
            {
                int rowOffset = y * grid.Width;
                for (int x = 0; x < grid.Width; x++)
                {
                    int index = rowOffset + x;
                    if (!grid.IsWalkableByIndex(index))
                    {
                        Gizmos.color = BlockedCellColor;
                        float h = grid.GetHeightByIndex(index);
                        Vector3 center = grid.GridToWorld(new GridCoord(x, y), h + 0.09f);
                        Gizmos.DrawCube(center, blockedSize);
                    }
                    else if (grid.GetCostByIndex(index) > 1)
                    {
                        Gizmos.color = SteepCellColor;
                        float h = grid.GetHeightByIndex(index);
                        Vector3 center = grid.GridToWorld(new GridCoord(x, y), h + 0.04f);
                        Gizmos.DrawCube(center, steepSize);
                    }
                }
            }
        }

        private static void DrawFlowField(IGridMap grid, FlowField flowField, GridCoord target, int footprintSize)
        {
            Vector3 targetCenter = footprintSize <= 1
                ? grid.GridToWorld(target)
                : ClearanceMap.AnchorToWorldCenter(grid, target, footprintSize);

            targetCenter.y = grid.SampleHeightWorld(targetCenter.x, targetCenter.z) + 0.15f;
            Gizmos.color = TargetCellColor;
            Gizmos.DrawWireCube(targetCenter, new Vector3(grid.CellSize * footprintSize * 0.95f, 0.2f, grid.CellSize * footprintSize * 0.95f));

            int arrowStride = grid.CellCount > 2500 ? 2 : 1;
            float arrowLength = grid.CellSize * 0.45f * arrowStride;

            Gizmos.color = FlowArrowColor;
            for (int y = 0; y < grid.Height; y += arrowStride)
            {
                for (int x = 0; x < grid.Width; x += arrowStride)
                {
                    Vector2 dir = flowField.GetDirection(x, y);
                    if (dir.sqrMagnitude < 0.01f)
                    {
                        continue;
                    }

                    Vector3 cellCenter = footprintSize <= 1
                        ? grid.GridToWorld(new GridCoord(x, y))
                        : ClearanceMap.AnchorToWorldCenter(grid, new GridCoord(x, y), footprintSize);

                    cellCenter.y = grid.SampleHeightWorld(cellCenter.x, cellCenter.z) + 0.12f;
                    Vector3 tip = cellCenter + new Vector3(dir.x, 0f, dir.y) * arrowLength;
                    tip.y = grid.SampleHeightWorld(tip.x, tip.z) + 0.12f;
                    Gizmos.DrawLine(cellCenter, tip);
                }
            }
        }

        private static void DrawAgents(IGridMap grid, CrowdSimulator simulator)
        {
            int count = simulator.ActiveCount;
            for (int i = 0; i < count; i++)
            {
                CrowdAgent agent = simulator.GetAgentAtDenseIndex(i);
                float groundY = grid.SampleHeightWorld(agent.Position.x, agent.Position.y) + 0.14f;
                Vector3 center = new Vector3(agent.Position.x, groundY, agent.Position.y);

                Gizmos.color = AgentCircleColor;
                for (int s = 0; s < CircleSegments; s++)
                {
                    int next = (s + 1) % CircleSegments;
                    Vector3 p0 = center + new Vector3(UnitCircle[s].x, 0f, UnitCircle[s].y) * agent.Radius;
                    Vector3 p1 = center + new Vector3(UnitCircle[next].x, 0f, UnitCircle[next].y) * agent.Radius;
                    Gizmos.DrawLine(p0, p1);
                }

                if (agent.Velocity.sqrMagnitude > 0.01f)
                {
                    Gizmos.color = AgentVelocityColor;
                    Gizmos.DrawLine(center, center + new Vector3(agent.Velocity.x, 0f, agent.Velocity.y) * 0.25f);
                }
            }
        }

        private static Vector2[] CreateUnitCircle()
        {
            Vector2[] points = new Vector2[CircleSegments];
            float step = Mathf.PI * 2f / CircleSegments;
            for (int i = 0; i < CircleSegments; i++)
            {
                float angle = i * step;
                points[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            }

            return points;
        }
    }
}