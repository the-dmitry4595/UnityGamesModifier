// Small in-memory substitutes for testing the managed code outside a Unity player.
// No image codec, native player, IL2CPP, or real AssetBundle is exercised here.
namespace MelonLoader
{
    internal static class MelonLogger
    {
        public static readonly List<string> Errors = new();
        public static void Msg(string value) { }
        public static void Warning(string value) => Errors.Add(value);
        public static void Error(string value) => Errors.Add(value);
    }
}

namespace MelonLoader.Utils
{
    internal static class MelonEnvironment
    {
        public static string UserDataDirectory { get; set; }
    }
}

namespace UnityEngine
{
    public class Object
    {
        private static readonly List<Object> Loaded = new();
        private bool destroyed;
        public string name = "";
        public HideFlags hideFlags;
        public Object() => Loaded.Add(this);
        public static implicit operator bool(Object obj) => obj != null && !obj.destroyed;
        public static void Destroy(Object obj) => obj.destroyed = true;
        public static T[] FindObjectsOfType<T>(bool inactive) where T : Object =>
            Loaded.OfType<T>().Where(item => item).ToArray();
        public static GameObject Instantiate(GameObject prefab, Vector3 position, Quaternion rotation) => new();
    }

    public static class Resources
    {
        public static T[] FindObjectsOfTypeAll<T>() where T : Object => Object.FindObjectsOfType<T>(true);
    }

    public enum HideFlags { DontUnloadUnusedAsset = 32 }
    public enum TextureFormat { RGBA32 }
    public enum AudioType { OGGVORBIS, MPEG }
    public struct Vector3 { }
    public struct Quaternion { }
    public class GameObject : Object { public bool activeInHierarchy = true; }
    public static class Time { public static float realtimeSinceStartup, deltaTime = 0.016f; }
    public class AssetBundle : Object
    {
        public static int Loads;
        public static AssetBundle LoadFromFile(string path) { Loads++; return new(); }
        public T LoadAsset<T>(string name) where T : new() => name == "robot" ? new T() : default;
        public void Unload(bool destroy) => Destroy(this);
    }

    public class Texture : Object { public int filterMode, wrapMode, anisoLevel; }
    public class Texture2D : Texture
    {
        public int width, height;
        public Texture2D(int width = 2, int height = 2, TextureFormat format = default, bool mip = false, bool linear = false)
        { this.width = width; this.height = height; }
    }
    public record struct Rect(float x, float y, float width, float height);
    public record struct Vector2(float x, float y);
    public record struct Vector4(float x, float y, float z, float w);
    public enum SpriteMeshType { FullRect }
    public class SpriteRenderer : Object { public Sprite sprite; }
    public class Sprite : Object
    {
        public Texture2D texture;
        public Rect rect;
        public Vector2 pivot;
        public Vector4 border;
        public float pixelsPerUnit;
        public bool packed;
        public static Sprite Create(Texture2D t, Rect r, Vector2 p, float ppu, uint e, SpriteMeshType m, Vector4 b) =>
            new() { texture = t, rect = r, pivot = new Vector2(p.x*r.width, p.y*r.height), pixelsPerUnit = ppu, border = b };
    }
    public static class ImageConversion
    {
        public static bool LoadImage(Texture2D target, byte[] bytes) => bytes.Length != 0;
    }
    public class Material : Object
    {
        private readonly Dictionary<int, Texture> slots = new();
        public bool shader = true;
        public int[] GetTexturePropertyNameIDs() => slots.Keys.ToArray();
        public Texture GetTexture(int id) => slots[id];
        public void SetTexture(int id, Texture texture) => slots[id] = texture;
        public bool HasProperty(int id) => slots.ContainsKey(id);
    }
    public class AudioClip : Object
    {
        public float[] Samples;
        public int Channels;
        public float length;
        public static AudioClip Create(string name, int frames, int channels, int frequency, bool stream) =>
            new() { name = name, length = (float)frames / frequency, Channels = channels, Samples = new float[frames * channels] };
        public bool SetData(float[] samples, int offset)
        {
            samples.CopyTo(Samples, offset * Channels);
            return true;
        }
    }
    public class AudioSource : Object
    {
        private AudioClip current;
        public bool isPlaying;
        public float time;
        public AudioClip clip { get => current; set { current = value; isPlaying = false; time = 0; } }
        public void Play() => isPlaying = true;
    }
}
namespace UnityEngine.UI
{
    public class RawImage : Object { public Texture texture; }
    public class Image : Object { public Sprite sprite; }
}
namespace UnityEngine.Networking
{
    public class DownloadHandlerAudioClip
    {
        public static AudioClip GetContent(UnityWebRequest request) => throw new NotSupportedException();
    }
    public class UnityWebRequest
    {
        public enum Result { Success }
        public bool isDone;
        public Result result;
        public string error;
        public void SendWebRequest() { }
        public void Dispose() { }
    }
    public static class UnityWebRequestMultimedia
    {
        public static UnityWebRequest GetAudioClip(string uri, AudioType format) => throw new NotSupportedException();
    }
}
