using System;
using System.Collections.Generic;
using MelonLoader;
using UnityEngine;

namespace UnityGamesModifier;

// Playback is time-sensitive: never wait for the budgeted material scan.
internal static class AudioPlayback
{
    private static readonly Replacements<AudioClip> Clips = new();
    private static readonly List<PendingStart> Waiting = new();
    private static bool writing;
    private static bool requested;
    private static float nextScan;

    internal static void Register(string name, string path)
    {
        Clips.Register(name, AssetFiles.LoadAudio(name, path));
        RequestScan();
    }

    internal static void RequestScan() => requested = true;

    internal static void Update()
    {
        if (Clips.Update()) requested = true;
        // Only revisit waiting sources every frame, including after a failed decode.
        for (int i = Waiting.Count - 1; i >= 0; i--)
            Inspect(Waiting[i].Source, starting: false);

        if (!Clips.Any && !Clips.Loading) return;
        if (requested || (Modifier.RescanInterval > 0 && Time.realtimeSinceStartup >= nextScan))
            ScanNow();
    }

    internal static void ScanNow()
    {
        if (!Clips.Any && !Clips.Loading) return;
        requested = false;
        nextScan = Time.realtimeSinceStartup + Math.Min(Modifier.RescanInterval, 0.5f);
        try
        {
            Clips.Prune();
            foreach (var source in Modifier.Find<AudioSource>(false))
                if (source) Inspect(source, starting: false);
        }
        catch (Exception ex) { MelonLogger.Warning($"[UGM] Audio scan failed: {ex.Message}"); }
    }

    internal static void BeforePlay(AudioSource source, double delay = 0, double scheduled = 0) =>
        Inspect(source, starting: true, delay, scheduled);

    internal static void AfterAssignment(AudioSource source) => Inspect(source, starting: false);

    private static void Inspect(AudioSource source, bool starting, double delay = 0, double scheduled = 0)
    {
        // SetClip itself calls the patched Unity methods when resuming an existing track.
        if (writing || (!Clips.Any && !Clips.Loading && Waiting.Count == 0)) return;
        PendingStart wait = null;
        bool keepWaiting = false;
        try
        {
            foreach (var item in Waiting)
                if (item.Source == source) { wait = item; break; }

            if (!source) return;
            var original = source.clip;
            if (wait != null && wait.Original != original)
            {
                wait.Release();
                wait = null;
            }
            if (!original) return;

            if (Clips.TryMatch(original, out var rule))
            {
                SetClip(source, rule.Asset, resume: !starting, wait);
                TrackSource(rule, source, original);
            }
            else if (Clips.Loading && Clips.WaitingForFirstLoad(original.name) && (starting || source.isPlaying))
            {
                if (wait == null)
                {
                    wait = new PendingStart(source, original);
                    Waiting.Add(wait);
                }
                if (starting)
                {
                    wait.Position = 0;
                    wait.Scheduled = delay > 0 ? AudioSettings.dspTime + delay : scheduled;
                }
                keepWaiting = true;
            }
        }
        catch (Exception ex) { MelonLogger.Warning($"[UGM] AudioSource: {ex.Message}"); }
        finally
        {
            if (!keepWaiting) wait?.Release();
        }
    }

    // Keep closures out of the scan and playback paths for non-matching sources.
    private static void TrackSource(Replacements<AudioClip>.Rule rule, AudioSource source, AudioClip original) =>
        rule.TrackSingle(source, original, () => source.clip, next => SetClip(source, next));

    private static void SetClip(AudioSource source, AudioClip next, bool resume = true, PendingStart wait = null)
    {
        writing = true;
        try
        {
            bool playing = resume && source.isPlaying;
            float time = playing ? wait?.Position ?? source.time : 0f;
            source.clip = next;
            // In a Play prefix the game's original call must start the clip exactly once.
            if (!playing || !next) return;
            if (time > 0 && time < next.length) source.time = time;
            if (wait != null && wait.Scheduled > 0 && wait.Scheduled > AudioSettings.dspTime)
                source.PlayScheduled(wait.Scheduled);
            else
                source.Play();
        }
        finally { writing = false; }
    }

    internal static bool Remove(string name)
    {
        bool removed = Clips.Remove(name);
        for (int i = Waiting.Count - 1; i >= 0; i--)
        {
            var clip = Waiting[i].Original;
            if (!clip || !Clips.WaitingForFirstLoad(clip.name)) Waiting[i].Release();
        }
        return removed;
    }

    internal static void Clear()
    {
        for (int i = Waiting.Count - 1; i >= 0; i--) Waiting[i].Release();
        Clips.Clear();
        requested = false;
        nextScan = 0;
    }

    // Let Unity retain play/stop state. Only undo a mute we set ourselves.
    private sealed class PendingStart
    {
        internal readonly AudioSource Source;
        internal readonly AudioClip Original;
        private readonly bool mutedByUs;
        internal float Position;
        internal double Scheduled;

        internal PendingStart(AudioSource source, AudioClip original)
        {
            Source = source;
            Original = original;
            Position = source.time;
            mutedByUs = !source.mute;
            if (mutedByUs) source.mute = true;
        }

        internal void Release()
        {
            Waiting.Remove(this);
            if (Source && mutedByUs) Source.mute = false;
        }
    }
}
