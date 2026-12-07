using System;
using System.Linq;
using HostGuard.Config;
using HostGuard.Core;
using HostGuard.Detection;
using HostGuard.Moderation;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HostGuard.UI;

/// <summary>Drives the per-frame logic and draws the F3 menu with Unity's immediate-mode GUI.</summary>
public class HostGuardBehaviour : MonoBehaviour
{
    private static readonly string[] Tabs = { "Players", "Detections", "Bans", "Whitelist", "Settings" };
    private static readonly DetectionAction[] ActionCycle = (DetectionAction[])Enum.GetValues(typeof(DetectionAction));

    private bool open;
    private int tab;
    private Vector2 scroll;
    private Rect window = new(40, 40, 720, 520);
    private string lastScene = "";

    public HostGuardBehaviour(IntPtr ptr) : base(ptr)
    {
    }

    private void Update()
    {
        try
        {
            Session.Update();
            Tracking.Update();
            MovementGuard.Update();
            Punisher.Update();
            ChatCommands.Update();
            Greeter.Update();
            AutoStarter.Update();
            ShowModStampOnMainMenu();
        }
        catch (Exception e)
        {
            HostGuardPlugin.Logger.LogError($"Update failed: {e}");
        }

        if (Input.GetKeyDown(HostGuardConfig.MenuKey.Value)) open = !open;
    }

    /// <summary>
    /// Innersloth's mod policy requires the mod stamp during all gameplay with a mod. The game's ModManager
    /// draws it once asked; it's asked again each time the main menu loads, the same way Reactor did it.
    /// </summary>
    private void ShowModStampOnMainMenu()
    {
        var scene = SceneManager.GetActiveScene().name;
        if (scene == lastScene) return;
        lastScene = scene;
        if (scene == "MainMenu" && ModManager.InstanceExists) ModManager.Instance.ShowModStamp();
    }

    private void OnGUI()
    {
        if (!open) return;

        GUI.Box(window, "");
        GUI.Box(window, "");
        GUILayout.BeginArea(new Rect(window.x + 10, window.y + 8, window.width - 20, window.height - 16));

        GUILayout.BeginHorizontal();
        GUILayout.Label($"<b>HostGuard {HostGuardPlugin.Version}</b>  -  {Session.StatusText}");
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Close", GUILayout.Width(70))) open = false;
        GUILayout.EndHorizontal();

        // GUILayout.Toolbar is stripped from this game's build, so draw the tabs as buttons.
        GUILayout.BeginHorizontal();
        for (var i = 0; i < Tabs.Length; i++)
        {
            if (GUILayout.Button(i == tab ? $"<b>[{Tabs[i]}]</b>" : Tabs[i]) && i != tab)
            {
                tab = i;
                scroll = Vector2.zero;
            }
        }
        GUILayout.EndHorizontal();

        scroll = GUILayout.BeginScrollView(scroll);
        switch (tab)
        {
            case 0: DrawPlayers(); break;
            case 1: DrawDetections(); break;
            case 2: DrawBans(); break;
            case 3: DrawWhitelist(); break;
            case 4: DrawSettings(); break;
        }
        GUILayout.EndScrollView();

        GUILayout.EndArea();
    }

    private static void DrawPlayers()
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label(Lists.LobbyLocked ? "Lobby is LOCKED" : "Lobby is open");
        if (GUILayout.Button(Lists.LobbyLocked ? "Unlock" : "Lock", GUILayout.Width(90))) Lists.LobbyLocked = !Lists.LobbyLocked;
        GUILayout.EndHorizontal();

        var clients = Players.RemoteClients();
        if (clients.Count == 0)
        {
            GUILayout.Label("No other players.");
            return;
        }

        foreach (var client in clients)
        {
            var whitelisted = Lists.IsWhitelisted(client);
            var code = string.IsNullOrEmpty(client.FriendCode) ? "no friend code" : client.FriendCode;
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{SafeText.Clean(client.PlayerName)}  <color=#999999>{SafeText.Clean(code)}  lvl {client.PlayerLevel + 1}  strikes {Punisher.StrikesFor(client.Id)}</color>{(whitelisted ? "  <color=#66cc66>WL</color>" : "")}");
            GUILayout.FlexibleSpace();
            GUI.enabled = Session.Active;
            if (GUILayout.Button("Kick", GUILayout.Width(60))) Punisher.Manual(client.Id, false, "kicked by host");
            if (GUILayout.Button("Ban", GUILayout.Width(60))) Punisher.Manual(client.Id, true, "banned by host");
            GUI.enabled = true;
            if (GUILayout.Button(whitelisted ? "Un-WL" : "Whitelist", GUILayout.Width(80)))
            {
                if (whitelisted) Lists.RemoveWhitelist(client);
                else Lists.AddWhitelist(client);
            }
            GUILayout.EndHorizontal();
        }
    }

    private static void DrawDetections()
    {
        if (DetectionLog.Entries.Count == 0)
        {
            GUILayout.Label("Nothing detected yet.");
            return;
        }
        foreach (var e in DetectionLog.Entries.AsEnumerable().Reverse())
        {
            GUILayout.Label($"<color=#999999>{e.Time:HH:mm:ss}</color> <b>{e.Category}</b> {e.Player}: {e.Detail} <color=#ffaa44>[{e.Outcome}]</color>");
        }
    }

    private static void DrawBans()
    {
        if (Lists.Bans.Count == 0)
        {
            GUILayout.Label("Ban list is empty.");
            return;
        }
        foreach (var entry in Lists.Bans.ToList())
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{SafeText.Clean(entry.Name)}  <color=#999999>{SafeText.Clean(entry.FriendCode)}  {entry.AddedUtc.ToLocalTime():yyyy-MM-dd}</color>  {SafeText.Clean(entry.Reason)}");
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Unban", GUILayout.Width(70))) Lists.RemoveBan(entry);
            GUILayout.EndHorizontal();
        }
    }

    private static void DrawWhitelist()
    {
        if (Lists.Whitelist.Count == 0)
        {
            GUILayout.Label("Whitelist is empty. Whitelist friends from the Players tab so checks never punish them.");
            return;
        }
        foreach (var entry in Lists.Whitelist.ToList())
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{SafeText.Clean(entry.Name)}  <color=#999999>{SafeText.Clean(entry.FriendCode)}</color>");
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Remove", GUILayout.Width(70))) Lists.RemoveWhitelist(entry);
            GUILayout.EndHorizontal();
        }
    }

    private static void DrawSettings()
    {
        GUILayout.Label("Click an action to cycle it: Off > LogOnly > Strike > Kick > Ban. Changes save to the config file.");
        foreach (var check in HostGuardConfig.AllChecks)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"<b>{check}</b>  <color=#999999>{HostGuardConfig.Describe(check)}</color>");
            var current = HostGuardConfig.Action(check);
            if (GUILayout.Button(current.ToString(), GUILayout.Width(80)))
            {
                var next = ActionCycle[(Array.IndexOf(ActionCycle, current) + 1) % ActionCycle.Length];
                HostGuardConfig.SetAction(check, next);
            }
            GUILayout.EndHorizontal();
        }

        GUILayout.Space(8);
        GUILayout.BeginHorizontal();
        GUILayout.Label($"Strikes before kick: {HostGuardConfig.StrikesToKick.Value}");
        if (GUILayout.Button("-", GUILayout.Width(30)) && HostGuardConfig.StrikesToKick.Value > 1) HostGuardConfig.StrikesToKick.Value--;
        if (GUILayout.Button("+", GUILayout.Width(30))) HostGuardConfig.StrikesToKick.Value++;
        GUILayout.EndHorizontal();

        HostGuardConfig.AutoLockDuringCountdown.Value =
            GUILayout.Toggle(HostGuardConfig.AutoLockDuringCountdown.Value, " Kick players who join during the start countdown");
        HostGuardConfig.ShowNotifications.Value =
            GUILayout.Toggle(HostGuardConfig.ShowNotifications.Value, " Show chat notifications for kicks and bans");
        HostGuardConfig.ShowCommandsOnHost.Value =
            GUILayout.Toggle(HostGuardConfig.ShowCommandsOnHost.Value, " Show me the chat command list when I create a lobby");
        HostGuardConfig.GreetJoiners.Value =
            GUILayout.Toggle(HostGuardConfig.GreetJoiners.Value, " Post \"" + SafeText.Clean(HostGuardConfig.GreetMessage.Value) + "\" in chat when the lobby is nearly full");
        GUILayout.BeginHorizontal();
        GUILayout.Label(HostGuardConfig.GreetSlotsLeft.Value == 0
            ? "     Post when the lobby is completely full"
            : $"     Post when {HostGuardConfig.GreetSlotsLeft.Value} slot(s) from full");
        if (GUILayout.Button("-", GUILayout.Width(30)) && HostGuardConfig.GreetSlotsLeft.Value > 0) HostGuardConfig.GreetSlotsLeft.Value--;
        if (GUILayout.Button("+", GUILayout.Width(30)) && HostGuardConfig.GreetSlotsLeft.Value < 10) HostGuardConfig.GreetSlotsLeft.Value++;
        GUILayout.EndHorizontal();

        HostGuardConfig.AutoStart.Value =
            GUILayout.Toggle(HostGuardConfig.AutoStart.Value, " Auto-start when the lobby is nearly full (10s warning, /cancel to stop)");
        GUILayout.BeginHorizontal();
        GUILayout.Label(HostGuardConfig.AutoStartSlotsLeft.Value == 0
            ? "     Auto-start when the lobby is completely full"
            : $"     Auto-start when {HostGuardConfig.AutoStartSlotsLeft.Value} slot(s) from full");
        if (GUILayout.Button("-", GUILayout.Width(30)) && HostGuardConfig.AutoStartSlotsLeft.Value > 0) HostGuardConfig.AutoStartSlotsLeft.Value--;
        if (GUILayout.Button("+", GUILayout.Width(30)) && HostGuardConfig.AutoStartSlotsLeft.Value < 10) HostGuardConfig.AutoStartSlotsLeft.Value++;
        GUILayout.EndHorizontal();
    }
}
