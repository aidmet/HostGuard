using System;
using System.Linq;
using HarmonyLib;
using HostGuard.Config;
using HostGuard.Core;
using InnerNet;
using UnityEngine;

namespace HostGuard.Moderation;

/// <summary>Host-only chat commands. They are handled locally and never sent to other players.</summary>
public static class ChatCommands
{
    private const float WelcomeDelaySeconds = 2f;

    private const string Help =
        "HostGuard is protecting your lobby. Commands (only you can see these):\n" +
        "/hg - show this list\n" +
        "/status - HostGuard state, lock, ban/whitelist counts\n" +
        "/kick <player> - kick a player\n" +
        "/ban <player> [reason] - ban and remember them\n" +
        "/unban <code or name> - remove a ban\n" +
        "/bans - show recent bans\n" +
        "/wl <player> - whitelist (never auto-punished)\n" +
        "/unwl <player> - remove from whitelist\n" +
        "/lock, /unlock - kick anyone who joins\n" +
        "<player> = name, start of a name, or player id. Press F3 for the menu.";

    private static float welcomeAt = -1f;

    /// <summary>Shows the command list to the host shortly after they create a lobby, once the chat exists.</summary>
    public static void QueueWelcome()
    {
        if (HostGuardConfig.ShowCommandsOnHost.Value) welcomeAt = Time.time + WelcomeDelaySeconds;
    }

    internal static void Update()
    {
        if (welcomeAt < 0f || Time.time < welcomeAt) return;
        if (!Session.Active)
        {
            welcomeAt = -1f;
            return;
        }
        if (!HudManager.InstanceExists || HudManager.Instance.Chat == null) return;

        welcomeAt = -1f;
        Reply(Help);
    }

    /// <summary>Returns true if the text was a HostGuard command and must not be sent.</summary>
    public static bool TryHandle(string text)
    {
        var parts = text.Trim().Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        var command = parts[0].ToLowerInvariant();
        var arg = parts.Length > 1 ? parts[1] : "";
        var rest = parts.Length > 2 ? parts[2] : "";

        switch (command)
        {
            case "/hg":
            case "/hostguard":
                Reply(Help);
                return true;
            case "/status":
                Reply($"{Session.StatusText}. Lobby {(Lists.LobbyLocked ? "locked" : "unlocked")}. {Lists.Bans.Count} bans, {Lists.Whitelist.Count} whitelisted.");
                return true;
            case "/kick":
            case "/ban":
                WithTarget(arg, client =>
                {
                    var ban = command == "/ban";
                    Punisher.Manual(client.Id, ban, string.IsNullOrWhiteSpace(rest) ? "removed by host" : rest);
                });
                return true;
            case "/unban":
                if (string.IsNullOrWhiteSpace(arg)) Reply("Usage: /unban <friend code or name>");
                else Reply(Lists.RemoveBan(text.Trim()[command.Length..].Trim()) ? "Unbanned." : "No matching ban.");
                return true;
            case "/bans":
                Reply(Lists.Bans.Count == 0
                    ? "Ban list is empty."
                    : string.Join(" | ", Lists.Bans.TakeLast(10).Select(b => $"{b.Name} {b.FriendCode} ({b.Reason})")));
                return true;
            case "/wl":
                WithTarget(arg, client => Reply(Lists.AddWhitelist(client) ? $"Whitelisted {client.PlayerName}." : $"{client.PlayerName} is already whitelisted or has no friend code."));
                return true;
            case "/unwl":
                WithTarget(arg, client => Reply(Lists.RemoveWhitelist(client) ? $"Removed {client.PlayerName} from the whitelist." : $"{client.PlayerName} wasn't whitelisted."));
                return true;
            case "/lock":
                Lists.LobbyLocked = true;
                Reply("Lobby locked: new joiners will be kicked.");
                return true;
            case "/unlock":
                Lists.LobbyLocked = false;
                Reply("Lobby unlocked.");
                return true;
            default:
                return false;
        }
    }

    private static void WithTarget(string query, Action<ClientData> action)
    {
        if (!Session.Active)
        {
            Reply("HostGuard is inactive: you are not the host of this lobby.");
            return;
        }
        if (string.IsNullOrWhiteSpace(query))
        {
            Reply("Name a player (name, start of a name, or player id).");
            return;
        }

        var matches = Players.RemoteClients()
            .Where(c => Matches(c, query))
            .ToList();
        var exact = matches.Where(c => string.Equals(c.PlayerName, query, StringComparison.OrdinalIgnoreCase)).ToList();
        if (exact.Count == 1) matches = exact;

        if (matches.Count == 0) Reply($"No player matches \"{query}\".");
        else if (matches.Count > 1) Reply($"\"{query}\" matches {string.Join(", ", matches.Select(c => c.PlayerName))}. Be more specific.");
        else action(matches[0]);
    }

    private static bool Matches(ClientData client, string query)
    {
        if (byte.TryParse(query.TrimStart('#'), out var playerId) && client.Character != null && client.Character.PlayerId == playerId)
        {
            return true;
        }
        return client.PlayerName != null && client.PlayerName.StartsWith(query, StringComparison.OrdinalIgnoreCase);
    }

    public static void Reply(string message)
    {
        var chat = HudManager.InstanceExists ? HudManager.Instance.Chat : null;
        if (chat != null) chat.AddChatWarning($"[HostGuard] {SafeText.Clean(message)}");
        HostGuardPlugin.Logger.LogInfo(message);
    }
}

[HarmonyPatch(typeof(ChatController), nameof(ChatController.SendChat))]
internal static class SendChatCommandPatch
{
    public static bool Prefix(ChatController __instance)
    {
        var field = __instance.freeChatField;
        var text = field != null ? field.Text : null;
        if (string.IsNullOrWhiteSpace(text) || !text.TrimStart().StartsWith('/')) return true;
        if (!ChatCommands.TryHandle(text)) return true;

        field!.Clear();
        return false;
    }
}
