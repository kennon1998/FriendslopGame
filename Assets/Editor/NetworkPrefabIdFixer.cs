using System.Reflection;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

// Prefabs made by SceneSetup via PrefabUtility.SaveAsPrefabAsset can end up with a saved
// NetworkObject GlobalObjectIdHash of 0. Netcode then refuses to spawn them ("runtime generated
// network prefab"), and two prefabs with hash 0 collide when registered. This runs Netcode's own
// OnValidate (which computes the hash from the asset's GlobalObjectId) and saves the result.
public static class NetworkPrefabIdFixer
{
    static readonly string[] Folders = { "Assets/Prefabs" };

    [InitializeOnLoadMethod]
    static void AutoFix()
    {
        EditorApplication.delayCall += () =>
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
                Fix(logWhenNothingToDo: false);
        };

        // Also check right before entering play mode
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.ExitingEditMode)
                Fix(logWhenNothingToDo: false);
        };
    }

    [MenuItem("Friendslop/Fix Network Prefab IDs")]
    static void FixFromMenu() => Fix(logWhenNothingToDo: true);

    public static void Fix(bool logWhenNothingToDo)
    {
        var onValidate = typeof(NetworkObject).GetMethod("OnValidate", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        int fixedCount = 0;

        foreach (var guid in AssetDatabase.FindAssets("t:Prefab", Folders))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) continue;

            // The in-memory value can be right while the file on disk still says 0 (which is
            // what builds use), so check the file too
            bool fileHasZero = System.IO.File.ReadAllText(path).Contains(" GlobalObjectIdHash: 0\n")
                               || System.IO.File.ReadAllText(path).Contains(" GlobalObjectIdHash: 0\r\n");

            foreach (var netObj in prefab.GetComponentsInChildren<NetworkObject>(true))
            {
                var so = new SerializedObject(netObj);
                var hash = so.FindProperty("GlobalObjectIdHash");
                if (hash == null || (hash.uintValue != 0 && !fileHasZero)) continue;

                onValidate?.Invoke(netObj, null);
                so.Update();

                if (hash.uintValue != 0)
                {
                    EditorUtility.SetDirty(netObj);
                    EditorUtility.SetDirty(prefab);
                    AssetDatabase.SaveAssetIfDirty(prefab);
                    AssetDatabase.ForceReserializeAssets(new[] { path });
                    fixedCount++;
                    Debug.Log($"[Friendslop] Fixed network ID for {path}: {hash.uintValue}");
                }
                else
                {
                    Debug.LogError($"[Friendslop] Could not generate a network ID for {path}. Try right-click > Reimport on it.");
                }
            }
        }

        if (fixedCount > 0) AssetDatabase.SaveAssets();
        else if (logWhenNothingToDo) Debug.Log("[Friendslop] All network prefab IDs are already set.");
    }
}
