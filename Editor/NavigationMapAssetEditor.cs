using Siphome.RtsPathfinding.Grid;
using UnityEditor;
using UnityEngine;

namespace Siphome.RtsPathfinding.Editor
{
    /// <summary>
    /// Custom inspector and asset preview renderer displaying a top-down color minimap
    /// of walkable terrain, elevation, steep costs, obstacles, and 2x2 clearance for <see cref="NavigationMapAsset"/>.
    /// </summary>
    [CustomEditor(typeof(NavigationMapAsset))]
    public sealed class NavigationMapAssetEditor : UnityEditor.Editor
    {
        private Texture2D _previewTexture;
        private bool _showClearance2x2 = true;
        private int _cachedWidth;
        private int _cachedHeight;
        private int _cachedBlockedCount;
        private bool _cachedClearanceFlag;

        private void OnDisable()
        {
            DestroyPreviewTexture();
        }

        /// <inheritdoc />
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            NavigationMapAsset asset = (NavigationMapAsset)target;
            if (!asset.HasValidData)
            {
                EditorGUILayout.HelpBox("No baked binary map data stored yet. Bake from Terrain Map Baker.", MessageType.Info);
                return;
            }

            EditorGUILayout.Space(8f);
            EditorGUILayout.LabelField("Map Visualization", EditorStyles.boldLabel);

            bool nextClearance = EditorGUILayout.Toggle("Highlight 1x1-Only Gaps (Orange)", _showClearance2x2);
            if (nextClearance != _showClearance2x2)
            {
                _showClearance2x2 = nextClearance;
                RebuildPreviewTexture(asset);
            }

            EnsurePreviewUpToDate(asset);

            if (_previewTexture != null)
            {
                float aspect = (float)asset.Width / Mathf.Max(1, asset.Height);
                Rect rect = GUILayoutUtility.GetAspectRect(aspect, GUILayout.MaxHeight(320f));
                EditorGUI.DrawPreviewTexture(rect, _previewTexture, null, ScaleMode.ScaleToFit);
            }

            float blockedPercent = 100f * asset.BlockedCellCount / Mathf.Max(1, asset.Width * asset.Height);
            EditorGUILayout.HelpBox(
                $"Cells: {asset.Width}x{asset.Height} ({asset.Width * asset.Height}) | Blocked: {asset.BlockedCellCount} ({blockedPercent:F1}%)\n" +
                "Green/Gray = Walkable (brightness = elevation) | Yellow = Steep Slope Cost\n" +
                "Orange = Walkable 1x1 only (2x2 blocked) | Red = Blocked (Cliff/Water/Building)",
                MessageType.None);
        }

        /// <inheritdoc />
        public override bool HasPreviewGUI()
        {
            NavigationMapAsset asset = (NavigationMapAsset)target;
            return asset != null && asset.HasValidData;
        }

        /// <inheritdoc />
        public override void OnPreviewGUI(Rect r, GUIStyle background)
        {
            NavigationMapAsset asset = (NavigationMapAsset)target;
            if (!asset.HasValidData)
            {
                return;
            }

            EnsurePreviewUpToDate(asset);
            if (_previewTexture != null)
            {
                EditorGUI.DrawPreviewTexture(r, _previewTexture, null, ScaleMode.ScaleToFit);
            }
        }

        private void EnsurePreviewUpToDate(NavigationMapAsset asset)
        {
            if (_previewTexture != null &&
                _cachedWidth == asset.Width &&
                _cachedHeight == asset.Height &&
                _cachedBlockedCount == asset.BlockedCellCount &&
                _cachedClearanceFlag == _showClearance2x2)
            {
                return;
            }

            RebuildPreviewTexture(asset);
        }

        private void RebuildPreviewTexture(NavigationMapAsset asset)
        {
            DestroyPreviewTexture();

            GridMap grid = asset.CreateGridMap();
            int width = grid.Width;
            int height = grid.Height;

            ClearanceMap clearance = null;
            if (_showClearance2x2)
            {
                clearance = new ClearanceMap();
                clearance.EnsureUpToDate(grid);
            }

            ComputeHeightRange(grid, out float minH, out float maxH);
            float invHeightRange = maxH - minH > 0.01f ? 1f / (maxH - minH) : 0f;

            _previewTexture = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            Color32[] pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                int rowOffset = y * width;
                for (int x = 0; x < width; x++)
                {
                    int idx = rowOffset + x;
                    if (!grid.IsWalkableByIndex(idx))
                    {
                        pixels[idx] = new Color32(215, 48, 48, 255);
                        continue;
                    }

                    if (clearance != null && !clearance.IsTraversable(x, y, 2))
                    {
                        pixels[idx] = new Color32(232, 138, 42, 255);
                        continue;
                    }

                    byte cost = grid.GetCostByIndex(idx);
                    if (cost > 1)
                    {
                        pixels[idx] = new Color32(214, 186, 68, 255);
                        continue;
                    }

                    float normH = invHeightRange > 0f ? Mathf.Clamp01((grid.GetHeightByIndex(idx) - minH) * invHeightRange) : 0.45f;
                    byte r = (byte)Mathf.RoundToInt(Mathf.Lerp(45f, 128f, normH));
                    byte g = (byte)Mathf.RoundToInt(Mathf.Lerp(105f, 205f, normH));
                    byte b = (byte)Mathf.RoundToInt(Mathf.Lerp(52f, 120f, normH));
                    pixels[idx] = new Color32(r, g, b, 255);
                }
            }

            _previewTexture.SetPixels32(pixels);
            _previewTexture.Apply();

            _cachedWidth = width;
            _cachedHeight = height;
            _cachedBlockedCount = asset.BlockedCellCount;
            _cachedClearanceFlag = _showClearance2x2;
        }

        private static void ComputeHeightRange(IGridMap grid, out float minH, out float maxH)
        {
            if (!grid.HasHeightData)
            {
                minH = grid.Origin.y;
                maxH = grid.Origin.y;
                return;
            }

            minH = float.MaxValue;
            maxH = float.MinValue;
            int count = grid.CellCount;
            for (int i = 0; i < count; i++)
            {
                float h = grid.GetHeightByIndex(i);
                if (h < minH) minH = h;
                if (h > maxH) maxH = h;
            }
        }

        private void DestroyPreviewTexture()
        {
            if (_previewTexture != null)
            {
                DestroyImmediate(_previewTexture);
                _previewTexture = null;
            }
        }
    }
}