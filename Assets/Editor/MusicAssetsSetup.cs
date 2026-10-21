using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Friendslop.Audio;

// Points Resources/MusicAssets at the downloaded Battle Music Pack, so rounds play its tracks
// (and builds include them). Runs by itself when the editor loads, like ShopAssetsSetup; rerun
// from the menu after adding, moving or re-importing music.
public static class MusicAssetsSetup
{
    const string AssetPath = "Assets/Resources/" + MusicAssets.AssetName + ".asset";
    const string BattleFolder = "Assets/Battle Music Pack DEMO";

    [InitializeOnLoadMethod]
    static void AutoCreate()
    {
        EditorApplication.delayCall += () =>
        {
            if (!AssetDatabase.IsValidFolder(BattleFolder)) return; // no pack: chiptune in rounds
            var existing = AssetDatabase.LoadAssetAtPath<MusicAssets>(AssetPath);
            if (existing == null || !existing.HasBattle) Build(log: false);
        };
    }

    // Also when the pack is imported while the editor is already open
    class ImportWatcher : AssetPostprocessor
    {
        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            foreach (var path in imported)
            {
                if (!path.StartsWith(BattleFolder + "/")) continue;
                EditorApplication.delayCall += () => Build(log: false);
                return;
            }
        }
    }

    [MenuItem("Friendslop/Rebuild Music Assets")]
    public static void Rebuild() => Build(log: true);

    static void Build(bool log)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
            AssetDatabase.CreateFolder("Assets", "Resources");

        var tracks = new List<AudioClip>();
        if (AssetDatabase.IsValidFolder(BattleFolder))
        {
            var guids = AssetDatabase.FindAssets("t:AudioClip", new[] { BattleFolder });
            var paths = new List<string>();
            foreach (var guid in guids) paths.Add(AssetDatabase.GUIDToAssetPath(guid));
            paths.Sort(); // Battle Theme 1, 2, 3...
            foreach (var path in paths)
            {
                Stream(path);
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip != null) tracks.Add(clip);
            }
        }

        var existing = AssetDatabase.LoadAssetAtPath<MusicAssets>(AssetPath);
        var a = existing != null ? existing : ScriptableObject.CreateInstance<MusicAssets>();
        a.battleTracks = tracks.ToArray();
        if (existing == null) AssetDatabase.CreateAsset(a, AssetPath);
        else EditorUtility.SetDirty(a);
        AssetDatabase.SaveAssets();

        string msg = tracks.Count > 0 ? $"{tracks.Count} battle tracks linked" : $"No music found in {BattleFolder}; rounds use the chiptune";
        if (log) EditorUtility.DisplayDialog("Friendslop", msg, "OK");
        Debug.Log($"[Friendslop] {msg} ({AssetPath})");
    }

    // Long music: stream it from disk (compressed) instead of holding whole WAVs in memory
    static void Stream(string path)
    {
        var importer = AssetImporter.GetAtPath(path) as AudioImporter;
        if (importer == null) return;
        var settings = importer.defaultSampleSettings;
        if (settings.loadType == AudioClipLoadType.Streaming && settings.compressionFormat == AudioCompressionFormat.Vorbis) return;
        settings.loadType = AudioClipLoadType.Streaming;
        settings.compressionFormat = AudioCompressionFormat.Vorbis;
        settings.quality = 0.7f;
        importer.defaultSampleSettings = settings;
        importer.SaveAndReimport();
    }
}
