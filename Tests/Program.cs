using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;
using UnityEngine.UI;
using UnityGamesModifier;
using Object = UnityEngine.Object;

int checks = 0;
void Check(bool ok, string description)
{
    if (!ok) throw new Exception(description);
    Console.WriteLine($"PASS {++checks}: {description}");
}

void Expect<T>(Action action, string description) where T : Exception
{
    try { action(); }
    catch (T) { Check(true, description); return; }
    throw new Exception("Expected " + typeof(T).Name);
}

void Until(Func<bool> ready)
{
    for (int i = 0; i < 2000; i++)
    {
        Modifier.Update();
        if (ready()) return;
        Thread.Sleep(1);
    }
    throw new TimeoutException(string.Join("\n", MelonLogger.Errors));
}

void WriteWave(string path, ushort format, ushort bits, ushort channels, byte[] data)
{
    using var writer = new BinaryWriter(File.Create(path));
    writer.Write("RIFF".ToCharArray());
    writer.Write(46 + data.Length);
    writer.Write("WAVEJUNK".ToCharArray());
    writer.Write(1);
    writer.Write((ushort)0); // odd-sized chunk and padding
    writer.Write("fmt ".ToCharArray());
    writer.Write(16);
    writer.Write(format);
    writer.Write(channels);
    writer.Write(44100);
    int stride = channels * bits / 8;
    writer.Write(44100 * stride);
    writer.Write((ushort)stride);
    writer.Write(bits);
    writer.Write("data".ToCharArray());
    writer.Write(data.Length);
    writer.Write(data);
}

float[] Decode(string path)
{
    float[] first = null;
    WaveFile.Read(path, default, (_, data) => first ??= data);
    return first;
}

var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "ugm-tests-" + Guid.NewGuid().ToString("N")));
MelonEnvironment.UserDataDirectory = dir.FullName;
try
{
    string wav = Path.Combine(dir.FullName, "audio.WAV");
    WriteWave(wav, 1, 8, 1, new byte[] { 0, 128 });
    Check(Decode(wav).SequenceEqual(new[] { -1f, 0f }), "unsigned PCM8 + RIFF padding");
    WriteWave(wav, 1, 24, 1, new byte[] { 0, 0, 128, 0, 0, 64 });
    Check(Decode(wav).SequenceEqual(new[] { -1f, 0.5f }), "PCM24 sign extension");
    WriteWave(wav, 1, 32, 1, BitConverter.GetBytes(int.MinValue));
    Check(Decode(wav)[0] == -1, "PCM32");
    WriteWave(wav, 3, 32, 1, BitConverter.GetBytes(-0.25f));
    Check(Decode(wav)[0] == -0.25f, "IEEE float");
    WriteWave(wav, 1, 16, 2, new byte[2]);
    Expect<InvalidDataException>(() => Decode(wav), "reject incomplete stereo frame");
    File.WriteAllBytes(wav, new byte[] { 1, 2 });
    Expect<InvalidDataException>(() => Decode(wav), "reject broken header");
    var bytes = new byte[4 * 131074];
    bytes[1] = 128;
    bytes[^1] = 64;
    WriteWave(wav, 1, 16, 2, bytes);
    Modifier.ReplaceAudio("Cancelled", wav);
    Modifier.Update();
    Check(Modifier.RemoveAudio("Cancelled"), "cancel a running background WAV load");
    var old = new AudioClip { name = "Title" };
    var playing = new AudioSource { clip = old, isPlaying = true, time = 0.25f };
    var stopped = new AudioSource { clip = old };
    Modifier.ReplaceAudio("TITLE", "audio.WAV");
    Until(() => playing.clip != old && stopped.clip != old);
    Check(playing.clip.Samples[0] == -1 && playing.clip.Samples[^1] == 0.5f, "stereo PCM16 across upload blocks");
    Check(playing.isPlaying && playing.time == 0.25f && !stopped.isPlaying, "preserve playing state and position");
    Check(stopped.clip == playing.clip, "reuse the clip across multiple sources");
    var late = new AudioSource { clip = old };
    Time.realtimeSinceStartup += 10;
    Until(() => late.clip == playing.clip);
    Check(late.clip != old, "discover a newly attached source");
    var active = playing.clip;
    Check(Modifier.GetLoadedAudioNames().Any(x => x.Equals("Title", StringComparison.OrdinalIgnoreCase)),
        "list loaded audio names");
    Modifier.ReplaceAudio("Title", wav);
    Until(() => playing.clip != active);
    Check(!active && late.clip == playing.clip && playing.isPlaying, "hot reload playing and late clips");
    active = playing.clip;
    File.WriteAllBytes(wav, Array.Empty<byte>());
    Modifier.ReplaceAudio("Title", wav);
    Until(() => MelonLogger.Errors.Count > 0);
    Check(playing.clip == active && active, "keep working clip on decoder failure");
    MelonLogger.Errors.Clear();
    var external = new AudioClip { name = "Elsewhere" };
    stopped.clip = external;
    Check(Modifier.RemoveAudio("title") && playing.clip == old && late.clip == old && stopped.clip == external,
        "restore original clips without undoing external assignments");

    var texture = new Texture2D(4, 4) { name = "Brick", filterMode = 2, wrapMode = 1 };
    var sprite = Sprite.Create(texture, new Rect(0, 0, 4, 4), new Vector2(.5f, .5f), 100f, 0, default, default);
    var renderer = new SpriteRenderer { sprite = sprite };
    var ui = new Image { sprite = sprite };
    var atlas = new Image { sprite = new Sprite { texture = texture, packed = true } };
    var excluded = new Texture2D { name = "Other" };
    var material = new Material();
    material.SetTexture(1, texture);
    material.SetTexture(2, excluded);
    var image = new RawImage { texture = texture };
    string png = Path.Combine(dir.FullName, "brick.png");
    File.WriteAllBytes(png, new byte[] { 1 });
    Modifier.ReplaceTexture("brick", png);
    Until(() => image.texture != texture && material.GetTexture(1) != texture && renderer.sprite != sprite);
    var oldSprite = ui.sprite;
    Check(oldSprite.texture == image.texture && renderer.sprite.texture == image.texture && atlas.sprite.texture == texture,
        "update unpacked UI and renderer sprites only");
    Check(oldSprite.rect.width == 2 && oldSprite.pivot.x == 1 && oldSprite.pixelsPerUnit == 50,
        "rescale sprite rect, pivot and pixels per unit");
    var first = image.texture;
    Check(first == material.GetTexture(1) && material.GetTexture(2) == excluded, "target material slot and RawImage");
    Modifier.ReplaceTexture("brick", png);
    Until(() => image.texture != first);
    Check(!first && image.texture == material.GetTexture(1), "replace and release previous texture");
    Check(image.texture.filterMode == 2 && image.texture.wrapMode == 1, "keep sampling settings after reload");
    Check(!oldSprite && ui.sprite.texture == image.texture, "release generated sprite on reload");
    var replacementSprite = ui.sprite;
    Modifier.RemoveTexture("BRICK");
    Check(ui.sprite == sprite && renderer.sprite == sprite && !replacementSprite, "restore sprites and clean up");
    Check(image.texture == texture && material.GetTexture(1) == texture, "restore original textures");
    Modifier.ReplaceTexture("brick", png);
    Check(Modifier.RemoveTexture("brick") && !Modifier.RemoveTexture("brick"), "cancel pending request exactly once");
    Expect<FileNotFoundException>(() => Modifier.ReplaceAudio("Title", "missing.wav"), "report missing file");
    Expect<NotSupportedException>(() => Modifier.ReplaceTexture("Brick", wav), "reject wrong extension");

    string bundle = Path.Combine(dir.FullName, "test.bundle");
    File.WriteAllBytes(bundle, Array.Empty<byte>());
    int ticks = 0;
    var model = Modifier.SpawnModel(bundle, "robot", default, default, (_, _) => ticks++);
    var second = Modifier.SpawnModel(bundle, "robot", default, default);
    Modifier.Update();
    Check(model != second && AssetBundle.Loads == 1 && ticks == 1, "cache bundle, spawn independent objects and tick");
    Object.Destroy(model);
    Modifier.Update();
    Check(ticks == 1, "stop callbacks after destruction");
    Expect<InvalidDataException>(() => Modifier.SpawnModel(bundle, "missing", default, default),
        "reject missing prefab");
    Modifier.Shutdown();
    Check(!second && MelonLogger.Errors.Count == 0, "clean shutdown");
    Console.WriteLine($"{checks} checks passed");
}
finally { dir.Delete(true); }
