using System;
using System.Collections.Generic;
using System.IO;
using HostGuard.Config;
using HostGuard.Core;

namespace HostGuard.Moderation;

public record DetectionEntry(DateTime Time, string Category, string Player, string Detail, string Outcome);

/// <summary>Recent detections for the menu, mirrored to BepInEx/config/HostGuard/detections.log.</summary>
public static class DetectionLog
{
    private const int MaxEntries = 200;

    public static readonly List<DetectionEntry> Entries = new();

    private static string FilePath => Path.Combine(Lists.Folder, "detections.log");

    public static void Add(Check check, string player, string detail, string outcome) =>
        Add(check.ToString(), player, detail, outcome);

    public static void Add(string category, string player, string detail, string outcome)
    {
        // Player names and chat end up here; neutralise markup and line breaks before storing.
        var entry = new DetectionEntry(DateTime.Now, SafeText.Clean(category), SafeText.Clean(player), SafeText.Clean(detail), SafeText.Clean(outcome));
        Entries.Add(entry);
        if (Entries.Count > MaxEntries) Entries.RemoveAt(0);

        var line = $"[{entry.Time:yyyy-MM-dd HH:mm:ss}] {entry.Category} | {entry.Player} | {entry.Detail} | {entry.Outcome}";
        HostGuardPlugin.Logger.LogWarning(line);
        try
        {
            File.AppendAllText(FilePath, line + Environment.NewLine);
        }
        catch (Exception e)
        {
            HostGuardPlugin.Logger.LogError($"Could not write detection log: {e.Message}");
        }
    }
}
