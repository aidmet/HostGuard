using System.Text;
using System.Text.RegularExpressions;

namespace HostGuard.Core;

/// <summary>Helpers for player-supplied text (names, chat) before it is validated, logged or displayed.</summary>
public static class SafeText
{
    private const char LineSeparator = (char)0x2028;
    private const char ParagraphSeparator = (char)0x2029;
    private const char SafeOpen = (char)0x2039;  // single angle quote, looks like '<' but can't open a tag
    private const char SafeClose = (char)0x203A;

    /// <summary>Any tag-shaped sequence; TextMeshPro and IMGUI parse more tags than any list we could keep.</summary>
    private static readonly Regex Tag = new(@"<[^<>]*>", RegexOptions.Compiled);

    public static bool HasMarkup(string text) => Tag.IsMatch(text);

    /// <summary>Control characters, including Unicode line/paragraph separators.</summary>
    public static bool HasControlChars(string text)
    {
        foreach (var c in text)
        {
            if (IsControl(c)) return true;
        }
        return false;
    }

    /// <summary>Makes text safe to put in the log file, chat warnings and the rich-text menu.</summary>
    public static string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (IsControl(c)) sb.Append(' ');
            else if (c == '<') sb.Append(SafeOpen);
            else if (c == '>') sb.Append(SafeClose);
            else sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>
    /// Symbols the vanilla chat box lets players type (TextBoxTMP's allowed set, game 2026.9.29). The server
    /// disconnects a host for "Hacking" when its chat contains anything else (e.g. '&lt;' or '&gt;').
    /// </summary>
    private const string ChatSymbols = @"?!,.':;()/\%^&-=# ";

    /// <summary>Strips everything a vanilla player couldn't type, so HostGuard's own chat never looks modded.</summary>
    public static string ForChat(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' || ChatSymbols.IndexOf(c) >= 0) sb.Append(c);
        }
        return sb.ToString().Trim();
    }

    private static bool IsControl(char c) => char.IsControl(c) || c == LineSeparator || c == ParagraphSeparator;
}
