using Siphome.RtsPathfinding.Components;
using Siphome.RtsPathfinding.Grid;
using UnityEditor;
using UnityEngine;

namespace Siphome.RtsPathfinding.Editor
{
    /// <summary>
    /// Draws distinct designer-friendly gizmos for interactive <see cref="RtsBuildingComponent"/>s
    /// (green valid / red invalid placement cells + cyan attack perimeter) and <see cref="RtsStaticObstacleComponent"/>s.
    /// </summary>
    public static class RtsPlacementGizmos
    {
        private static readonly Color BuildingValidFill = new Color(0.18f, 0.85f, 0.35f, 0.42f);
        private static readonly Color BuildingValidWire = new Color(0.25f, 1f, 0.45f, 0.95f);
        private static readonly Color BuildingInvalidFill = new Color(0.95f, 0.15f, 0.15f, 0.62f);
        private static readonly Color BuildingInvalidWire = new Color(1f, 0.25f, 0.25f, 1f);
        private static readonly Color BuildingPlayFill = new Color(0.15f, 0.65f, 0.95f, 0.45f);
        private static readonly Color BuildingPlayWire = new Color(0.30f, 0.85f, 1f, 0.95f);
        private static readonly Color AttackPerimeterColor = new Color(0.20f, 0.92f, 1f, 0.85f);

        private static readonly Color StaticFillColor = new Color(0.75f, 0.14f, 0.14f, 0.50f);
        private static readonly Color StaticWireColor = new Color(0.95f, 0.28f, 0.28f, 0.95f);

        /// <summary>
        /// Renders placement validation cells and attack perimeter for an <see cref="RtsBuildingComponent"/>.
        /// </summary>
        /// <param name="building">Target building component.</param>
        /// <param name="gizmoType">Active gizmo display flags.</param>
        [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected | GizmoType.Pickable)]
        public static void DrawBuildingGizmos(RtsBuildingComponent building, GizmoType gizmoType)
        {
            IGridMap grid = RtsCrowdWorld.Current != null
                ? RtsCrowdWorld.Current.Grid
                : RtsCrowdWorldGizmos.LastDrawnGrid;

            if (grid == null)
            {
                const float fallbackCell = 0.5f;
                Gizmos.color = BuildingValidWire;
                Gizmos.DrawWireCube(building.transform.position, new Vector3(building.SizeX * fallbackCell, 0.12f, building.SizeY * fallbackCell));
                return;
            }

            GridCoord minCell = building.ComputeMinCell(grid);
            float cellSize = grid.CellSize;
            Vector3 fillSize = new Vector3(cellSize * 0.90f, 0.14f, cellSize * 0.90f);
            bool isPlaying = Application.isPlaying;

            for (int oy = 0; oy < building.SizeY; oy++)
            {
                int cy = minCell.Y + oy;
                for (int ox = 0; ox < building.SizeX; ox++)
                {
                    int cx = minCell.X + ox;
                    bool inBounds = grid.InBounds(cx, cy);
                    Vector3 cellWorld = grid.GridToWorld(new GridCoord(cx, cy));
                    float groundY = grid.SampleHeightWorld(cellWorld.x, cellWorld.z) + 0.12f;
                    Vector3 center = new Vector3(cellWorld.x, groundY, cellWorld.z);

                    if (isPlaying)
                    {
                        Gizmos.color = building.IsRegistered ? BuildingPlayFill : Color.magenta;
                        Gizmos.DrawCube(center, fillSize);
                        Gizmos.color = building.IsRegistered ? BuildingPlayWire : Color.magenta;
                        Gizmos.DrawWireCube(center, fillSize);
                    }
                    else
                    {
                        bool validCell = inBounds && grid.IsWalkable(cx, cy);
                        Gizmos.color = validCell ? BuildingValidFill : BuildingInvalidFill;
                        Gizmos.DrawCube(center, fillSize);
                        Gizmos.color = validCell ? BuildingValidWire : BuildingInvalidWire;
                        Gizmos.DrawWireCube(center, fillSize);
                    }
                }
            }

            if ((gizmoType & GizmoType.Selected) != 0 && building.IsTargetable)
            {
                float w = (building.SizeX + 0.6f) * cellSize;
                float d = (building.SizeY + 0.6f) * cellSize;
                float cxWorld = grid.Origin.x + (minCell.X + building.SizeX * 0.5f) * cellSize;
                float czWorld = grid.Origin.z + (minCell.Y + building.SizeY * 0.5f) * cellSize;
                float yWorld = grid.SampleHeightWorld(cxWorld, czWorld) + 0.22f;

                Gizmos.color = AttackPerimeterColor;
                Gizmos.DrawWireCube(new Vector3(cxWorld, yWorld, czWorld), new Vector3(w, 0.05f, d));
            }
        }

        /// <summary>
        /// Renders static baked footprint cells for an <see cref="RtsStaticObstacleComponent"/>.
        /// </summary>
        /// <param name="obstacle">Target static obstacle component.</param>
        /// <param name="gizmoType">Active gizmo display flags.</param>
        [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected | GizmoType.Pickable)]
        public static void DrawStaticObstacleGizmos(RtsStaticObstacleComponent obstacle, GizmoType gizmoType)
        {
            IGridMap grid = RtsCrowdWorld.Current != null
                ? RtsCrowdWorld.Current.Grid
                : RtsCrowdWorldGizmos.LastDrawnGrid;

            if (grid == null)
            {
                const float fallbackCell = 0.5f;
                Gizmos.color = StaticWireColor;
                Gizmos.DrawWireCube(obstacle.transform.position, new Vector3(obstacle.SizeX * fallbackCell, 0.12f, obstacle.SizeY * fallbackCell));
                return;
            }

            GridCoord minCell = obstacle.ComputeMinCell(grid);
            float cellSize = grid.CellSize;
            Vector3 fillSize = new Vector3(cellSize * 0.90f, 0.12f, cellSize * 0.90f);

            for (int oy = 0; oy < obstacle.SizeY; oy++)
            {
                int cy = minCell.Y + oy;
                for (int ox = 0; ox < obstacle.SizeX; ox++)
                {
                    int cx = minCell.X + ox;
                    if (!grid.InBounds(cx, cy))
                    {
                        continue;
                    }

                    Vector3 cellWorld = grid.GridToWorld(new GridCoord(cx, cy));
                    float groundY = grid.SampleHeightWorld(cellWorld.x, cellWorld.z) + 0.10f;
                    Vector3 center = new Vector3(cellWorld.x, groundY, cellWorld.z);

                    Gizmos.color = StaticFillColor;
                    Gizmos.DrawCube(center, fillSize);
                    Gizmos.color = StaticWireColor;
                    Gizmos.DrawWireCube(center, fillSize);
                }
            }
        }
    }
}