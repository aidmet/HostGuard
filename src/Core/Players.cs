using System.Collections.Generic;
using InnerNet;

namespace HostGuard.Core;

public static class Players
{
    public static PlayerControl? ByNetId(uint netId)
    {
        var all = PlayerControl.AllPlayerControls;
        for (var i = 0; i < all.Count; i++)
        {
            var pc = all[i];
            if (pc != null && pc.NetId == netId) return pc;
        }
        return null;
    }

    public static NetworkedPlayerInfo? InfoById(byte playerId) =>
        GameData.Instance != null ? GameData.Instance.GetPlayerById(playerId) : null;

    public static ClientData? Client(int clientId) =>
        AmongUsClient.Instance != null ? AmongUsClient.Instance.GetClient(clientId) : null;

    public static List<ClientData> RemoteClients()
    {
        var result = new List<ClientData>();
        var client = AmongUsClient.Instance;
        if (client == null) return result;

        var all = client.allClients;
        for (var i = 0; i < all.Count; i++)
        {
            var c = all[i];
            if (c != null && c.Id != client.ClientId) result.Add(c);
        }
        return result;
    }

    public static bool IsLocalClient(int clientId) =>
        AmongUsClient.Instance != null && AmongUsClient.Instance.ClientId == clientId;

    public static string Describe(int clientId)
    {
        var c = Client(clientId);
        return c == null ? $"client {clientId}" : $"{c.PlayerName} ({(string.IsNullOrEmpty(c.FriendCode) ? "no code" : c.FriendCode)})";
    }
}
