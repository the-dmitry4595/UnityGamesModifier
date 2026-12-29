using System;
using System.Reflection;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

namespace UnityGamesModifier;

public sealed class ModifierMod : MelonMod
{
    public override void OnInitializeMelon()
    {
        // Patch methods independently: some players strip individual overloads.
        // MelonLoader unpatches HarmonyInstance when this mod is unregistered.
        Hook(nameof(AudioSource.Play), nameof(StartingPlayback));
        Hook(nameof(AudioSource.Play), nameof(StartingSamples), typeof(ulong));
        Hook(nameof(AudioSource.PlayDelayed), nameof(StartingDelayed), typeof(float));
        Hook(nameof(AudioSource.PlayScheduled), nameof(StartingScheduled), typeof(double));
#if IL2CPP
        // Mono players may expose this setter as a native internal call.
        Hook("set_clip", nameof(ClipAssigned), typeof(AudioClip));
#endif
        Modifier.Refresh();
    }

    private void Hook(string name, string handler, params Type[] parameters)
    {
        try
        {
            var method = typeof(AudioSource).GetMethod(name, BindingFlags.Instance | BindingFlags.Public,
                null, parameters, null);
            if (method == null) return;
            var patch = new HarmonyMethod(typeof(ModifierMod), handler);
            if (handler == nameof(ClipAssigned)) HarmonyInstance.Patch(method, postfix: patch);
            else HarmonyInstance.Patch(method, prefix: patch);
        }
        catch (Exception ex)
        {
            MelonLogger.Warning($"[UGM] Cannot hook AudioSource.{name}, using fallback scans: {ex.Message}");
        }
    }

    private static void StartingPlayback(AudioSource __instance) => AudioPlayback.BeforePlay(__instance);
    private static void StartingSamples(AudioSource __instance, ulong __0) =>
        AudioPlayback.BeforePlay(__instance, delay: __0 / 44100d);
    private static void StartingDelayed(AudioSource __instance, float __0) =>
        AudioPlayback.BeforePlay(__instance, delay: __0);
    private static void StartingScheduled(AudioSource __instance, double __0) =>
        AudioPlayback.BeforePlay(__instance, scheduled: __0);
    private static void ClipAssigned(AudioSource __instance) => AudioPlayback.AfterAssignment(__instance);

    public override void OnSceneWasLoaded(int buildIndex, string sceneName) => Modifier.SceneLoaded();

    public override void OnSceneWasInitialized(int buildIndex, string sceneName) => Modifier.Refresh();

    public override void OnUpdate() => Modifier.Update();

    public override void OnDeinitializeMelon() => Modifier.Shutdown();
}
