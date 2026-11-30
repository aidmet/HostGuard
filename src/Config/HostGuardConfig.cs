using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace HostGuard.Config;

/// <summary>
/// What HostGuard does when a check fires. Every level above Off also blocks the offending action.
/// Ban removes the player for this lobby only; just bans you issue yourself are saved to bans.json.
/// </summary>
public enum DetectionAction
{
    Off,
    LogOnly,
    Strike,
    Kick,
    Ban,
}

public enum Check
{
    HostOnlyRpc,
    MeetingDuringLoad,
    ForgedReport,
    InvalidReport,
    MalformedRpc,
    UnknownRpc,
    SuspiciousRpc,
    RpcFlood,
    ChatFlood,
    ChatAdvertising,
    InstantChat,
    IllegalChat,
    BadName,
    NoFriendCode,
    RoleAbuse,
    TaskAbuse,
    KillCooldown,
    KillDistance,
    Movement,
    LobbyLocked,
}

public static class HostGuardConfig
{
    private static readonly Dictionary<Check, (DetectionAction Default, string Description)> CheckInfo = new()
    {
        [Check.HostOnlyRpc] = (DetectionAction.Kick, "A non-host sent an RPC only the host may send (SetName, SetColor, SetRole, SetTasks, SetStartCounter, SendChatNote, ...). Always a cheat."),
        [Check.MeetingDuringLoad] = (DetectionAction.Kick, "Report/meeting sent in the lobby or while the game is still loading (the 0/0 task-win exploit)."),
        [Check.ForgedReport] = (DetectionAction.Kick, "Reported a body that doesn't exist or a player who is alive."),
        [Check.InvalidReport] = (DetectionAction.Strike, "Report that can happen through lag (dead reporter, meeting in Hide and Seek)."),
        [Check.MalformedRpc] = (DetectionAction.Kick, "RPC payload could not be parsed."),
        [Check.UnknownRpc] = (DetectionAction.Kick, "RPC id that vanilla Among Us does not use (custom mods or cheat menus). Whitelist modded friends."),
        [Check.SuspiciousRpc] = (DetectionAction.LogOnly, "RPCs that are host-only in the game code but not yet confirmed live (BootFromVent)."),
        [Check.RpcFlood] = (DetectionAction.Kick, "Too many RPCs per second from one client."),
        [Check.ChatFlood] = (DetectionAction.Kick, "Too many chat messages in a short window."),
        [Check.ChatAdvertising] = (DetectionAction.Kick, "Chat contains an advertising pattern (links, invites)."),
        [Check.InstantChat] = (DetectionAction.Kick, "Chatted almost immediately after joining (bot behaviour)."),
        [Check.IllegalChat] = (DetectionAction.Strike, "Chat that the vanilla client can't send (too long, rich-text tags, alive player chatting mid-round)."),
        [Check.BadName] = (DetectionAction.Kick, "Name is empty, too long, contains rich-text/newlines, or matches a blocked word."),
        [Check.NoFriendCode] = (DetectionAction.LogOnly, "Player has no friend code."),
        [Check.RoleAbuse] = (DetectionAction.Kick, "Used an ability their role doesn't have (crewmate kill/vent, shapeshift without the role, ...)."),
        [Check.TaskAbuse] = (DetectionAction.Kick, "Completed a task they don't have, or an impostor completed a task."),
        [Check.KillCooldown] = (DetectionAction.Strike, "Kill attempt before the kill cooldown could have finished."),
        [Check.KillDistance] = (DetectionAction.Strike, "Kill attempt from further than the kill distance allows."),
        [Check.Movement] = (DetectionAction.LogOnly, "Teleport/speed detection. Lag causes false positives, so it only logs by default."),
        [Check.LobbyLocked] = (DetectionAction.Kick, "Player joined while the lobby is locked."),
    };

    private static readonly Dictionary<Check, ConfigEntry<DetectionAction>> Actions = new();

    public static ConfigEntry<KeyCode> MenuKey { get; private set; } = null!;
    public static ConfigEntry<bool> ShowNotifications { get; private set; } = null!;
    public static ConfigEntry<bool> ShowCommandsOnHost { get; private set; } = null!;
    public static ConfigEntry<bool> GreetJoiners { get; private set; } = null!;
    public static ConfigEntry<string> GreetMessage { get; private set; } = null!;
    public static ConfigEntry<int> GreetSlotsLeft { get; private set; } = null!;
    public static ConfigEntry<bool> AutoStart { get; private set; } = null!;
    public static ConfigEntry<int> AutoStartSlotsLeft { get; private set; } = null!;
    public static ConfigEntry<int> StrikesToKick { get; private set; } = null!;
    public static ConfigEntry<int> RpcFloodPerSecond { get; private set; } = null!;
    public static ConfigEntry<int> ChatFloodMessages { get; private set; } = null!;
    public static ConfigEntry<float> ChatFloodWindowSeconds { get; private set; } = null!;
    public static ConfigEntry<float> InstantChatSeconds { get; private set; } = null!;
    public static ConfigEntry<int> MaxNameLength { get; private set; } = null!;
    public static ConfigEntry<int> MaxChatLength { get; private set; } = null!;
    public static ConfigEntry<string> BlockedNameWords { get; private set; } = null!;
    public static ConfigEntry<string> AdvertisingPatterns { get; private set; } = null!;
    public static ConfigEntry<bool> AutoLockDuringCountdown { get; private set; } = null!;
    public static ConfigEntry<float> KillCooldownTolerance { get; private set; } = null!;
    public static ConfigEntry<float> KillDistanceTolerance { get; private set; } = null!;

    public static IEnumerable<Check> AllChecks => CheckInfo.Keys;

    public static void Bind(ConfigFile config)
    {
        foreach (var (check, info) in CheckInfo)
        {
            Actions[check] = config.Bind("Checks", check.ToString(), info.Default, info.Description);
        }

        MenuKey = config.Bind("General", "MenuKey", KeyCode.F3, "Key that opens the HostGuard menu.");
        ShowNotifications = config.Bind("General", "ShowNotifications", true, "Show a chat warning when HostGuard kicks or bans someone.");
        ShowCommandsOnHost = config.Bind("General", "ShowCommandsOnHost", true, "Show you the chat command list (privately) when you create a lobby.");
        GreetJoiners = config.Bind("Greeting", "GreetJoiners", false,
            "Post a message in public chat once the lobby is nearly full (once per lobby round).");
        GreetMessage = config.Bind("Greeting", "GreetMessage", "-= HostGuard by ElegantDog is protecting this lobby =-",
            "The message (max 100 characters). It appears as a chat message from you. Only letters, numbers, spaces and " +
            "? ! , . ' : ; ( ) / \\ % ^ & - = # are sent: anything else is removed, because the server disconnects you for " +
            "\"Hacking\" if your chat has characters a normal player can't type (like < or >).");
        GreetSlotsLeft = config.Bind("Greeting", "GreetSlotsLeft", 2,
            "Post the message when the lobby is this many players away from full (0 = only when completely full).");
        AutoStart = config.Bind("AutoStart", "AutoStart", false,
            "Start the game automatically when the lobby is nearly full: warn in chat, wait 10 seconds, then start the countdown. " +
            "While on, a countdown stopped by someone joining or leaving is restarted. /cancel stops it for this lobby round.");
        AutoStartSlotsLeft = config.Bind("AutoStart", "AutoStartSlotsLeft", 2,
            "Auto-start when the lobby is this many players away from full (0 = only when completely full).");
        StrikesToKick = config.Bind("General", "StrikesToKick", 3, "Strikes before a player is kicked.");

        RpcFloodPerSecond = config.Bind("Limits", "RpcFloodPerSecond", 40, "Max RPCs per second from one client.");
        ChatFloodMessages = config.Bind("Limits", "ChatFloodMessages", 5, "Max chat messages inside the flood window.");
        ChatFloodWindowSeconds = config.Bind("Limits", "ChatFloodWindowSeconds", 8f, "Length of the chat flood window in seconds.");
        InstantChatSeconds = config.Bind("Limits", "InstantChatSeconds", 1.5f, "Chatting sooner than this after joining counts as bot behaviour.");
        MaxNameLength = config.Bind("Limits", "MaxNameLength", 12, "Longest allowed player name.");
        MaxChatLength = config.Bind("Limits", "MaxChatLength", 120, "Longest allowed chat message.");
        KillCooldownTolerance = config.Bind("Limits", "KillCooldownTolerance", 1.5f, "Seconds of leeway on the kill cooldown check (latency).");
        KillDistanceTolerance = config.Bind("Limits", "KillDistanceTolerance", 1.5f, "Units of leeway on the kill distance check (latency).");

        BlockedNameWords = config.Bind("Filters", "BlockedNameWords", "", "Comma-separated words; names containing any of them fail the BadName check.");
        AdvertisingPatterns = config.Bind("Filters", "AdvertisingPatterns",
            "discord.gg,discord.com/invite,http://,https://,www.,.gg/,youtube.com,youtu.be,t.me/,tiktok.com",
            "Comma-separated patterns that count as advertising in chat.");

        AutoLockDuringCountdown = config.Bind("Lobby", "AutoLockDuringCountdown", true, "Kick anyone who joins during the start countdown.");
    }

    public static DetectionAction Action(Check check) => Actions[check].Value;

    public static void SetAction(Check check, DetectionAction action) => Actions[check].Value = action;

    public static string Describe(Check check) => CheckInfo[check].Description;

    public static string[] SplitList(ConfigEntry<string> entry) =>
        entry.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(s => s.Length > 0)
            .ToArray();
}
