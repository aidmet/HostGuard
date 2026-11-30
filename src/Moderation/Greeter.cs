using System.Collections.Generic;
using Hazel;
using HostGuard.Config;
using HostGuard.Core;
using UnityEngine;

namespace HostGuard.Moderation;

/// <summary>
/// Optionally sends each new player a chat message that only they receive, announcing HostGuard.
/// It is sent as the host's own chat, targeted at one client, so it works for players without the mod.
/// </summary>
public static class Greeter
{
    /// <summary>Wait for the joiner to finish loading into the lobby so their chat can show the message.</summary>
    private const float JoinDelaySeconds = 3f;

    /// <summary>Space greetings out so a burst of joins doesn't look like chat spam to the server.</summary>
    private const float SecondsBetweenGreetings = 3.5f;

    private const int MaxChatLength = 100;

    private static readonly Queue<int> Waiting = new();
    private static float nextGreetingTime;

    public static void Queue(int clientId)
    {
        if (HostGuardConfig.GreetJoiners.Value && !Waiting.Contains(clientId)) Waiting.Enqueue(clientId);
    }

    internal static void ResetSession() => Waiting.Clear();

    internal static void Update()
    {
        if (Waiting.Count == 0 || Time.time < nextGreetingTime) return;
        if (!Session.Active || !HostGuardConfig.GreetJoiners.Value)
        {
            Waiting.Clear();
            return;
        }

        var clientId = Waiting.Peek();
        var client = Players.Client(clientId);
        if (client == null || Punisher.IsBeingRemoved(clientId))
        {
            Waiting.Dequeue();
            return;
        }
        if (client.Character == null || Tracking.SecondsSinceJoin(clientId) < JoinDelaySeconds) return;

        Waiting.Dequeue();
        Send(clientId, HostGuardConfig.GreetMessage.Value);
        nextGreetingTime = Time.time + SecondsBetweenGreetings;
    }

    private static void Send(int clientId, string message)
    {
        var host = PlayerControl.LocalPlayer;
        if (host == null || string.IsNullOrWhiteSpace(message)) return;
        if (message.Length > MaxChatLength) message = message[..MaxChatLength];

        var writer = AmongUsClient.Instance.StartRpcImmediately(host.NetId, (byte)RpcCalls.SendChat, SendOption.Reliable, clientId);
        writer.Write(message);
        AmongUsClient.Instance.FinishRpcImmediately(writer);
        HostGuardPlugin.Logger.LogInfo($"Greeted {Players.Describe(clientId)}");
    }
}
