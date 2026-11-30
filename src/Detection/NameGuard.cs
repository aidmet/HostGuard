using System;
using HostGuard.Config;
using HostGuard.Core;
using HostGuard.Moderation;

namespace HostGuard.Detection;

public static class NameGuard
{
    public static bool ValidateName(int sender, string? name)
    {
        var problem = FindProblem(name);
        return problem == null || !Punisher.Report(Check.BadName, sender, problem);
    }

    public static string? FindProblem(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "empty name";

        var shown = name.Length <= 30 ? name : name[..30] + "...";
        if (name.Length > HostGuardConfig.MaxNameLength.Value) return $"name too long ({name.Length}): \"{shown}\"";
        if (SafeText.HasMarkup(name) || SafeText.HasControlChars(name)) return $"markup or control characters in name: \"{shown}\"";

        foreach (var word in HostGuardConfig.SplitList(HostGuardConfig.BlockedNameWords))
        {
            if (name.Contains(word, StringComparison.OrdinalIgnoreCase)) return $"blocked word \"{word}\" in name \"{shown}\"";
        }
        return null;
    }
}
