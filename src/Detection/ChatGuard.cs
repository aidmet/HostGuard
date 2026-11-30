using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using HostGuard.Config;
using HostGuard.Core;
using HostGuard.Moderation;
using UnityEngine;

namespace HostGuard.Detection;

public static class ChatGuard
{
    internal static readonly Regex RichText = new(
        @"<\s*/?\s*(color|size|b|i|u|s|sprite|voffset|pos|line-height|alpha|mark|font|link|material|quad|space|br|indent|align|rotate|cspace|mspace|noparse|nobr|sup|sub|width|margin|style|gradient)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Dictionary<int, Queue<float>> RecentMessages = new();

    internal static void ResetSession() => RecentMessages.Clear();

    public static bool ValidateChat(PlayerControl pc, int sender, string message)
    {
        if (!CommonChecks(pc, sender, "chat")) return false;

        message ??= "";
        if (message.Length > HostGuardConfig.MaxChatLength.Value)
        {
            return !Punisher.Report(Check.IllegalChat, sender, $"message of {message.Length} characters");
        }
        if (RichText.IsMatch(message) || message.Contains('\n') || message.Contains('\r'))
        {
            return !Punisher.Report(Check.IllegalChat, sender, $"rich text or line breaks: \"{Trim(message)}\"");
        }

        foreach (var pattern in HostGuardConfig.SplitList(HostGuardConfig.AdvertisingPatterns))
        {
            if (message.Contains(pattern, StringComparison.OrdinalIgnoreCase))
            {
                return !Punisher.Report(Check.ChatAdvertising, sender, $"\"{Trim(message)}\"");
            }
        }
        return true;
    }

    public static bool ValidateQuickChat(PlayerControl pc, int sender) => CommonChecks(pc, sender, "quick chat");

    private static bool CommonChecks(PlayerControl pc, int sender, string kind)
    {
        var sinceJoin = Tracking.SecondsSinceJoin(sender);
        if (sinceJoin < HostGuardConfig.InstantChatSeconds.Value)
        {
            return !Punisher.Report(Check.InstantChat, sender, $"{kind} {sinceJoin:0.00}s after joining");
        }

        if (IsFlooding(sender))
        {
            return !Punisher.Report(Check.ChatFlood, sender,
                $"more than {HostGuardConfig.ChatFloodMessages.Value} messages in {HostGuardConfig.ChatFloodWindowSeconds.Value:0.#}s");
        }

        // Alive players can only chat in the lobby or during meetings.
        if (Tracking.InGame && !Tracking.InMeeting && pc.Data != null && !pc.Data.IsDead)
        {
            return !Punisher.Report(Check.IllegalChat, sender, $"alive player used {kind} outside a meeting");
        }
        return true;
    }

    private static bool IsFlooding(int sender)
    {
        if (!RecentMessages.TryGetValue(sender, out var times))
        {
            times = new Queue<float>();
            RecentMessages[sender] = times;
        }

        var now = Time.time;
        times.Enqueue(now);
        while (times.Count > 0 && now - times.Peek() > HostGuardConfig.ChatFloodWindowSeconds.Value) times.Dequeue();
        return times.Count > HostGuardConfig.ChatFloodMessages.Value;
    }

    private static string Trim(string s) => s.Length <= 60 ? s : s[..60] + "...";
}
