using HostGuard.Config;
using HostGuard.Core;
using HostGuard.Moderation;

namespace HostGuard.Detection;

/// <summary>
/// Blocks the "meeting during load" exploit: a report sent before tasks are assigned makes the
/// host's task check see 0/0 and end the game as a crewmate task win.
/// </summary>
public static class MeetingGuard
{
    private const byte EmergencyMeeting = byte.MaxValue;

    public static bool ValidateReport(PlayerControl reporter, int sender, byte targetId)
    {
        var what = targetId == EmergencyMeeting ? "emergency meeting" : $"report of player {targetId}";

        if (!Tracking.InGame)
        {
            return !Punisher.Report(Check.MeetingDuringLoad, sender, $"{what} in the lobby");
        }
        if (!Tracking.ReadyForMeetings)
        {
            return !Punisher.Report(Check.MeetingDuringLoad, sender, $"{what} while the game was still loading");
        }
        if (Tracking.IsHideAndSeek)
        {
            return !Punisher.Report(Check.InvalidReport, sender, $"{what} in Hide and Seek");
        }
        if (Tracking.InMeeting)
        {
            // Two people pressing report at once is normal; drop the second one quietly.
            return false;
        }
        if (reporter.Data == null || reporter.Data.IsDead)
        {
            return !Punisher.Report(Check.InvalidReport, sender, $"{what} by a dead player");
        }

        if (targetId != EmergencyMeeting)
        {
            var target = Players.InfoById(targetId);
            if (target == null)
            {
                return !Punisher.Report(Check.ForgedReport, sender, $"reported player {targetId}, who doesn't exist");
            }
            if (!target.IsDead)
            {
                return !Punisher.Report(Check.ForgedReport, sender, $"reported {target.PlayerName}, who is alive");
            }
        }
        return true;
    }

    /// <summary>Last line of defence for any path that starts a meeting on the host.</summary>
    public static bool AllowMeetingStart(string source)
    {
        if (!Session.Active || Tracking.ReadyForMeetings) return true;
        DetectionLog.Add(Check.MeetingDuringLoad, "unknown", $"{source} called before the game finished loading", "blocked");
        return false;
    }
}
