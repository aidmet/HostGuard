using System;
using System.Collections.Generic;
using AmongUs.GameOptions;
using Hazel;
using HostGuard.Config;
using HostGuard.Core;
using HostGuard.Moderation;
using UnityEngine;

namespace HostGuard.Detection;

/// <summary>
/// Inspects RPCs the host receives. The host never receives its own RPCs, so anything arriving here
/// came from another client. Senders are attributed to the owner of the object the RPC targets.
/// </summary>
public static class RpcGuard
{
    /// <summary>
    /// Calls only the host sends; a client sending one is running a cheat. Checked against the game code
    /// (2026.9.29): SetName/SetColor come from the host's CheckName/CheckColor, SetRole/SetTasks from host-only
    /// role and task assignment, and SetInfected/Exiled/AddVote have no sender at all. SetStartCounter, SendChatNote
    /// StartMeeting and the meeting results were also confirmed in live public games (countdowns and meetings,
    /// none received).
    /// Ability results (MurderPlayer, Shapeshift, UseZipline, ...) are NOT here: in code only the host sends them,
    /// but on official servers they arrive at the host anyway (server authority), so they're validated by role.
    /// </summary>
    private static readonly HashSet<RpcCalls> HostOnly = new()
    {
        RpcCalls.SetInfected,
        RpcCalls.Exiled,
        RpcCalls.SetName,
        RpcCalls.SetColor,
        RpcCalls.SetTasks,
        RpcCalls.SetRole,
        RpcCalls.SetStartCounter,
        RpcCalls.SendChatNote,
        RpcCalls.StartMeeting,
        RpcCalls.CloseMeeting,
        RpcCalls.VotingComplete,
        RpcCalls.ClearVote,
        RpcCalls.AddVote,
    };

    /// <summary>
    /// Host-only in the game code, but not yet seen in a live game (the server might send it, like MurderPlayer),
    /// so it's logged rather than punished by default.
    /// </summary>
    private static readonly HashSet<RpcCalls> Suspicious = new()
    {
        RpcCalls.BootFromVent,
    };

    private static readonly Dictionary<int, Queue<float>> RecentRpcs = new();

    internal static void ResetSession() => RecentRpcs.Clear();

    public static bool OnPlayerRpc(PlayerControl pc, byte callId, MessageReader reader) =>
        Inspect(pc, callId, reader, false);

    public static bool OnPhysicsRpc(PlayerPhysics physics, byte callId, MessageReader reader) =>
        physics == null || Inspect(physics.myPlayer, callId, reader, true);

    /// <summary>Returns false to stop the host from processing the RPC.</summary>
    private static bool Inspect(PlayerControl? pc, byte callId, MessageReader reader, bool physics)
    {
        if (!Session.Active || pc == null) return true;

        var sender = pc.OwnerId;
        if (Players.IsLocalClient(sender))
        {
            // Someone sent an RPC on the host's own player object. We can't tell who, so just drop it.
            DetectionLog.Add(Check.HostOnlyRpc, "unknown sender", $"RPC {callId} sent on the host's player", "blocked");
            return false;
        }
        if (Punisher.IsBeingRemoved(sender)) return false;

        if (IsFlooding(sender))
        {
            return !Punisher.Report(Check.RpcFlood, sender, $"more than {HostGuardConfig.RpcFloodPerSecond.Value} RPCs/second");
        }

        if (!Enum.IsDefined(typeof(RpcCalls), callId))
        {
            return !Punisher.Report(Check.UnknownRpc, sender, $"unknown RPC id {callId}");
        }

        var call = (RpcCalls)callId;
        if (HostOnly.Contains(call))
        {
            return !Punisher.Report(Check.HostOnlyRpc, sender, $"sent host-only {call}");
        }
        if (Suspicious.Contains(call))
        {
            return !Punisher.Report(Check.SuspiciousRpc, sender, $"sent {call}");
        }

        var start = reader.Position;
        try
        {
            return physics ? ValidatePhysics(pc, sender, call, reader) : ValidatePlayer(pc, sender, call, reader);
        }
        catch (Exception e)
        {
            return !Punisher.Report(Check.MalformedRpc, sender, $"{call} could not be read ({e.GetType().Name})");
        }
        finally
        {
            reader.Position = start;
        }
    }

    private static bool ValidatePlayer(PlayerControl pc, int sender, RpcCalls call, MessageReader reader)
    {
        switch (call)
        {
            case RpcCalls.ReportDeadBody:
                return MeetingGuard.ValidateReport(pc, sender, reader.ReadByte());
            case RpcCalls.CheckMurder:
                return KillGuard.ValidateCheckMurder(pc, sender, reader.ReadPackedUInt32());
            case RpcCalls.UseZipline:
            case RpcCalls.TriggerSpores:
                return Tracking.InGame || !Punisher.Report(Check.RoleAbuse, sender, $"{call} in the lobby");
            case RpcCalls.MurderPlayer:
            {
                var targetNetId = reader.ReadPackedUInt32();
                // Flags are only read for the diagnostic log; never treat a missing field as malformed.
                var flags = reader.BytesRemaining >= 4 ? (MurderResultFlags)reader.ReadInt32() : MurderResultFlags.NULL;
                return KillGuard.ValidateMurderPlayer(pc, sender, targetNetId, flags);
            }
            case RpcCalls.SendChat:
                return ChatGuard.ValidateChat(pc, sender, reader.ReadString());
            case RpcCalls.SendQuickChat:
                return ChatGuard.ValidateQuickChat(pc, sender);
            case RpcCalls.CheckName:
                return NameGuard.ValidateName(sender, reader.ReadString());
            case RpcCalls.CheckColor:
                reader.ReadByte();
                return true;
            case RpcCalls.CompleteTask:
                return TaskGuard.ValidateCompleteTask(pc, sender, reader.ReadPackedUInt32());
            case RpcCalls.CheckShapeshift:
            case RpcCalls.Shapeshift:
            case RpcCalls.RejectShapeshift:
                return RequireRole(pc, sender, call, RoleTypes.Shapeshifter);
            case RpcCalls.CheckProtect:
            case RpcCalls.ProtectPlayer:
                return RequireRole(pc, sender, call, RoleTypes.GuardianAngel);
            case RpcCalls.CheckVanish:
            case RpcCalls.CheckAppear:
            case RpcCalls.StartVanish:
            case RpcCalls.StartAppear:
                return RequireRole(pc, sender, call, RoleTypes.Phantom);
            default:
                return true;
        }
    }

    private static bool ValidatePhysics(PlayerControl pc, int sender, RpcCalls call, MessageReader reader)
    {
        if (call != RpcCalls.EnterVent) return true;

        var ventId = reader.ReadPackedInt32();
        var data = pc.Data;
        if (!Tracking.InGame)
        {
            return !Punisher.Report(Check.RoleAbuse, sender, $"entered vent {ventId} in the lobby");
        }
        if (data == null || data.Role == null || data.IsDead || !data.Role.CanVent)
        {
            return !Punisher.Report(Check.RoleAbuse, sender, $"entered vent {ventId} as {data?.RoleType.ToString() ?? "unknown"}");
        }
        return true;
    }

    private static bool RequireRole(PlayerControl pc, int sender, RpcCalls call, RoleTypes role)
    {
        if (!Tracking.InGame)
        {
            return !Punisher.Report(Check.RoleAbuse, sender, $"{call} in the lobby");
        }
        var actual = pc.Data?.RoleType;
        if (actual != role)
        {
            return !Punisher.Report(Check.RoleAbuse, sender, $"{call} as {actual?.ToString() ?? "unknown"}");
        }
        return true;
    }

    private static bool IsFlooding(int sender)
    {
        if (!RecentRpcs.TryGetValue(sender, out var times))
        {
            times = new Queue<float>();
            RecentRpcs[sender] = times;
        }

        var now = Time.time;
        times.Enqueue(now);
        while (times.Count > 0 && now - times.Peek() > 1f) times.Dequeue();
        return times.Count > HostGuardConfig.RpcFloodPerSecond.Value;
    }
}
