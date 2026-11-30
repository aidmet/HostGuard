using HostGuard.Config;
using HostGuard.Core;
using HostGuard.Moderation;

namespace HostGuard.Detection;

public static class TaskGuard
{
    public static bool ValidateCompleteTask(PlayerControl pc, int sender, uint taskId)
    {
        if (!Tracking.InGame)
        {
            return !Punisher.Report(Check.TaskAbuse, sender, $"completed task {taskId} in the lobby");
        }

        var data = pc.Data;
        if (data == null || data.Role == null) return true;

        if (data.Role.IsImpostor)
        {
            return !Punisher.Report(Check.TaskAbuse, sender, $"impostor completed task {taskId}");
        }

        var task = data.FindTaskById(taskId);
        if (task == null)
        {
            return !Punisher.Report(Check.TaskAbuse, sender, $"completed task {taskId}, which they don't have");
        }
        // A duplicate completion is harmless network noise; let vanilla ignore it.
        return true;
    }
}
