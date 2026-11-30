using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using HostGuard.Config;
using HostGuard.Moderation;
using HostGuard.UI;
using Il2CppInterop.Runtime.Injection;
using Reactor;

namespace HostGuard;

[BepInPlugin(Id, Name, Version)]
[BepInProcess("Among Us.exe")]
[BepInDependency(ReactorPlugin.Id)]
public class HostGuardPlugin : BasePlugin
{
    public const string Id = "com.hostguard.amongus";
    public const string Name = "HostGuard";
    public const string Version = "0.1.0";

    internal static ManualLogSource Logger { get; private set; } = null!;

    public Harmony Harmony { get; } = new(Id);

    public override void Load()
    {
        Logger = Log;

        HostGuardConfig.Bind(Config);
        Lists.Load();

        if (!ClassInjector.IsTypeRegisteredInIl2Cpp<HostGuardBehaviour>())
        {
            ClassInjector.RegisterTypeInIl2Cpp<HostGuardBehaviour>();
        }
        AddComponent<HostGuardBehaviour>();

        Harmony.PatchAll();
        Log.LogInfo($"{Name} {Version} loaded. Press {HostGuardConfig.MenuKey.Value} in game to open the menu.");
    }
}
