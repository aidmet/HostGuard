using System;
using System.Collections.Generic;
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
        "/cancel - stop an auto-start for this round\n" +
        "<player> = name (spaces are fine), start of a name, or player id like #5. Press F3 for the menu.";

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
        var parts = text.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var command = parts[0].ToLowerInvariant();
        var args = parts.Length > 1 ? parts[1].Trim() : "";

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
                WithTarget(args, (client, reason) =>
                {
                    var ban = command == "/ban";
                    Punisher.Manual(client.Id, ban, string.IsNullOrWhiteSpace(reason) ? "removed by host" : reason);
                });
                return true;
            case "/unban":
                if (args.Length == 0) Reply("Usage: /unban <friend code or name>");
                else Reply(Lists.RemoveBan(args.Trim('"')) ? "Unbanned." : "No matching ban.");
                return true;
            case "/bans":
                Reply(Lists.Bans.Count == 0
                    ? "Ban list is empty."
                    : string.Join(" | ", Lists.Bans.TakeLast(10).Select(b => $"{b.Name} {b.FriendCode} ({b.Reason})")));
                return true;
            case "/wl":
                WithTarget(args, (client, _) => Reply(Lists.AddWhitelist(client) ? $"Whitelisted {client.PlayerName}." : $"{client.PlayerName} is already whitelisted or has no friend code."));
                return true;
            case "/unwl":
                WithTarget(args, (client, _) => Reply(Lists.RemoveWhitelist(client) ? $"Removed {client.PlayerName} from the whitelist." : $"{client.PlayerName} wasn't whitelisted."));
                return true;
            case "/lock":
                Lists.LobbyLocked = true;
                Reply("Lobby locked: new joiners will be kicked.");
                return true;
            case "/cancel":
                Reply(AutoStarter.Cancel() ? "Auto-start cancelled until the next lobby round." : "No auto-start is pending.");
                return true;
            case "/unlock":
                Lists.LobbyLocked = false;
                Reply("Lobby unlocked.");
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Finds the player named at the start of <paramref name="args"/> and passes them, plus any text after the
    /// name (the ban reason), to <paramref name="action"/>. Names can contain spaces, so every word-length is tried,
    /// most specific first: an exact name ("5 10 chad"), then a player id ("5" or "#5"), then the start of a name.
    /// A name in quotes is taken as-is.
    /// </summary>
    private static void WithTarget(string args, Action<ClientData, string> action)
    {
        if (!Session.Active)
        {
            Reply("HostGuard is inactive: you are not the host of this lobby.");
            return;
        }
        if (args.Length == 0)
        {
            Reply("Name a player (name, start of a name, or player id).");
            return;
        }

        var clients = Players.RemoteClients();
        if (args.StartsWith('"'))
        {
            var close = args.IndexOf('"', 1);
            var quoted = close < 0 ? args[1..] : args[1..close];
            var after = close < 0 ? "" : args[(close + 1)..].Trim();
            var found = clients.Where(c => SameName(c.PlayerName, quoted)).ToList();
            if (found.Count == 0) found = clients.Where(c => StartsWithName(c.PlayerName, quoted)).ToList();
            Resolve(quoted, found, after, action);
            return;
        }

        var words = args.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string Head(int n) => string.Join(' ', words.Take(n));
        string Tail(int n) => string.Join(' ', words.Skip(n));

        for (var n = words.Length; n >= 1; n--)
        {
            var exact = clients.Where(c => SameName(c.PlayerName, Head(n))).ToList();
            if (exact.Count > 0)
            {
                Resolve(Head(n), exact, Tail(n), action);
                return;
            }
        }

        // A bare number is only an id when it's the whole argument ("/kick 5 10" is the start of a name);
        // "#5" is always an id, so "/ban #5 reason" works.
        if ((words.Length == 1 || words[0].StartsWith('#')) && byte.TryParse(words[0].TrimStart('#'), out var playerId))
        {
            var byId = clients.Where(c => c.Character != null && c.Character.PlayerId == playerId).ToList();
            if (byId.Count > 0 || words[0].StartsWith('#'))
            {
                Resolve(words[0], byId, Tail(1), action);
                return;
            }
        }

        for (var n = words.Length; n >= 1; n--)
        {
            var partial = clients.Where(c => StartsWithName(c.PlayerName, Head(n))).ToList();
            if (partial.Count > 0)
            {
                Resolve(Head(n), partial, Tail(n), action);
                return;
            }
        }
        Reply($"No player matches \"{args}\".");
    }

    private static void Resolve(string query, List<ClientData> matches, string rest, Action<ClientData, string> action)
    {
        if (matches.Count == 0) Reply($"No player matches \"{query}\".");
        else if (matches.Count > 1) Reply($"\"{query}\" matches {string.Join(", ", matches.Select(c => c.PlayerName))}. Be more specific, or put the full name in quotes.");
        else action(matches[0], rest);
    }

    private static string Normalize(string? name) =>
        string.Join(' ', (name ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static bool SameName(string? name, string query) =>
        string.Equals(Normalize(name), Normalize(query), StringComparison.OrdinalIgnoreCase);

    private static bool StartsWithName(string? name, string query) =>
        Normalize(name).StartsWith(Normalize(query), StringComparison.OrdinalIgnoreCase);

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
