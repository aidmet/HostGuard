using HarmonyLib;
using HostGuard.Core;
using HostGuard.Moderation;

namespace HostGuard.Patches;

/// <summary>
/// The second half of the 0/0 fix: even if a meeting slips through during loading, a task win
/// can't be declared unless real tasks exist and are all done.
/// </summary>
[HarmonyPatch(typeof(GameManager), nameof(GameManager.CheckEndGameViaTasks))]
internal static class CheckEndGameViaTasksPatch
{
    public static bool Prefix(ref bool __result)
    {
        if (!Session.Active || Tracking.TasksAssigned) return true;
        __result = false;
        return false;
    }
}

[HarmonyPatch(typeof(GameManager), nameof(GameManager.RpcEndGame))]
internal static class RpcEndGamePatch
{
    public static bool Prefix(GameOverReason endReason)
    {
        if (!Session.Active || endReason != GameOverReason.CrewmatesByTask) return true;

        var data = GameData.Instance;
        var legit = data != null && data.TotalTasks > 0 && data.CompletedTasks >= data.TotalTasks && Tracking.IntroDone;
        if (legit) return true;

        if (!Tracking.TaskWinBlockedThisGame)
        {
            Tracking.TaskWinBlockedThisGame = true;
            var tasks = data == null ? "no game data" : $"{data.CompletedTasks}/{data.TotalTasks} tasks";
            DetectionLog.Add("FakeTaskWin", "game", $"blocked a crewmate task win with {tasks}", "blocked");
            Punisher.Notify("Blocked a fake task win (0/0 tasks exploit).");
        }
        return false;
    }
}
