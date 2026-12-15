using Siphome.RtsPathfinding.Components;
using Siphome.RtsPathfinding.Grid;
using UnityEditor;
using UnityEngine;

namespace Siphome.RtsPathfinding.Editor
{
    /// <summary>
    /// Custom Inspector for <see cref="RtsBuildingComponent"/> providing 1-click WC3 grid and terrain height snapping.
    /// </summary>
    [CustomEditor(typeof(RtsBuildingComponent))]
    public sealed class RtsBuildingComponentEditor : UnityEditor.Editor
    {
        /// <inheritdoc />
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            RtsBuildingComponent building = (RtsBuildingComponent)target;
            IGridMap grid = RtsCrowdWorld.Current != null
                ? RtsCrowdWorld.Current.Grid
                : RtsCrowdWorldGizmos.LastDrawnGrid;

            EditorGUILayout.Space(8f);
            using (new EditorGUI.DisabledScope(grid == null))
            {
                if (GUILayout.Button("Snap Building To Grid & Terrain", GUILayout.Height(28f)))
                {
                    Undo.RecordObject(building.transform, "Snap Building To Grid");
                    building.transform.position = building.ComputeSnappedWorldPosition(grid);
                    EditorUtility.SetDirty(building.transform);
                    SceneView.RepaintAll();
                }
            }

            if (grid != null && !Application.isPlaying)
            {
                GridCoord minCell = building.ComputeMinCell(grid);
                bool canPlace = true;
                for (int y = minCell.Y; y < minCell.Y + building.SizeY && canPlace; y++)
                {
                    for (int x = minCell.X; x < minCell.X + building.SizeX; x++)
                    {
                        if (!grid.IsWalkable(x, y))
                        {
                            canPlace = false;
                            break;
                        }
                    }
                }

                EditorGUILayout.HelpBox(
                    canPlace
                        ? $"Placement Valid at cell ({minCell.X}, {minCell.Y}) [{building.SizeX}x{building.SizeY}]."
                        : $"Placement BLOCKED at cell ({minCell.X}, {minCell.Y}) — overlaps cliff, water, or static obstacle.",
                    canPlace ? MessageType.Info : MessageType.Warning);
            }
        }
    }
}