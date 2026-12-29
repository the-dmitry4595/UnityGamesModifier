using System;
using System.Collections.Generic;
using MelonLoader;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityGamesModifier;

// One live asset per name. A failed reload leaves the last working replacement in place.
internal sealed class Replacements<T> where T : Object
{
    private readonly Dictionary<string, Rule> rules = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IEnumerator<T>> pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> finished = new();

    internal bool Any => rules.Count != 0;
    internal bool Loading => pending.Count != 0;

    // Keep an existing replacement audible during hot reload.
    internal bool WaitingForFirstLoad(string name) =>
        name != null && pending.ContainsKey(name) && !rules.ContainsKey(name);

    internal void Register(string name, IEnumerator<T> loader)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Expected a Unity asset name.", nameof(name));
        Cancel(name);
        pending.Add(name, loader);
    }

    private void Cancel(string name)
    {
        if (!pending.TryGetValue(name, out var loader)) return;
        pending.Remove(name);
        loader.Dispose();
    }

    internal bool Update()
    {
        if (pending.Count == 0) return false;
        bool changed = false;
        finished.Clear();
        foreach (var pair in pending)
        {
            var loader = pair.Value;
            try
            {
                if (!loader.MoveNext()) throw new InvalidOperationException("Loader returned no asset.");
                T asset = loader.Current;
                if (!asset) continue;
                asset.name = pair.Key;
                asset.hideFlags |= HideFlags.DontUnloadUnusedAsset;
                if (!rules.TryGetValue(pair.Key, out var rule))
                    rules.Add(pair.Key, rule = new Rule());
                rule.Swap(asset);
                changed = true;
                MelonLogger.Msg($"[UGM] Loaded {typeof(T).Name} '{pair.Key}'.");
            }
            catch (Exception ex)
            {
                MelonLogger.Error($"[UGM] Could not load {typeof(T).Name} '{pair.Key}': {ex.Message}");
            }
            finished.Add(pair.Key);
        }
        foreach (string name in finished) Cancel(name);
        return changed;
    }

    internal bool TryMatch(T current, out Rule rule)
    {
        rule = null;
        return current && current.name is string name && rules.TryGetValue(name, out rule) && rule.Asset && rule.Asset != current;
    }

    internal bool Remove(string name)
    {
        bool loading = pending.ContainsKey(name);
        Cancel(name);
        if (!rules.TryGetValue(name, out var rule)) return loading;
        rules.Remove(name);
        rule.Swap(null);
        return true;
    }

    internal void Prune()
    {
        foreach (var rule in rules.Values) rule.Prune();
    }

    internal void Clear()
    {
        foreach (var loader in pending.Values) loader.Dispose();
        pending.Clear();
        foreach (var rule in rules.Values) rule.Swap(null);
        rules.Clear();
    }

    internal sealed class Rule
    {
        private readonly List<Binding> bindings = new();
        internal T Asset { get; private set; }

        internal void Bind(Object owner, T original, Func<T> read, Action<T> write, Action release = null)
        {
            if (bindings.Count == 0) CopySampling(original, Asset);
            try { write(Asset); }
            catch
            {
                release?.Invoke();
                throw;
            }
            AddBinding(owner, original, read, write, release);
        }

        // An AudioSource has a single clip slot, even if the game assigns it repeatedly.
        internal void TrackSingle(Object owner, T original, Func<T> read, Action<T> write)
        {
            for (int i = 0; i < bindings.Count; i++)
            {
                if (bindings[i].Owner != owner) continue;
                bindings[i] = new Binding(owner, original, read, write, null);
                return;
            }
            AddBinding(owner, original, read, write, null);
        }

        private void AddBinding(Object owner, T original, Func<T> read, Action<T> write, Action release)
        {
            if (bindings.Count == 0) MelonLogger.Msg($"[UGM] Applied {typeof(T).Name} '{Asset.name}'.");
            bindings.Add(new Binding(owner, original, read, write, release));
        }

        private static void CopySampling(T source, T target)
        {
            if (source is not Texture from || target is not Texture to || !to) return;
            to.filterMode = from.filterMode;
            to.wrapMode = from.wrapMode;
            to.anisoLevel = from.anisoLevel;
        }

        // Do not undo changes made by the game or by another mod in the meantime.
        internal void Prune() => bindings.RemoveAll(binding =>
        {
            if (binding.StillAssigned(Asset)) return false;
            binding.Release?.Invoke();
            return true;
        });

        internal void Swap(T next)
        {
            if (Asset)
            {
                if (next) CopySampling(Asset, next);
                for (int i = bindings.Count - 1; i >= 0; i--)
                {
                    var binding = bindings[i];
                    if (binding.StillAssigned(Asset))
                    {
                        try
                        {
                            binding.Write(next ? next : binding.Original);
                            if (next) continue;
                        }
                        catch (Exception ex) { MelonLogger.Warning($"[UGM] Undo failed: {ex.Message}"); }
                    }
                    binding.Release?.Invoke();
                    bindings.RemoveAt(i);
                }
                Object.Destroy(Asset);
            }
            Asset = next;
        }

        private sealed class Binding
        {
            internal readonly Object Owner;
            private readonly Func<T> read;
            internal readonly T Original;
            internal readonly Action<T> Write;
            internal readonly Action Release;

            internal Binding(Object owner, T original, Func<T> read, Action<T> write, Action release)
            {
                Owner = owner;
                Original = original;
                this.read = read;
                Write = write;
                Release = release;
            }

            internal bool StillAssigned(T expected)
            {
                try { return Owner && read() == expected; }
                catch (Exception ex)
                {
                    MelonLogger.Warning($"[UGM] Lost asset binding: {ex.Message}");
                    return false;
                }
            }
        }
    }
}
