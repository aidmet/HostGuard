using System.Collections.Generic;
using HostGuard.Config;
using HostGuard.Core;

namespace HostGuard.Moderation;

/// <summary>
/// Turns detections into actions. Kicks and bans are queued and executed from Update so they never
/// run in the middle of the game's own RPC handling.
/// </summary>
public static class Punisher
{
    private static readonly Dictionary<int, int> Strikes = new();
    private static readonly Dictionary<int, (bool Ban, string Reason)> Pending = new();
    private static readonly HashSet<int> Removed = new();

    public static int StrikesFor(int clientId) => Strikes.TryGetValue(clientId, out var s) ? s : 0;

    /// <summary>True once a client is queued for removal; their further RPCs are dropped.</summary>
    public static bool IsBeingRemoved(int clientId) => Pending.ContainsKey(clientId) || Removed.Contains(clientId);

    /// <summary>Records a detection and applies the configured action. Returns true when the action should be blocked.</summary>
    public static bool Report(Check check, int clientId, string detail)
    {
        var action = HostGuardConfig.Action(check);
        if (action == DetectionAction.Off) return false;

        var client = Players.Client(clientId);
        var who = Players.Describe(clientId);

        if (Players.IsLocalClient(clientId) || client == null)
        {
            DetectionLog.Add(check, who, detail, "blocked (sender unknown)");
            return true;
        }
        if (Lists.IsWhitelisted(client))
        {
            DetectionLog.Add(check, who, detail, "blocked (whitelisted, not punished)");
            return true;
        }
        if (IsBeingRemoved(clientId))
        {
            return true;
        }

        switch (action)
        {
            case DetectionAction.LogOnly:
                DetectionLog.Add(check, who, detail, "logged");
                break;
            case DetectionAction.Strike:
                var strikes = StrikesFor(clientId) + 1;
                Strikes[clientId] = strikes;
                var limit = HostGuardConfig.StrikesToKick.Value;
                if (strikes >= limit)
                {
                    DetectionLog.Add(check, who, detail, $"strike {strikes}/{limit} -> kick");
                    Queue(clientId, false, $"{strikes} strikes (last: {check})");
                }
                else
                {
                    DetectionLog.Add(check, who, detail, $"strike {strikes}/{limit}");
                }
                break;
            case DetectionAction.Kick:
                DetectionLog.Add(check, who, detail, "kick");
                Queue(clientId, false, check.ToString());
                break;
            case DetectionAction.Ban:
                DetectionLog.Add(check, who, detail, "ban");
                Queue(clientId, true, check.ToString());
                break;
        }
        return true;
    }

    /// <summary>Manual kick/ban from the menu or a chat command. Skips the whitelist.</summary>
    public static void Manual(int clientId, bool ban, string reason)
    {
        if (Players.IsLocalClient(clientId)) return;
        DetectionLog.Add("Manual", Players.Describe(clientId), reason, ban ? "manual ban" : "manual kick");
        Queue(clientId, ban, reason);
    }

    public static void Queue(int clientId, bool ban, string reason)
    {
        if (Removed.Contains(clientId)) return;
        if (Pending.TryGetValue(clientId, out var existing) && (existing.Ban || !ban)) return;
        Pending[clientId] = (ban, reason);
    }

    internal static void Update()
    {
        if (Pending.Count == 0) return;
        if (!Session.Active)
        {
            Pending.Clear();
            return;
        }

        foreach (var (clientId, (ban, reason)) in new List<KeyValuePair<int, (bool, string)>>(Pending))
        {
            Pending.Remove(clientId);
            var client = Players.Client(clientId);
            if (client == null) continue;

            if (ban) Lists.AddBan(client, reason);
            Removed.Add(clientId);
            AmongUsClient.Instance.KickPlayer(clientId, ban);
            Notify($"{(ban ? "Banned" : "Kicked")} {client.PlayerName}: {reason}");
        }
    }

    internal static void ResetSession()
    {
        Strikes.Clear();
        Pending.Clear();
        Removed.Clear();
    }

    public static void Notify(string message)
    {
        HostGuardPlugin.Logger.LogInfo(message);
        if (!HostGuardConfig.ShowNotifications.Value) return;
        var chat = HudManager.InstanceExists ? HudManager.Instance.Chat : null;
        if (chat != null) chat.AddChatWarning($"[HostGuard] {message}");
    }
}
