using System.Collections.Generic;
using AmongUs.GameOptions;
using InnerNet;
using UnityEngine;

namespace HostGuard.Core;

/// <summary>Per-lobby and per-game state the guards read: join times, game phase, kill/cooldown timestamps.</summary>
public static class Tracking
{
    private const float IntroFallbackSeconds = 20f;
    private const float PostIntroBufferSeconds = 2f;

    public static readonly Dictionary<int, float> JoinTimes = new();
    public static readonly Dictionary<int, float> LastKillTimes = new();

    public static float GameStartTime { get; private set; } = -1f;
    public static bool IntroDone { get; private set; }
    public static float IntroDoneTime { get; private set; } = -1f;
    public static float CooldownResetTime { get; private set; } = -1f;
    public static bool CooldownResetWasGameStart { get; private set; }
    public static float MovementGraceUntil { get; private set; }
    public static bool TaskWinBlockedThisGame { get; set; }

    private static bool introSeen;
    private static bool wasInMeeting;

    public static bool InGame =>
        AmongUsClient.Instance != null && AmongUsClient.Instance.GameState == InnerNetClient.GameStates.Started;

    public static bool InMeeting => MeetingHud.Instance != null || ExileController.Instance != null;

    public static bool IsHideAndSeek
    {
        get
        {
            var options = GameOptionsManager.Instance?.CurrentGameOptions;
            return options != null && options.GameMode is GameModes.HideNSeek or GameModes.SeekFools;
        }
    }

    public static bool TasksAssigned => GameData.Instance != null && GameData.Instance.TotalTasks > 0;

    /// <summary>True when the host's settings give crewmates no tasks at all, so TotalTasks == 0 is legitimate.</summary>
    public static bool NoTasksConfigured
    {
        get
        {
            var options = GameOptionsManager.Instance?.CurrentGameOptions;
            if (options == null) return false;
            return options.GetInt(Int32OptionNames.NumCommonTasks)
                 + options.GetInt(Int32OptionNames.NumShortTasks)
                 + options.GetInt(Int32OptionNames.NumLongTasks) == 0;
        }
    }

    /// <summary>
    /// Meetings are only legitimate once the ship exists, the intro has finished and tasks are handed out.
    /// Bots send a report during loading so the host's task check sees 0/0 and ends the game.
    /// </summary>
    public static bool ReadyForMeetings =>
        InGame
        && ShipStatus.Instance != null
        && IntroDone
        && Time.time - IntroDoneTime >= PostIntroBufferSeconds
        && (TasksAssigned || NoTasksConfigured);

    internal static void ResetSession()
    {
        JoinTimes.Clear();
        ResetGame();
    }

    private static void ResetGame()
    {
        LastKillTimes.Clear();
        Detection.KillGuard.ResetGame();
        GameStartTime = -1f;
        IntroDone = false;
        IntroDoneTime = -1f;
        CooldownResetTime = -1f;
        introSeen = false;
        wasInMeeting = false;
        TaskWinBlockedThisGame = false;
    }

    internal static void Update()
    {
        if (!InGame)
        {
            if (GameStartTime >= 0f) ResetGame();
            return;
        }

        var now = Time.time;
        if (GameStartTime < 0f) GameStartTime = now;

        if (!IntroDone)
        {
            // Players are teleported to their spawn points while the game loads.
            GrantMovementGrace(1f);
            if (IntroCutscene.Instance != null)
            {
                introSeen = true;
            }
            else if (introSeen || (TasksAssigned && now - GameStartTime > IntroFallbackSeconds))
            {
                IntroDone = true;
                IntroDoneTime = now;
                CooldownResetTime = now;
                CooldownResetWasGameStart = true;
                GrantMovementGrace(5f);
            }
        }

        var inMeeting = InMeeting;
        if (wasInMeeting && !inMeeting)
        {
            CooldownResetTime = now;
            CooldownResetWasGameStart = false;
            // Airship spawn selection and post-exile teleports happen after the meeting closes.
            GrantMovementGrace(15f);
        }
        if (inMeeting) GrantMovementGrace(3f);
        wasInMeeting = inMeeting;
    }

    public static void GrantMovementGrace(float seconds)
    {
        MovementGraceUntil = Mathf.Max(MovementGraceUntil, Time.time + seconds);
    }

    public static void OnPlayerJoined(int clientId)
    {
        JoinTimes[clientId] = Time.time;
    }

    public static float SecondsSinceJoin(int clientId) =>
        JoinTimes.TryGetValue(clientId, out var t) ? Time.time - t : float.MaxValue;
}
