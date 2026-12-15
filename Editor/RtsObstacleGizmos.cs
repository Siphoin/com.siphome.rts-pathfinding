using Siphome.RtsPathfinding.Components;
using Siphome.RtsPathfinding.Grid;
using UnityEditor;
using UnityEngine;

namespace Siphome.RtsPathfinding.Editor
{
    /// <summary>
    /// Draws live grid-snapped footprint gizmos for <see cref="RtsObstacleComponent"/> in EditMode, PlayMode, and Prefab Mode.
    /// </summary>
    public static class RtsObstacleGizmos
    {
        private static readonly Color FootprintFillColor = new Color(0.95f, 0.45f, 0.12f, 0.50f);
        private static readonly Color FootprintWireColor = new Color(1f, 0.65f, 0.15f, 0.95f);

        /// <summary>
        /// Renders the snapped footprint cells occupied by an <see cref="RtsObstacleComponent"/>.
        /// </summary>
        /// <param name="obstacle">Obstacle component instance.</param>
        /// <param name="gizmoType">Active gizmo display flags.</param>
        [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected | GizmoType.Pickable)]
        public static void DrawObstacleGizmos(RtsObstacleComponent obstacle, GizmoType gizmoType)
        {
            IGridMap grid = RtsCrowdWorld.Current != null
                ? RtsCrowdWorld.Current.Grid
                : RtsCrowdWorldGizmos.LastDrawnGrid;

            if (grid == null)
            {
                // Fallback preview in Prefab Mode when no RtsCrowdWorld exists in the scene.
                const float fallbackCellSize = 0.5f;
                Vector3 fallbackSize = new Vector3(obstacle.SizeX * fallbackCellSize, 0.12f, obstacle.SizeY * fallbackCellSize);
                Gizmos.color = FootprintWireColor;
                Gizmos.DrawWireCube(obstacle.transform.position, fallbackSize);
                return;
            }

            GridCoord minCell = obstacle.ComputeMinCell(grid);
            float cellSize = grid.CellSize;
            Vector3 fillSize = new Vector3(cellSize * 0.90f, 0.14f, cellSize * 0.90f);

            bool unregisteredInPlay = Application.isPlaying && !obstacle.IsRegistered;
            Color fill = unregisteredInPlay ? new Color(1f, 0f, 1f, 0.55f) : FootprintFillColor;
            Color wire = unregisteredInPlay ? Color.magenta : FootprintWireColor;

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
                    float groundY = grid.SampleHeightWorld(cellWorld.x, cellWorld.z) + 0.11f;
                    Vector3 center = new Vector3(cellWorld.x, groundY, cellWorld.z);

                    Gizmos.color = FootprintFillColor;
                    Gizmos.DrawCube(center, fillSize);
                    Gizmos.color = FootprintWireColor;
                    Gizmos.DrawWireCube(center, fillSize);
                }
            }
        }
    }
}