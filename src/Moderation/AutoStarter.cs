using AmongUs.GameOptions;
using HostGuard.Config;
using HostGuard.Core;
using InnerNet;
using UnityEngine;

namespace HostGuard.Moderation;

/// <summary>
/// Optionally starts the game when the lobby is nearly full: posts a warning in chat, waits, then presses
/// Start (GameStartManager.BeginGame). Vanilla cancels the countdown whenever someone joins or leaves, so while
/// enabled it restarts any countdown that stopped right after a join or leave. A countdown that stops with no
/// join or leave was cancelled by the host and stays cancelled until the next lobby round.
/// </summary>
public static class AutoStarter
{
    private const float WarningSeconds = 10f;
    private const float RestartDelaySeconds = 1.5f;

    /// <summary>A countdown that stops this soon after a join/leave was stopped by it, not by the host.</summary>
    private const float JoinLeaveWindowSeconds = 0.5f;
    private const float StartTimeoutSeconds = 3f;

    /// <summary>Keep chat messages apart so the host isn't rate-limited (the greeting may have just gone out).</summary>
    private const float ChatSpacingSeconds = 3.5f;

    private enum State
    {
        Idle,
        Warning,
        Starting,
        Counting,
        Done,
    }

    private static State state;
    private static float warningEndsAt;
    private static float startPressedAt;
    private static float restartAt = -1f;
    private static bool wasCounting;
    private static float lastJoinOrLeave = -100f;

    public static bool IsPending => state is State.Warning or State.Starting or State.Counting;

    /// <summary>Called on every player join and leave (vanilla stops the countdown on both).</summary>
    public static void OnJoinOrLeave() => lastJoinOrLeave = Time.time;

    internal static void ResetSession()
    {
        state = State.Idle;
        restartAt = -1f;
        wasCounting = false;
    }

    /// <summary>/cancel: stops a pending auto-start and doesn't try again until the next lobby round.</summary>
    public static bool Cancel()
    {
        if (!IsPending) return false;
        state = State.Done;
        if (GameStartManager.InstanceExists && GameStartManager.Instance.startState == GameStartManager.StartingStates.Countdown)
        {
            GameStartManager.Instance.ResetStartState();
        }
        restartAt = -1f;
        return true;
    }

    internal static void Update()
    {
        var client = AmongUsClient.Instance;
        if (client == null) return;

        // A new lobby round re-arms auto-start.
        if (client.GameState == InnerNetClient.GameStates.Started)
        {
            ResetSession();
            return;
        }

        if (!Session.Active || !HostGuardConfig.AutoStart.Value
            || client.GameState != InnerNetClient.GameStates.Joined || LobbyBehaviour.Instance == null
            || !GameStartManager.InstanceExists)
        {
            if (state != State.Done) state = State.Idle;
            return;
        }

        var manager = GameStartManager.Instance;
        var players = client.allClients.Count;
        var counting = manager.startState != GameStartManager.StartingStates.NotStarting;
        var now = Time.time;

        RestartIfInterrupted(manager, counting, now);
        wasCounting = counting;

        switch (state)
        {
            case State.Idle:
                if (players >= Threshold() && players >= manager.MinPlayers && !counting && now >= Greeter.LastChatTime + ChatSpacingSeconds)
                {
                    Say($"-= Game starting in {WarningSeconds:0} seconds =-");
                    warningEndsAt = now + WarningSeconds;
                    state = State.Warning;
                }
                break;
            case State.Warning:
                if (now >= warningEndsAt) PressStart(manager, now);
                break;
            case State.Starting:
                if (counting) state = State.Counting;
                else if (now - startPressedAt > StartTimeoutSeconds)
                {
                    HostGuardPlugin.Logger.LogWarning("Auto-start: the countdown didn't begin (not enough players?). Trying again next round.");
                    state = State.Done;
                }
                break;
        }
    }

    /// <summary>
    /// Vanilla resets the countdown on every join/leave. A countdown that stops right after one was interrupted,
    /// so start it again; one that stops with no join/leave was cancelled by the host, so leave it alone.
    /// Watching join/leave events (not the player count) also catches a join and a leave that cancel out.
    /// </summary>
    private static void RestartIfInterrupted(GameStartManager manager, bool counting, float now)
    {
        if (wasCounting && !counting && manager.startState == GameStartManager.StartingStates.NotStarting && state != State.Done)
        {
            if (now - lastJoinOrLeave <= JoinLeaveWindowSeconds)
            {
                restartAt = now + RestartDelaySeconds;
            }
            else
            {
                state = State.Done; // Host pressed cancel.
                restartAt = -1f;
                HostGuardPlugin.Logger.LogInfo("Countdown cancelled by the host; no auto-start until the next round.");
            }
        }
        if (counting) restartAt = -1f;

        if (restartAt >= 0f && now >= restartAt && !counting)
        {
            restartAt = -1f;
            if (AmongUsClient.Instance.allClients.Count >= manager.MinPlayers && state != State.Done)
            {
                HostGuardPlugin.Logger.LogInfo("Countdown interrupted by a join/leave; restarting it.");
                PressStart(manager, now);
            }
        }
    }

    private static void PressStart(GameStartManager manager, float now)
    {
        startPressedAt = now;
        state = State.Starting;
        manager.BeginGame();
    }

    private static int Threshold()
    {
        var options = GameOptionsManager.Instance?.CurrentGameOptions;
        var max = options != null ? options.GetInt(Int32OptionNames.MaxPlayers) : 15;
        return max - HostGuardConfig.AutoStartSlotsLeft.Value;
    }

    private static void Say(string message)
    {
        var host = PlayerControl.LocalPlayer;
        if (host != null) host.RpcSendChat(SafeText.ForChat(message));
        Greeter.LastChatTime = Time.time;
        HostGuardPlugin.Logger.LogInfo($"Auto-start: {message}");
    }
}
