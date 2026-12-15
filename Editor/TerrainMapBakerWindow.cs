using System.IO;
using Siphome.RtsPathfinding.Grid;
using UnityEditor;
using UnityEngine;

namespace Siphome.RtsPathfinding.Editor
{
    /// <summary>
    /// Editor window for baking a Unity <see cref="Terrain"/> and static obstacles into a <see cref="NavigationMapAsset"/>.
    /// </summary>
    public sealed class TerrainMapBakerWindow : EditorWindow
    {
        private Terrain _targetTerrain;
        private NavigationMapAsset _targetAsset;
        private readonly TerrainBakeSettings _settings = new TerrainBakeSettings();
        private string _assetSavePath = "Assets/BakedMaps/TerrainNavMap.asset";

        /// <summary>
        /// Opens the Terrain Map Baker editor window.
        /// </summary>
        [MenuItem("Tools/RTS Pathfinding/Terrain Map Baker")]
        public static void ShowWindow()
        {
            GetWindow<TerrainMapBakerWindow>("Terrain Map Baker");
        }

        private void OnEnable()
        {
            if (_targetTerrain == null)
            {
                _targetTerrain = Terrain.activeTerrain;
            }
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Source Scene", EditorStyles.boldLabel);
            _targetTerrain = (Terrain)EditorGUILayout.ObjectField("Terrain", _targetTerrain, typeof(Terrain), true);
            _targetAsset = (NavigationMapAsset)EditorGUILayout.ObjectField("Target Asset (Optional)", _targetAsset, typeof(NavigationMapAsset), false);

            if (_targetAsset == null)
            {
                _assetSavePath = EditorGUILayout.TextField("New Asset Path", _assetSavePath);
            }

            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField("Bake Parameters", EditorStyles.boldLabel);
            _settings.CellSize = EditorGUILayout.FloatField("Cell Size (m)", Mathf.Max(0.25f, _settings.CellSize));
            _settings.MaxWalkableSlopeAngle = EditorGUILayout.Slider("Max Slope Angle (deg)", _settings.MaxWalkableSlopeAngle, 5f, 75f);
            _settings.SteepSlopeCostAngle = EditorGUILayout.Slider("Steep Cost Angle (deg)", _settings.SteepSlopeCostAngle, 5f, _settings.MaxWalkableSlopeAngle);
            _settings.MaxCardinalStepHeight = EditorGUILayout.FloatField("Max Cliff Step Height", Mathf.Max(0.05f, _settings.MaxCardinalStepHeight));
            _settings.UseMinHeightCutoff = EditorGUILayout.Toggle("Block Below Height", _settings.UseMinHeightCutoff);
            if (_settings.UseMinHeightCutoff)
            {
                _settings.MinWalkableHeight = EditorGUILayout.FloatField("Min Walkable Height", _settings.MinWalkableHeight);
            }

            _settings.TreeBlockRadius = EditorGUILayout.FloatField("Terrain Tree Radius", Mathf.Max(0f, _settings.TreeBlockRadius));
            _settings.ObstacleCheckHeight = EditorGUILayout.FloatField("Collider Check Height", Mathf.Max(0.5f, _settings.ObstacleCheckHeight));

            EditorGUILayout.Space(12f);
            using (new EditorGUI.DisabledScope(_targetTerrain == null))
            {
                if (GUILayout.Button("Bake Terrain To Asset", GUILayout.Height(34f)))
                {
                    BakeAndSave();
                }
            }
        }

        private void BakeAndSave()
        {
            GridMap baked = TerrainMapBaker.BakeFromTerrain(_targetTerrain, _settings);

            NavigationMapAsset asset = _targetAsset;
            if (asset == null)
            {
                string directory = Path.GetDirectoryName(_assetSavePath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                asset = AssetDatabase.LoadAssetAtPath<NavigationMapAsset>(_assetSavePath);
                if (asset == null)
                {
                    asset = CreateInstance<NavigationMapAsset>();
                    AssetDatabase.CreateAsset(asset, _assetSavePath);
                }

                _targetAsset = asset;
            }

            asset.StoreBakedGrid(baked);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            RtsCrowdWorldGizmos.InvalidatePreview();
            SceneView.RepaintAll();

            EditorGUIUtility.PingObject(asset);
            Debug.Log($"[TerrainMapBaker] Baked {baked.Width}x{baked.Height} ({baked.CellCount} cells) to {AssetDatabase.GetAssetPath(asset)}.");
        }
    }
}