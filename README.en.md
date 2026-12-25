# Unity Games Modifier

[Русский](README.md) · **English**

Unity Games Modifier (UGM) is a [MelonLoader](https://github.com/LavaGang/MelonLoader) library for Unity mods. Replace music and textures by asset name, spawn prefabs from local AssetBundles and give them per-frame behavior in C#.

UGM changes references in memory and leaves the game's files untouched. Your mod supplies the replacement rules. See [ExampleMod](ExampleMod/Example.cs) for a working integration pattern.

## A minimal mod

Reference `UnityGamesModifier.dll`, MelonLoader and the Unity assemblies from the target game. Put your own files in `UserData\MyMod` and use the game's clip and texture names.

```csharp
using MelonLoader;
using UnityGamesModifier;

[assembly: MelonInfo(typeof(MyMod), "My Mod", "1.0.0", "YourName")]
[assembly: MelonGame(null, null)]

public sealed class MyMod : MelonMod
{
    public override void OnInitializeMelon()
    {
        Modifier.ReplaceAudio("MenuTheme", @"MyMod\menu.wav");
        Modifier.ReplaceTexture("Wall_Diffuse", @"MyMod\wall.png");
    }
}
```

`MenuTheme` and `Wall_Diffuse` stand for `AudioClip.name` and `Texture2D.name`. Matching is case-insensitive and applies to every match. Relative paths start in `UserData`. Absolute paths such as `@"D:\Mods\menu.wav"` also work.

## Build and install

1. Install MelonLoader in the target game and launch it once to generate the IL2CPP assemblies if applicable.
2. Copy [Game.example.props](Game.example.props) to `Game.local.props` beside [UnityGamesModifier.sln](UnityGamesModifier.sln). Set `GameDir` to the game directory containing the `MelonLoader` folder. Git ignores the local settings file.
3. For Mono, uncomment `UnityBackend` and `UnityManagedDir` in the copy and adjust the `*_Data` directory name. For IL2CPP, leave both lines commented out.
4. Open the solution in Visual Studio, select **Release** and press **Ctrl+Shift+B**. Alternatively, run the following command at the repository root.

```powershell
dotnet build UnityGamesModifier.sln -c Release
```

| Target | Build requirements | Output under each project |
| --- | --- | --- |
| IL2CPP | .NET SDK with the .NET 6 targeting pack, `MelonLoader\net6` and `MelonLoader\Il2CppAssemblies` | `bin\Release\net6.0` |
| Mono | .NET Framework 4.7.2 Developer Pack, `MelonLoader\net472` and `*_Data\Managed` | `bin\Release\net472` |

Copy `UnityGamesModifier.dll` from the `UnityGamesModifier` project and your mod DLL into the game's `Mods` folder. For a first run, use `ExampleMod.dll` from the `ExampleMod` project. Both DLLs must target the same backend.

<details>
<summary>Build from PowerShell without a local settings file</summary>

Use the first command for IL2CPP or the second for Mono. Substitute your own paths.

```powershell
dotnet build UnityGamesModifier.sln -c Release "-p:GameDir=D:\Games\MyGame"

dotnet build UnityGamesModifier.sln -c Release -p:UnityBackend=Mono `
  "-p:GameDir=D:\Games\MyGame" "-p:UnityManagedDir=D:\Games\MyGame\MyGame_Data\Managed"
```

[Unity.props](Unity.props) lists the required references. Use `-p:MelonDir=...` for a custom loader path. The game must provide the Audio, AssetBundle, ImageConversion, UnityWebRequest, UnityWebRequestAudio and uGUI modules. Available APIs vary between game builds.

</details>

## Find asset names

1. Install UGM and [ExampleMod](ExampleMod/Example.cs). Create an empty file named `UserData\ExampleMod\dump-names.flag`.
2. Open the target scene. The sample writes `audio-names.txt` and `texture-names.txt` to `UserData\ExampleMod`. The lists contain assets loaded when the scene initializes.
3. Save the names you need and remove the flag. Leaving it in place overwrites the lists each time a scene initializes.
4. To try the sample, edit the names in `Example.cs`, put `menu.wav` and `wall.png` in `UserData\ExampleMod`, rebuild and replace the example DLL in `Mods`. The sample skips missing files.

In the MelonLoader log, `[UGM] Loaded` means the file loaded successfully. `[UGM] Applied` indicates a matching target. If you see only `Loaded`, check the asset name and open the scene that uses it.

## API and limitations

Call [Modifier](UnityGamesModifier/Modifier.cs) on the Unity main thread. Replacement requests finish loading over subsequent frames.

| Member | Behavior |
| --- | --- |
| `ReplaceAudio(name, path)` | Swaps `AudioSource.clip` and keeps the playback position when it fits the new clip. |
| `ReplaceTexture(name, path, linear: false)` | Updates materials, `RawImage`, `Image.sprite` and `SpriteRenderer.sprite`. Use `linear: true` for data maps. |
| `RemoveAudio(name)` and `RemoveTexture(name)` | Cancel pending work and restore original references still controlled by the rule. Return `false` if there was no pending or active rule. |
| `GetLoadedAudioNames()` and `GetLoadedTextureNames()` | Return sorted arrays of distinct asset names. |
| `Refresh()` | Queue a scan for new objects without rereading files. |
| `RescanInterval` | Set the delay between periodic scans in seconds. Defaults to `5f`. Use `0f` to disable periodic scans. |

**Audio.** Start with 8-, 16-, 24- or 32-bit PCM WAV or 32-bit IEEE float WAV. MP3 and OGG require a working `DownloadHandlerAudioClip`, which some IL2CPP games strip. UGM does not intercept `PlayOneShot`, FMOD Studio or Wwise.

**Textures.** Use PNG or JPEG. The first matching texture supplies filtering and wrapping settings. Keep the original aspect ratio for sprites. UGM creates a rectangular mesh and skips packed sprites. It does not update `Image.overrideSprite` or individual `MaterialPropertyBlock` overrides.

**Reloading.** Call the replacement method again after editing a file. Each asset type has one shared rule per name. The last successful load wins. Removing a rule does not bring back an earlier mod's replacement.

**Errors.** Invalid paths, unsupported extensions and empty names raise exceptions during registration. Decode errors appear in the log and leave the previous working replacement in place.

## Spawn a model and add behavior

1. Import the model in Unity, configure its materials, scale and colliders, and save it as a prefab. Match the game's Unity version, build platform and rendering pipeline.
2. Copy [ExportModifierPrefab.cs](UnityEditor/ExportModifierPrefab.cs) to `Assets/Editor` in your Unity project. Select a prefab in the Project window, choose **Assets → Unity Games Modifier → Export prefab** and select a dedicated output folder. The exporter uses the active build target.
3. Put the resulting `robot.bundle` in `UserData\MyMod`. Copy the internal prefab path from the Unity Console.
4. Add `using UnityEngine;` at the top of the mod file and insert this code inside `MyMod`. Adjust the scene name, prefab path and world coordinates.

```csharp
private GameObject robot;

public override void OnSceneWasInitialized(int buildIndex, string sceneName)
{
    if (sceneName != "MainMenu" || robot) return;

    robot = Modifier.SpawnModel(
        @"MyMod\robot.bundle",
        "assets/models/robot.prefab",
        new Vector3(0f, 1f, 3f),
        Quaternion.identity,
        (obj, dt) => obj.transform.Rotate(0f, 45f * dt, 0f));
}
```

`SpawnModel` loads a prefab synchronously, returns a `GameObject` and caches the open bundle. The optional callback runs once per frame while the object is active. This example rotates it at 45 degrees per second. A callback exception is logged and disables that instance's callback. Call `UnityEngine.Object.Destroy(robot)` to remove the object.

Keep behavior in the mod's C# code. Import `.fbx`, `.obj` or `.blend` files into Unity before exporting. Changes are local and do not sync across players.

## Tests

```powershell
dotnet run --project Tests\UnityGamesModifier.Tests.csproj -c Release
```

The tests exercise the WAV decoder and managed code with in-memory substitutes for Unity objects. Verify playback, rendering and actual AssetBundle loading in the target game.
