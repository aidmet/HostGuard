using HarmonyLib;
using Hazel;
using HostGuard.Core;
using HostGuard.Detection;
using HostGuard.Moderation;
using InnerNet;

namespace HostGuard.Patches;

[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.HandleRpc))]
internal static class PlayerControlHandleRpcPatch
{
    public static bool Prefix(PlayerControl __instance, byte callId, MessageReader reader) =>
        RpcGuard.OnPlayerRpc(__instance, callId, reader);
}

[HarmonyPatch(typeof(PlayerPhysics), nameof(PlayerPhysics.HandleRpc))]
internal static class PlayerPhysicsHandleRpcPatch
{
    public static bool Prefix(PlayerPhysics __instance, byte callId, MessageReader reader) =>
        RpcGuard.OnPhysicsRpc(__instance, callId, reader);
}

/// <summary>
/// Meeting results are host-only: the game code only sends them from the host, and a live meeting on official
/// servers delivered none to the host. AddVote has no sender in the game at all.
/// </summary>
[HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.HandleRpc))]
internal static class MeetingHudHandleRpcPatch
{
    public static bool Prefix(byte callId)
    {
        if (!Session.Active) return true;
        switch ((RpcCalls)callId)
        {
            case RpcCalls.AddVote:
            case RpcCalls.CloseMeeting:
            case RpcCalls.VotingComplete:
            case RpcCalls.ClearVote:
                DetectionLog.Add(Config.Check.HostOnlyRpc, "unknown sender", $"meeting RPC {(RpcCalls)callId} sent to the host", "blocked");
                return false;
            default:
                return true;
        }
    }
}

[HarmonyPatch(typeof(NetworkedPlayerInfo), nameof(NetworkedPlayerInfo.HandleRpc))]
internal static class PlayerInfoHandleRpcPatch
{
    public static bool Prefix(byte callId)
    {
        if (!Session.Active || (RpcCalls)callId != RpcCalls.SetTasks) return true;
        DetectionLog.Add(Config.Check.HostOnlyRpc, "unknown sender", "SetTasks sent to the host", "blocked");
        return false;
    }
}

// Final gates on starting a meeting, in case a report reaches the host by another path.
[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.RpcStartMeeting))]
internal static class RpcStartMeetingPatch
{
    public static bool Prefix() => MeetingGuard.AllowMeetingStart("RpcStartMeeting");
}

[HarmonyPatch(typeof(ShipStatus), nameof(ShipStatus.StartMeeting))]
internal static class ShipStatusStartMeetingPatch
{
    public static bool Prefix() => MeetingGuard.AllowMeetingStart("ShipStatus.StartMeeting");
}

[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.MurderPlayer))]
internal static class MurderPlayerPatch
{
    public static void Postfix(PlayerControl __instance, MurderResultFlags resultFlags) =>
        KillGuard.OnMurderResolved(__instance, resultFlags);
}

[HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnPlayerJoined))]
internal static class OnPlayerJoinedPatch
{
    public static void Postfix(ClientData data)
    {
        AutoStarter.OnJoinOrLeave();
        JoinGuard.OnPlayerJoined(data);
    }
}

[HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnPlayerLeft))]
internal static class OnPlayerLeftPatch
{
    public static void Postfix() => AutoStarter.OnJoinOrLeave();
}
