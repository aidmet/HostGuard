using AmongUs.GameOptions;
using HostGuard.Config;
using HostGuard.Core;
using InnerNet;
using UnityEngine;

namespace HostGuard.Moderation;

/// <summary>
/// Optionally announces HostGuard in public chat once the lobby is nearly full, once per lobby round
/// (it re-arms after each game). Live testing showed chat targeted at a single player never arrived on
/// official servers, so one public message is used instead of a private greeting per joiner.
/// </summary>
public static class Greeter
{
    /// <summary>Give the player who tipped the lobby over the threshold time to load in and see the message.</summary>
    private const float JoinDelaySeconds = 3f;

    private const int MaxChatLength = 100;

    private static bool announcedThisRound;

    internal static void ResetSession() => announcedThisRound = false;

    internal static void Update()
    {
        var client = AmongUsClient.Instance;
        if (client == null) return;

        // Re-arm once a game starts, so the next lobby round gets its own announcement.
        if (client.GameState == InnerNetClient.GameStates.Started)
        {
            announcedThisRound = false;
            return;
        }

        if (announcedThisRound || !Session.Active || !HostGuardConfig.GreetJoiners.Value) return;
        if (client.GameState != InnerNetClient.GameStates.Joined || LobbyBehaviour.Instance == null) return;

        var options = GameOptionsManager.Instance?.CurrentGameOptions;
        if (options == null) return;

        var threshold = options.GetInt(Int32OptionNames.MaxPlayers) - HostGuardConfig.GreetSlotsLeft.Value;
        var players = client.allClients.Count;
        if (players < threshold || NewestJoinSeconds() < JoinDelaySeconds) return;

        announcedThisRound = true;
        Send(HostGuardConfig.GreetMessage.Value, players);
    }

    private static float NewestJoinSeconds()
    {
        var newest = float.MaxValue;
        foreach (var c in Players.RemoteClients())
        {
            newest = Mathf.Min(newest, Tracking.SecondsSinceJoin(c.Id));
        }
        return newest;
    }

    private static void Send(string message, int players)
    {
        var host = PlayerControl.LocalPlayer;
        if (host == null || string.IsNullOrWhiteSpace(message)) return;
        if (message.Length > MaxChatLength) message = message[..MaxChatLength];

        host.RpcSendChat(message);
        HostGuardPlugin.Logger.LogInfo($"Announced HostGuard in chat ({players} players in lobby)");
    }
}
