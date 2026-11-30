using System.Collections.Generic;
using AmongUs.GameOptions;
using HostGuard.Config;
using HostGuard.Core;
using HostGuard.Moderation;
using UnityEngine;

namespace HostGuard.Detection;

/// <summary>
/// Samples remote player positions and flags jumps no legal movement could cover. Network jitter
/// makes this the least reliable check, so it defaults to LogOnly.
/// </summary>
public static class MovementGuard
{
    private const float SampleInterval = 0.25f;
    private const float Slack = 3f;
    private const float SpeedMargin = 3f;

    private static readonly Dictionary<byte, Vector2> LastPositions = new();
    private static float nextSample;
    private static float lastSampleTime;

    internal static void ResetSession() => LastPositions.Clear();

    internal static void Update()
    {
        // Lobby movement is harmless and full of spawn teleports, so only games are checked.
        if (!Session.Active || !Tracking.InGame || HostGuardConfig.Action(Check.Movement) == DetectionAction.Off)
        {
            LastPositions.Clear();
            return;
        }

        var now = Time.time;
        if (now < nextSample) return;
        var dt = lastSampleTime > 0f ? Mathf.Min(now - lastSampleTime, 1f) : SampleInterval;
        nextSample = now + SampleInterval;
        lastSampleTime = now;

        var exempt = now < Tracking.MovementGraceUntil || Tracking.InMeeting || IntroCutscene.Instance != null;
        var speedMod = GameOptionsManager.Instance?.CurrentGameOptions?.GetFloat(FloatOptionNames.PlayerSpeedMod) ?? 1f;

        var all = PlayerControl.AllPlayerControls;
        for (var i = 0; i < all.Count; i++)
        {
            var pc = all[i];
            if (pc == null || pc.AmOwner || pc.Data == null || pc.Data.Disconnected) continue;

            Vector2 position = pc.transform.position;
            var id = pc.PlayerId;
            var hadLast = LastPositions.TryGetValue(id, out var last);
            LastPositions[id] = position;

            if (!hadLast || exempt || IsMovingLegitimately(pc)) continue;

            var physics = pc.MyPhysics;
            var baseSpeed = physics == null ? 2.5f : pc.Data.IsDead ? physics.GhostSpeed : physics.Speed;
            var allowed = baseSpeed * Mathf.Max(speedMod, 0.5f) * dt * SpeedMargin + Slack;
            var moved = Vector2.Distance(last, position);
            if (moved > allowed)
            {
                Punisher.Report(Check.Movement, pc.OwnerId, $"moved {moved:0.0} units in {dt:0.00}s (allowed {allowed:0.0})");
            }
        }
    }

    private static bool IsMovingLegitimately(PlayerControl pc) =>
        pc.inVent || pc.walkingToVent || pc.onLadder || pc.inMovingPlat || pc.shapeshifting;
}
