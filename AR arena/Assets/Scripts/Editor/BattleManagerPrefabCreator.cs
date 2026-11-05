using System.IO;
using UnityEngine;
using UnityEditor;
using Fusion;
using ARArena.Networking;

namespace ARArena.Editor
{
    [InitializeOnLoad]
    public static class BattleManagerPrefabCreator
    {
        static BattleManagerPrefabCreator()
        {
            EditorApplication.delayCall += EnsurePrefabExists;
        }

        [MenuItem("Tools/AR Arena/Ensure BattleManager Prefab")]
        public static void EnsurePrefabExists()
        {
            string folder = "Assets/Resources";
            string path = folder + "/NetworkBattleManager.prefab";

            if (File.Exists(path))
            {
                return;
            }

            if (!Directory.Exists(folder))
            {
                Directory.CreateDirectory(folder);
            }

            GameObject go = new GameObject("NetworkBattleManager");
            go.AddComponent<NetworkObject>();
            go.AddComponent<NetworkBattleManager>();

            PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab != null)
            {
                AssetDatabase.SetLabels(prefab, new[] { "FusionPrefab" });
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                Fusion.Editor.NetworkProjectConfigUtilities.RebuildPrefabTable();
                Debug.Log("[BattleManagerPrefabCreator] Successfully created and registered NetworkBattleManager prefab.");
            }
        }
    }
}
