using System.IO;
using Siphome.RtsPathfinding.Components;
using UnityEditor;
using UnityEngine;

namespace RtsPathfindingSandbox.Editor
{
    /// <summary>
    /// Editor utility that generates WC3-style Footman (1x1), Knight (2x2), and Hero (2x2)
    /// <see cref="RtsUnitProfile"/> assets and prefabs in Assets/DemoAssets.
    /// </summary>
    public static class MultiSquadAssetGenerator
    {
        private const string RootFolder = "Assets/DemoAssets";
        private const string ProfilesFolder = RootFolder + "/Profiles";
        private const string PrefabsFolder = RootFolder + "/Prefabs";
        private const string MaterialsFolder = RootFolder + "/Materials";

        /// <summary>
        /// Creates or updates Footman, Knight, and Hero profiles, materials, and prefabs.
        /// </summary>
        [MenuItem("Tools/RTS Pathfinding/Create Footman & Knight Prefabs")]
        public static void CreateAssets()
        {
            EnsureFolder(RootFolder);
            EnsureFolder(ProfilesFolder);
            EnsureFolder(PrefabsFolder);
            EnsureFolder(MaterialsFolder);

            RtsUnitProfile footmanProfile = CreateOrUpdateProfile(
                $"{ProfilesFolder}/Footman_1x1.asset",
                footprintSize: 1,
                collisionRadius: 0.23f,
                moveSpeed: 5.2f,
                turnRate: 520f,
                isKinematic: false);

            RtsUnitProfile knightProfile = CreateOrUpdateProfile(
                $"{ProfilesFolder}/Knight_2x2.asset",
                footprintSize: 2,
                collisionRadius: 0.45f,
                moveSpeed: 6.8f,
                turnRate: 400f,
                isKinematic: false);

            RtsUnitProfile heroProfile = CreateOrUpdateProfile(
                $"{ProfilesFolder}/Hero_2x2.asset",
                footprintSize: 2,
                collisionRadius: 0.48f,
                moveSpeed: 4.6f,
                turnRate: 450f,
                isKinematic: true);

            Material footmanMat = CreateOrUpdateMaterial($"{MaterialsFolder}/FootmanMat.mat", new Color(0.18f, 0.78f, 0.62f));
            Material knightMat = CreateOrUpdateMaterial($"{MaterialsFolder}/KnightMat.mat", new Color(0.22f, 0.55f, 0.96f));
            Material heroMat = CreateOrUpdateMaterial($"{MaterialsFolder}/HeroMat.mat", new Color(0.96f, 0.78f, 0.16f));

            CreateOrReplaceUnitPrefab(
                $"{PrefabsFolder}/FootmanPrefab.prefab",
                "Footman_1x1",
                footmanProfile,
                footmanMat,
                new Vector3(0.42f, 0.55f, 0.42f),
                heightOffset: 0.275f);

            CreateOrReplaceUnitPrefab(
                $"{PrefabsFolder}/KnightPrefab.prefab",
                "Knight_2x2",
                knightProfile,
                knightMat,
                new Vector3(0.78f, 0.72f, 0.94f),
                heightOffset: 0.36f);

            CreateOrReplaceUnitPrefab(
                $"{PrefabsFolder}/HeroPrefab.prefab",
                "Hero_2x2",
                heroProfile,
                heroMat,
                new Vector3(0.90f, 1.15f, 0.90f),
                heightOffset: 0.575f);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[MultiSquadAssetGenerator] Created Footman, Knight, and Hero assets in {RootFolder}.");
        }

        private static RtsUnitProfile CreateOrUpdateProfile(
            string path,
            int footprintSize,
            float collisionRadius,
            float moveSpeed,
            float turnRate,
            bool isKinematic)
        {
            RtsUnitProfile profile = AssetDatabase.LoadAssetAtPath<RtsUnitProfile>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<RtsUnitProfile>();
                AssetDatabase.CreateAsset(profile, path);
            }

            SerializedObject so = new SerializedObject(profile);
            so.FindProperty("_footprintSize").intValue = footprintSize;
            so.FindProperty("_collisionRadius").floatValue = collisionRadius;
            so.FindProperty("_moveSpeed").floatValue = moveSpeed;
            so.FindProperty("_visualTurnDegreesPerSecond").floatValue = turnRate;
            so.FindProperty("_isKinematic").boolValue = isKinematic;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(profile);
            return profile;
        }

        private static Material CreateOrUpdateMaterial(string path, Color color)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null)
                {
                    shader = Shader.Find("Standard");
                }

                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }

            if (mat.HasProperty("_BaseColor"))
            {
                mat.SetColor("_BaseColor", color);
            }

            if (mat.HasProperty("_Color"))
            {
                mat.SetColor("_Color", color);
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void CreateOrReplaceUnitPrefab(
            string prefabPath,
            string objectName,
            RtsUnitProfile profile,
            Material material,
            Vector3 scale,
            float heightOffset)
        {
            GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            temp.name = objectName;
            temp.transform.localScale = scale;

            if (temp.TryGetComponent(out Collider col))
            {
                Object.DestroyImmediate(col);
            }

            if (temp.TryGetComponent(out MeshRenderer renderer))
            {
                renderer.sharedMaterial = material;
            }

            RtsAgentComponent agent = temp.AddComponent<RtsAgentComponent>();
            SerializedObject so = new SerializedObject(agent);
            so.FindProperty("_profile").objectReferenceValue = profile;
            so.FindProperty("_heightOffset").floatValue = heightOffset;
            so.FindProperty("_rotateTowardVelocity").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(temp, prefabPath);
            Object.DestroyImmediate(temp);
        }

        private static void EnsureFolder(string assetPath)
        {
            if (!Directory.Exists(assetPath))
            {
                Directory.CreateDirectory(assetPath);
            }
        }
    }
}