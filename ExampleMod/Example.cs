using System.IO;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;
using UnityGamesModifier;

[assembly: MelonInfo(typeof(ExampleMod.Example), "UGM Example", "1.0.0", "UnityGamesModifier")]
[assembly: MelonGame(null, null)]

namespace ExampleMod;

public sealed class Example : MelonMod
{
    private GameObject robot;
    private bool audioRegistered;
    private bool textureRegistered;
    private static string FilePath(string file) => Path.Combine(MelonEnvironment.UserDataDirectory, "ExampleMod", file);

    public override void OnInitializeMelon()
    {
        if (File.Exists(FilePath("menu.wav")))
        {
            Modifier.ReplaceAudio("MenuTheme", FilePath("menu.wav"));
            audioRegistered = true;
        }

        if (File.Exists(FilePath("wall.png")))
        {
            Modifier.ReplaceTexture("Wall_Diffuse", FilePath("wall.png"));
            textureRegistered = true;
        }
    }

    public override void OnSceneWasInitialized(int buildIndex, string sceneName)
    {
        // Optional discovery mode, enabled by creating an empty dump-names.flag file.
        if (File.Exists(FilePath("dump-names.flag")))
        {
            File.WriteAllLines(FilePath("audio-names.txt"), Modifier.GetLoadedAudioNames());
            File.WriteAllLines(FilePath("texture-names.txt"), Modifier.GetLoadedTextureNames());
        }

        if (sceneName != "MainMenu" || robot || !File.Exists(FilePath("robot.bundle"))) return;

        robot = Modifier.SpawnModel(FilePath("robot.bundle"), "assets/models/robot.prefab",
            new Vector3(0f, 1f, 3f), Quaternion.identity,
            (obj, dt) => obj.transform.Rotate(0f, 45f * dt, 0f));
    }

    public override void OnDeinitializeMelon()
    {
        if (robot) Object.Destroy(robot);
        if (audioRegistered) Modifier.RemoveAudio("MenuTheme");
        if (textureRegistered) Modifier.RemoveTexture("Wall_Diffuse");
    }
}
