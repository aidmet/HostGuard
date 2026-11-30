using System.Collections.Generic;
using AmongUs.GameOptions;
using HostGuard.Config;
using HostGuard.Core;
using HostGuard.Moderation;
using UnityEngine;

namespace HostGuard.Detection;

/// <summary>Validates CheckMurder requests (clients ask the host to approve every kill).</summary>
public static class KillGuard
{
    private const float GameStartKillCooldown = 10f;
    private const float CheckMurderLinkSeconds = 3f;

    /// <summary>When each client last asked the host to approve a kill, to pair it with the MurderPlayer that follows.</summary>
    private static readonly Dictionary<int, float> LastCheckMurder = new();

    internal static void ResetGame() => LastCheckMurder.Clear();
    private static readonly float[] KillDistances = { 1f, 1.8f, 2.5f };

    public static bool ValidateCheckMurder(PlayerControl killer, int sender, uint targetNetId)
    {
        if (!ValidateKiller(killer, sender, "kill attempt")) return false;
        LastCheckMurder[sender] = Time.time;
        return CheckKill(killer, sender, targetNetId);
    }

    /// <summary>
    /// Vanilla killers send MurderPlayer themselves. If it follows the sender's own CheckMurder, that request
    /// was already checked; a MurderPlayer with no CheckMurder skipped the host and gets the full checks.
    /// </summary>
    public static bool ValidateMurderPlayer(PlayerControl killer, int sender, uint targetNetId)
    {
        if (!ValidateKiller(killer, sender, "MurderPlayer")) return false;

        if (LastCheckMurder.TryGetValue(sender, out var asked) && Time.time - asked <= CheckMurderLinkSeconds)
        {
            LastCheckMurder.Remove(sender);
            return true;
        }
        return CheckKill(killer, sender, targetNetId);
    }

    private static bool CheckKill(PlayerControl killer, int sender, uint targetNetId)
    {
        var target = Players.ByNetId(targetNetId);
        if (target == null || Tracking.InMeeting) return true; // Let vanilla reject it; this happens with lag.

        // Cooldown and distance are lag-sensitive: they add strikes but don't block, so a legit kill is never eaten.
        var options = GameOptionsManager.Instance?.CurrentGameOptions;
        if (options != null)
        {
            CheckCooldown(sender, options.GetFloat(FloatOptionNames.KillCooldown));
            CheckDistance(killer, target, sender, options.GetInt(Int32OptionNames.KillDistance));
        }
        return true;
    }

    /// <summary>The sender must be alive, in a game, and have a role with a kill button.</summary>
    public static bool ValidateKiller(PlayerControl killer, int sender, string what)
    {
        if (!Tracking.InGame)
        {
            return !Punisher.Report(Check.RoleAbuse, sender, $"{what} in the lobby");
        }
        var data = killer.Data;
        if (data == null || data.Role == null || data.IsDead || !data.Role.CanUseKillButton)
        {
            return !Punisher.Report(Check.RoleAbuse, sender, $"{what} as {data?.RoleType.ToString() ?? "unknown"}{(data != null && data.IsDead ? " (dead)" : "")}");
        }
        return true;
    }

    private static void CheckCooldown(int sender, float killCooldown)
    {
        var now = Time.time;
        var tolerance = HostGuardConfig.KillCooldownTolerance.Value;

        if (Tracking.CooldownResetTime >= 0f)
        {
            var resetCooldown = Tracking.CooldownResetWasGameStart ? GameStartKillCooldown : killCooldown;
            var sinceReset = now - Tracking.CooldownResetTime;
            if (sinceReset < resetCooldown - tolerance)
            {
                Punisher.Report(Check.KillCooldown, sender, $"kill {sinceReset:0.0}s after cooldown reset (needs {resetCooldown:0.#}s)");
                return;
            }
        }

        if (Tracking.LastKillTimes.TryGetValue(sender, out var lastKill))
        {
            var sinceKill = now - lastKill;
            if (sinceKill < killCooldown - tolerance)
            {
                Punisher.Report(Check.KillCooldown, sender, $"kill {sinceKill:0.0}s after last kill (cooldown {killCooldown:0.#}s)");
            }
        }
    }

    private static void CheckDistance(PlayerControl killer, PlayerControl target, int sender, int distanceSetting)
    {
        var allowed = KillDistances[Mathf.Clamp(distanceSetting, 0, KillDistances.Length - 1)] + HostGuardConfig.KillDistanceTolerance.Value;
        var distance = Vector2.Distance(killer.GetTruePosition(), target.GetTruePosition());
        if (distance > allowed)
        {
            Punisher.Report(Check.KillDistance, sender, $"kill from {distance:0.0} units (allowed {allowed:0.0})");
        }
    }

    public static void OnMurderResolved(PlayerControl killer, MurderResultFlags flags)
    {
        if (!Session.Active || killer == null) return;
        if ((flags & MurderResultFlags.Succeeded) != 0)
        {
            Tracking.LastKillTimes[killer.OwnerId] = Time.time;
        }
    }
}
