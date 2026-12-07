using InnerNet;

namespace HostGuard.Core;

/// <summary>
/// Decides whether HostGuard is active. It only runs in lobbies you created: if you join
/// someone else's lobby it stays off until you leave, even if host migrates to you.
/// </summary>
public static class Session
{
    private static bool decided;
    private static bool createdLobby;

    public static bool InLobbySession => decided;

    public static bool Active =>
        decided && createdLobby
        && AmongUsClient.Instance != null
        && AmongUsClient.Instance.AmHost
        && AmongUsClient.Instance.NetworkMode != NetworkModes.FreePlay;

    public static string StatusText
    {
        get
        {
            if (!decided) return "Not in a lobby";
            if (!createdLobby) return "Inactive: you joined someone else's lobby";
            if (AmongUsClient.Instance != null && AmongUsClient.Instance.NetworkMode == NetworkModes.FreePlay) return "Inactive: freeplay";
            return Active ? "Active: protecting your lobby" : "Inactive: you are no longer host";
        }
    }

    internal static void Update()
    {
        var client = AmongUsClient.Instance;
        if (client == null || client.GameState == InnerNetClient.GameStates.NotJoined)
        {
            if (decided)
            {
                decided = false;
                createdLobby = false;
                ResetAll();
                HostGuardPlugin.Logger.LogInfo("Left lobby; HostGuard session reset.");
            }
            return;
        }

        // AmHost can read true for a moment while joining someone else's lobby, before the game has
        // learned who the host is. Once our own player has spawned, the host is known for certain.
        if (!decided && PlayerControl.LocalPlayer != null)
        {
            decided = true;
            createdLobby = client.AmHost;
            ResetAll();
            if (createdLobby)
            {
                HostGuardPlugin.Logger.LogInfo("Hosting a lobby; HostGuard active.");
                Moderation.ChatCommands.QueueWelcome();
            }
            else
            {
                HostGuardPlugin.Logger.LogInfo("Joined another host's lobby; HostGuard inactive until you leave.");
            }
        }
    }

    private static void ResetAll()
    {
        Tracking.ResetSession();
        Moderation.Punisher.ResetSession();
        Detection.RpcGuard.ResetSession();
        Detection.ChatGuard.ResetSession();
        Detection.MovementGuard.ResetSession();
        Moderation.Greeter.ResetSession();
        Moderation.AutoStarter.ResetSession();
        Moderation.Lists.LobbyLocked = false;
    }
}
