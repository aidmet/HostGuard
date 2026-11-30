using HostGuard.Config;
using HostGuard.Core;
using HostGuard.Moderation;
using InnerNet;

namespace HostGuard.Detection;

/// <summary>Checks every player as they join: ban list, lobby lock, name and friend code.</summary>
public static class JoinGuard
{
    public static void OnPlayerJoined(ClientData client)
    {
        if (!Session.Active || client == null || Players.IsLocalClient(client.Id)) return;

        Tracking.OnPlayerJoined(client.Id);

        if (Lists.IsWhitelisted(client))
        {
            Greeter.Queue(client.Id);
            return;
        }

        if (Lists.IsBanned(client))
        {
            DetectionLog.Add("BanList", Players.Describe(client.Id), "on the ban list", "ban");
            Punisher.Queue(client.Id, true, "on the HostGuard ban list");
            return;
        }

        if (IsLocked(out var why) && Punisher.Report(Check.LobbyLocked, client.Id, why)) return;

        var nameProblem = NameGuard.FindProblem(client.PlayerName);
        if (nameProblem != null && Punisher.Report(Check.BadName, client.Id, nameProblem)) return;

        if (string.IsNullOrEmpty(client.FriendCode))
        {
            Punisher.Report(Check.NoFriendCode, client.Id, "joined without a friend code");
        }

        Greeter.Queue(client.Id);
    }

    public static bool IsLocked(out string reason)
    {
        if (Lists.LobbyLocked)
        {
            reason = "joined while the lobby was locked";
            return true;
        }
        if (HostGuardConfig.AutoLockDuringCountdown.Value
            && GameStartManager.InstanceExists
            && GameStartManager.Instance.startState == GameStartManager.StartingStates.Countdown)
        {
            reason = "joined during the start countdown";
            return true;
        }
        reason = "";
        return false;
    }
}
