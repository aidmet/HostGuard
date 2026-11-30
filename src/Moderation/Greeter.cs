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

    /// <summary>Keep HostGuard's chat messages apart so the host isn't rate-limited.</summary>
    public const float ChatSpacingSeconds = 3.5f;

    private static bool announcedThisRound;

    /// <summary>When HostGuard last posted in public chat, so its messages can be spaced out.</summary>
    public static float LastChatTime { get; set; } = -100f;

    internal static void ResetSession() => announcedThisRound = false;

    /// <summary>True while the greeting is due but not yet sent, so auto-start can let it go first.</summary>
    public static bool IsDue(int players) =>
        HostGuardConfig.GreetJoiners.Value && !announcedThisRound && players >= Threshold();

    private static int Threshold()
    {
        var options = GameOptionsManager.Instance?.CurrentGameOptions;
        var max = options != null ? options.GetInt(Int32OptionNames.MaxPlayers) : 15;
        return max - HostGuardConfig.GreetSlotsLeft.Value;
    }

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

        var players = client.allClients.Count;
        if (players < Threshold() || NewestJoinSeconds() < JoinDelaySeconds) return;
        if (Time.time < LastChatTime + ChatSpacingSeconds) return;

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
        message = SafeText.ForChat(message);
        if (host == null || message.Length == 0) return;
        if (message.Length > MaxChatLength) message = message[..MaxChatLength];

        host.RpcSendChat(message);
        LastChatTime = Time.time;
        HostGuardPlugin.Logger.LogInfo($"Announced HostGuard in chat ({players} players in lobby)");
    }
}
