#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

// Copy this script to Assets/Editor in the Unity project containing your prefab.
public static class ExportModifierPrefab
{
    private const string Menu = "Assets/Unity Games Modifier/Export prefab";

    [MenuItem(Menu, true)]
    private static bool CanExport()
    {
        return Selection.activeObject is GameObject &&
            AssetDatabase.GetAssetPath(Selection.activeObject).EndsWith(".prefab", System.StringComparison.OrdinalIgnoreCase);
    }

    [MenuItem(Menu)]
    private static void Export()
    {
        string prefab = AssetDatabase.GetAssetPath(Selection.activeObject);
        string name = Path.GetFileNameWithoutExtension(prefab).ToLowerInvariant() + ".bundle";
        string output = EditorUtility.OpenFolderPanel("Export prefab bundle to a dedicated folder", "", "");
        if (string.IsNullOrEmpty(output)) return;

        var build = new AssetBundleBuild { assetBundleName = name, assetNames = new[] { prefab } };
        var target = EditorUserBuildSettings.activeBuildTarget;
        var manifest = BuildPipeline.BuildAssetBundles(output, new[] { build },
            BuildAssetBundleOptions.ChunkBasedCompression, target);
        if (!manifest)
        {
            Debug.LogError("Bundle build failed. Check the Unity Console.");
            return;
        }
        Debug.Log($"UGM ({target}): {Path.Combine(output, name)}\nPrefab: {prefab.ToLowerInvariant()}");
    }
}
#endif
