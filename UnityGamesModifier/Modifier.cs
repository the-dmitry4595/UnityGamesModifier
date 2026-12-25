using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using MelonLoader;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
#if IL2CPP
using Il2CppInterop.Runtime;
#endif

namespace UnityGamesModifier;

/// <summary>Call from MelonLoader callbacks on Unity's main thread. Relative paths start in UserData.</summary>
public static class Modifier
{
    private static readonly Replacements<AudioClip> Audio = new();
    private static readonly Replacements<Texture> Textures = new();
    private static IEnumerator<bool> scan;
    private static bool requested;
    private static float nextScan;

    /// <summary>Seconds between scans for late arrivals. Set to zero for event-driven scans only.</summary>
    public static float RescanInterval { get; set; } = 5f;

    /// <summary>Replace AudioSource clips by Unity asset name. Loading completes on subsequent frames.</summary>
    public static void ReplaceAudio(string clipName, string filePath)
    {
        string path = AssetFiles.Resolve(filePath, ".wav", ".ogg", ".mp3");
        Audio.Register(clipName, AssetFiles.LoadAudio(clipName, path));
    }

    /// <summary>Replace material, RawImage and unpacked sprite textures. Use linear for non-color data.</summary>
    public static void ReplaceTexture(string textureName, string filePath, bool linear = false)
    {
        string path = AssetFiles.Resolve(filePath, ".png", ".jpg", ".jpeg");
        Textures.Register(textureName, AssetFiles.LoadTexture(path, linear));
    }

    /// <summary>Cancel pending work and restore clips still controlled by this rule.</summary>
    public static bool RemoveAudio(string clipName) => Audio.Remove(clipName);

    /// <summary>Cancel pending work and restore textures still controlled by this rule.</summary>
    public static bool RemoveTexture(string textureName) => Textures.Remove(textureName);

    /// <summary>Instantiate a bundled prefab. The optional update receives the instance and Time.deltaTime.</summary>
    public static GameObject SpawnModel(string bundlePath, string prefabName, Vector3 position,
        Quaternion rotation, Action<GameObject, float> onUpdate = null) =>
        Models.Spawn(AssetFiles.Resolve(bundlePath), prefabName, position, rotation, onUpdate);

    /// <summary>Queue another scan, including objects loaded since the previous scan.</summary>
    public static void Refresh() => requested = true;

    public static string[] GetLoadedAudioNames() => Names<AudioClip>();
    public static string[] GetLoadedTextureNames() => Names<Texture2D>();

    private static string[] Names<T>() where T : Object =>
        Find<T>(true).Where(item => item).Select(item => item.name)
            .Where(name => !string.IsNullOrEmpty(name)).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();

    internal static void Update()
    {
        Models.Update();
        Audio.Update();
        Textures.Update();
        if (scan == null)
        {
            if (!Audio.Any && !Textures.Any) return;
            if (!requested && (RescanInterval <= 0 || Time.realtimeSinceStartup < nextScan)) return;
            requested = false;
            scan = Scan().GetEnumerator();
        }

        // Bound managed work per frame. Unity's Find calls themselves are synchronous.
        long until = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 500;
        try
        {
            while (scan.MoveNext())
                if (Stopwatch.GetTimestamp() >= until) return;
        }
        catch (Exception ex) { MelonLogger.Error($"[UGM] Scan failed: {ex}"); }
        scan.Dispose();
        scan = null;
        nextScan = Time.realtimeSinceStartup + RescanInterval;
    }

    private static IEnumerable<bool> Scan()
    {
        if (Audio.Any)
        {
            Audio.Prune();
            foreach (var step in Visit<AudioSource>(ApplyAudio)) yield return step;
        }
        if (!Textures.Any) yield break;

        Textures.Prune();
        foreach (var step in Visit<Material>(ApplyMaterial, true)) yield return step;
        foreach (var step in Visit<RawImage>(ApplyImage)) yield return step;
        foreach (var step in Visit<Image>(ApplySprite)) yield return step;
        foreach (var step in Visit<SpriteRenderer>(ApplySprite)) yield return step;
    }

    private static IEnumerable<bool> Visit<T>(Action<T> apply, bool includeAssets = false) where T : Object
    {
        bool warned = false;
        foreach (var item in Find<T>(includeAssets))
        {
            try { if (item) apply(item); }
            catch (Exception ex)
            {
                if (!warned) MelonLogger.Warning($"[UGM] {typeof(T).Name}: {ex.Message}");
                warned = true;
            }
            yield return true;
        }
    }

    private static void ApplyAudio(AudioSource source)
    {
        var original = source.clip;
        if (Audio.TryMatch(original, out var rule))
            rule.Bind(source, original, () => source.clip, next => SetClip(source, next));
    }

    private static void SetClip(AudioSource source, AudioClip next)
    {
        bool playing = source.isPlaying;
        float time = playing ? source.time : 0f;
        source.clip = next;
        if (!playing || !next) return;
        if (time > 0 && time < next.length) source.time = time;
        source.Play();
    }

    private static void ApplyMaterial(Material material)
    {
        if (!material.shader) return;
        foreach (int id in material.GetTexturePropertyNameIDs())
        {
            var original = material.GetTexture(id);
            if (Textures.TryMatch(original, out var rule) && IsTexture2D(original))
                rule.Bind(material, original, () => material.HasProperty(id) ? material.GetTexture(id) : null,
                    next => material.SetTexture(id, next));
        }
    }

    private static void ApplyImage(RawImage image)
    {
        var original = image.texture;
        if (Textures.TryMatch(original, out var rule) && IsTexture2D(original))
            rule.Bind(image, original, () => image.texture, next => image.texture = next);
    }

    private static void ApplySprite(SpriteRenderer renderer)
    {
        var sprite = renderer.sprite;
        if (sprite && Textures.TryMatch(sprite.texture, out var rule) && !sprite.packed)
            SpriteReplacement.Bind(rule, renderer, sprite, () => renderer.sprite, next => renderer.sprite = next);
    }

    private static void ApplySprite(Image image)
    {
        var sprite = image.sprite;
        if (sprite && Textures.TryMatch(sprite.texture, out var rule) && !sprite.packed)
            SpriteReplacement.Bind(rule, image, sprite, () => image.sprite, next => image.sprite = next);
    }

    private static bool IsTexture2D(Texture texture)
    {
#if IL2CPP
        return texture.TryCast<Texture2D>() != null;
#else
        return texture is Texture2D;
#endif
    }

    private static IEnumerable<T> Find<T>(bool includeAssets) where T : Object
    {
#if IL2CPP
        var type = Il2CppType.Of<T>();
        var objects = includeAssets ? Resources.FindObjectsOfTypeAll(type) : Object.FindObjectsOfType(type, true);
        foreach (var obj in objects)
            if (obj) yield return obj.Cast<T>();
#else
        return includeAssets ? Resources.FindObjectsOfTypeAll<T>() : Object.FindObjectsOfType<T>(true);
#endif
    }

    internal static void Shutdown()
    {
        scan?.Dispose();
        scan = null;
        Audio.Clear();
        Textures.Clear();
        Models.Clear();
        requested = false;
    }
}
