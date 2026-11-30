using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using BepInEx;
using InnerNet;

namespace HostGuard.Moderation;

public class PlayerEntry
{
    public string Name { get; set; } = "";
    public string FriendCode { get; set; } = "";
    public string Puid { get; set; } = "";
    public string Reason { get; set; } = "";
    public DateTime AddedUtc { get; set; } = DateTime.UtcNow;

    public bool Matches(string? friendCode, string? puid) =>
        (!string.IsNullOrEmpty(FriendCode) && string.Equals(FriendCode, friendCode, StringComparison.OrdinalIgnoreCase))
        || (!string.IsNullOrEmpty(Puid) && string.Equals(Puid, puid, StringComparison.Ordinal));
}

/// <summary>Persistent ban list and whitelist, keyed by friend code and PUID (names are trivial to change).</summary>
public static class Lists
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string Folder => Path.Combine(Paths.ConfigPath, "HostGuard");
    private static string BansPath => Path.Combine(Folder, "bans.json");
    private static string WhitelistPath => Path.Combine(Folder, "whitelist.json");

    public static List<PlayerEntry> Bans { get; private set; } = new();
    public static List<PlayerEntry> Whitelist { get; private set; } = new();

    /// <summary>Manual lock from the menu or /lock; cleared when you leave the lobby.</summary>
    public static bool LobbyLocked { get; set; }

    public static void Load()
    {
        Directory.CreateDirectory(Folder);
        Bans = Read(BansPath);
        Whitelist = Read(WhitelistPath);
        HostGuardPlugin.Logger.LogInfo($"Loaded {Bans.Count} bans and {Whitelist.Count} whitelisted players.");
    }

    public static bool IsBanned(ClientData client) => Bans.Any(b => b.Matches(client.FriendCode, client.ProductUserId));

    public static bool IsWhitelisted(ClientData? client) =>
        client != null && Whitelist.Any(w => w.Matches(client.FriendCode, client.ProductUserId));

    public static bool CanIdentify(ClientData client) =>
        !string.IsNullOrEmpty(client.FriendCode) || !string.IsNullOrEmpty(client.ProductUserId);

    public static void AddBan(ClientData client, string reason)
    {
        if (!CanIdentify(client) || IsBanned(client)) return;
        Bans.Add(FromClient(client, reason));
        Save(BansPath, Bans);
    }

    public static bool RemoveBan(string friendCodeOrName)
    {
        var removed = Bans.RemoveAll(b =>
            string.Equals(b.FriendCode, friendCodeOrName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(b.Name, friendCodeOrName, StringComparison.OrdinalIgnoreCase));
        if (removed > 0) Save(BansPath, Bans);
        return removed > 0;
    }

    public static void RemoveBan(PlayerEntry entry)
    {
        if (Bans.Remove(entry)) Save(BansPath, Bans);
    }

    public static bool AddWhitelist(ClientData client)
    {
        if (!CanIdentify(client) || IsWhitelisted(client)) return false;
        Whitelist.Add(FromClient(client, "whitelisted"));
        Save(WhitelistPath, Whitelist);
        return true;
    }

    public static bool RemoveWhitelist(ClientData client)
    {
        var removed = Whitelist.RemoveAll(w => w.Matches(client.FriendCode, client.ProductUserId));
        if (removed > 0) Save(WhitelistPath, Whitelist);
        return removed > 0;
    }

    public static void RemoveWhitelist(PlayerEntry entry)
    {
        if (Whitelist.Remove(entry)) Save(WhitelistPath, Whitelist);
    }

    private static PlayerEntry FromClient(ClientData client, string reason) => new()
    {
        Name = client.PlayerName ?? "",
        FriendCode = client.FriendCode ?? "",
        Puid = client.ProductUserId ?? "",
        Reason = reason,
    };

    private static List<PlayerEntry> Read(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                return JsonSerializer.Deserialize<List<PlayerEntry>>(File.ReadAllText(path), JsonOptions) ?? new();
            }
        }
        catch (Exception e)
        {
            HostGuardPlugin.Logger.LogError($"Could not read {path}: {e.Message}. Starting with an empty list.");
        }
        return new();
    }

    private static void Save(string path, List<PlayerEntry> entries)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(path, JsonSerializer.Serialize(entries, JsonOptions));
        }
        catch (Exception e)
        {
            HostGuardPlugin.Logger.LogError($"Could not save {path}: {e.Message}");
        }
    }
}
