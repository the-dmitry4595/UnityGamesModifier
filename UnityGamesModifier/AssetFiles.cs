using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MelonLoader.Utils;
using UnityEngine;
using UnityEngine.Networking;
using Object = UnityEngine.Object;

namespace UnityGamesModifier;

internal static class AssetFiles
{
    internal static string Resolve(string path, params string[] extensions)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Expected a local file path.", nameof(path));
        path = Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(MelonEnvironment.UserDataDirectory, path));
        if (extensions.Length != 0 && !Array.Exists(extensions, ext =>
            string.Equals(ext, Path.GetExtension(path), StringComparison.OrdinalIgnoreCase)))
            throw new NotSupportedException($"Expected {string.Join(", ", extensions)}. Got '{path}'.");
        if (!File.Exists(path)) throw new FileNotFoundException($"Asset file not found: {path}", path);
        return path;
    }

    // Loaders yield null while pending and transfer ownership with their first non-null result.
    internal static IEnumerator<Texture> LoadTexture(string path, bool linear)
    {
        var read = Task.Run(() => File.ReadAllBytes(path));
        while (!read.IsCompleted) yield return null;
        byte[] bytes = read.GetAwaiter().GetResult();
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear);
        try
        {
            if (!ImageConversion.LoadImage(texture, bytes))
                throw new InvalidDataException("Unity could not decode the image.");
        }
        catch
        {
            Object.Destroy(texture);
            throw;
        }
        yield return texture;
    }

    internal static IEnumerator<AudioClip> LoadAudio(string name, string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        return ext == ".wav" ? LoadWave(name, path) :
            LoadCompressed(path, ext == ".ogg" ? AudioType.OGGVORBIS : AudioType.MPEG);
    }

    private static IEnumerator<AudioClip> LoadWave(string name, string path)
    {
        // Backpressure keeps just a few decoded blocks in memory alongside the Unity clip.
        var cancel = new CancellationTokenSource();
        var token = cancel.Token;
        var blocks = new BlockingCollection<(WaveFile Header, float[] Samples)>(4);
        var read = Task.Run(() => WaveFile.Read(path, token,
            (header, samples) => blocks.Add((header, samples), token)), token);
        AudioClip clip = null;
        bool transferred = false;
        try
        {
            int offset = 0;
            while (!read.IsCompleted || blocks.Count != 0)
            {
                for (int i = 0; i < 4 && blocks.TryTake(out var item); i++)
                {
                    var (wave, samples) = item;
                    if (!clip)
                    {
                        clip = AudioClip.Create(name, wave.Frames, wave.Channels, wave.Frequency, false);
                        if (!clip) throw new InvalidOperationException("Unity could not create an AudioClip.");
                    }
                    if (!clip.SetData(samples, offset)) throw new InvalidOperationException("AudioClip.SetData failed.");
                    offset += samples.Length / wave.Channels;
                }
                yield return null;
            }
            read.GetAwaiter().GetResult();
            transferred = true;
            yield return clip;
        }
        finally
        {
            cancel.Cancel();
            // The producer may still be unwinding a blocked Add after cancellation.
            _ = read.ContinueWith((Task task) =>
            {
                _ = task.Exception;
                blocks.Dispose();
                cancel.Dispose();
            }, TaskScheduler.Default);
            if (!transferred && clip) Object.Destroy(clip);
        }
    }

    private static IEnumerator<AudioClip> LoadCompressed(string path, AudioType format)
    {
        if (typeof(DownloadHandlerAudioClip).GetConstructor(new[] { typeof(string), typeof(AudioType) }) == null)
            throw new NotSupportedException("This player stripped DownloadHandlerAudioClip. Use PCM WAV.");
        var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, format);
        try
        {
            request.SendWebRequest();
            while (!request.isDone) yield return null;
            if (request.result != UnityWebRequest.Result.Success)
                throw new InvalidDataException($"Unity audio decoder: {request.error}. Try PCM WAV.");
            var clip = DownloadHandlerAudioClip.GetContent(request);
            if (!clip) throw new InvalidDataException("Unity returned no audio. Try PCM WAV.");
            yield return clip;
        }
        finally { request.Dispose(); }
    }
}
