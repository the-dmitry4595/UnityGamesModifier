using System;
using System.Collections.Generic;
using System.IO;
using MelonLoader;
using UnityEngine;
using Object = UnityEngine.Object;
#if IL2CPP
using Il2CppInterop.Runtime;
#endif

namespace UnityGamesModifier;

internal static class Models
{
    private static readonly Dictionary<string, AssetBundle> Bundles = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<(GameObject Instance, Action<GameObject, float> Tick)> Instances = new();

    internal static GameObject Spawn(string path, string prefabName, Vector3 position,
        Quaternion rotation, Action<GameObject, float> onUpdate)
    {
        if (string.IsNullOrWhiteSpace(prefabName)) throw new ArgumentException("Expected a prefab name.", nameof(prefabName));
        if (!Bundles.TryGetValue(path, out var bundle) || !bundle)
        {
            bundle = AssetBundle.LoadFromFile(path);
            if (!bundle) throw new InvalidDataException($"Cannot load AssetBundle '{path}'. Check Unity version and platform.");
            Bundles[path] = bundle;
        }

#if IL2CPP
        // Avoid generic native methods that may have been stripped from an IL2CPP build.
        var prefab = bundle.LoadAsset(prefabName, Il2CppType.Of<GameObject>())?.Cast<GameObject>();
#else
        var prefab = bundle.LoadAsset<GameObject>(prefabName);
#endif
        if (!prefab) throw new InvalidDataException($"Prefab '{prefabName}' not found in '{path}'.");
#if IL2CPP
        var instance = Object.Instantiate((Object)prefab, position, rotation).Cast<GameObject>();
#else
        var instance = Object.Instantiate(prefab, position, rotation);
#endif
        Instances.Add((instance, onUpdate));
        Modifier.Refresh();
        return instance;
    }

    internal static void Update()
    {
        for (int i = Instances.Count - 1; i >= 0; i--)
        {
            var (instance, tick) = Instances[i];
            if (!instance)
            {
                Instances.RemoveAt(i);
                continue;
            }
            if (tick == null || !instance.activeInHierarchy) continue;
            try { tick(instance, Time.deltaTime); }
            catch (Exception ex)
            {
                Instances[i] = (instance, null);
                MelonLogger.Error($"[UGM] Disabled update for a spawned model: {ex}");
            }
        }
    }

    internal static void Clear()
    {
        foreach (var item in Instances)
            if (item.Instance) Object.Destroy(item.Instance);
        Instances.Clear();
        foreach (var bundle in Bundles.Values)
            if (bundle) bundle.Unload(false);
        Bundles.Clear();
    }
}
