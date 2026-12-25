using MelonLoader;

namespace UnityGamesModifier;

public sealed class ModifierMod : MelonMod
{
    public override void OnInitializeMelon() => Modifier.Refresh();

    public override void OnSceneWasInitialized(int buildIndex, string sceneName) => Modifier.Refresh();

    public override void OnUpdate() => Modifier.Update();

    public override void OnDeinitializeMelon() => Modifier.Shutdown();
}
