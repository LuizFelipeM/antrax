using Antrax.Protocol;

namespace Antrax.Client;

/// <summary>
/// Named methods and pinned delivery for the Godot node facade.
/// Method names match the current protocol types. Delivery matches the UDP RPC spec.
/// </summary>
internal static class AntraxRpcMethods
{
    public const int ServerPeerId = 1;

    public static bool IsClientMethod(string method)
    {
        return method is MessageTypes.Join
            or MessageTypes.Ping
            or MessageTypes.Session
            or MessageTypes.Ready
            or MessageTypes.Unready
            or MessageTypes.Lobby
            or MessageTypes.Phase
            or MessageTypes.Timer
            or MessageTypes.Sides
            or MessageTypes.Score
            or MessageTypes.Move
            or MessageTypes.Aim
            or MessageTypes.Arena
            or MessageTypes.Character
            or MessageTypes.Attack
            or MessageTypes.Skill
            or MessageTypes.Combat
            or MessageTypes.Bomb
            or MessageTypes.BombThrow
            or MessageTypes.BombPlant
            or MessageTypes.BombDefuse
            or MessageTypes.CyberCredits
            or MessageTypes.Purchases
            or MessageTypes.Items;
    }

    public static bool IsServerMethod(string method)
    {
        return method is MessageTypes.JoinAck
            or MessageTypes.Pong
            or MessageTypes.SessionState
            or MessageTypes.LobbyState
            or "phase_state"
            or "timer_state"
            or "sides_state"
            or "score_state"
            or MessageTypes.Arena
            or MessageTypes.Combat
            or MessageTypes.Bomb
            or MessageTypes.CyberCredits
            or MessageTypes.Purchases
            or MessageTypes.Items
            or MessageTypes.Error;
    }

    public static bool HasEmptyPayload(string method)
    {
        return method is MessageTypes.Session
            or MessageTypes.Ready
            or MessageTypes.Unready
            or MessageTypes.Lobby
            or MessageTypes.Phase
            or MessageTypes.Timer
            or MessageTypes.Sides
            or MessageTypes.Score
            or MessageTypes.Arena
            or MessageTypes.Combat
            or MessageTypes.Bomb
            or MessageTypes.BombThrow
            or MessageTypes.CyberCredits
            or MessageTypes.Items;
    }

    public static AntraxRpcDelivery DeliveryFor(string method)
    {
        return method is MessageTypes.Move or MessageTypes.Aim
            ? AntraxRpcDelivery.UnreliableOrdered
            : AntraxRpcDelivery.Reliable;
    }

    public static bool TryPinnedDelivery(string method, AntraxRpcDelivery? requested, out AntraxRpcDelivery delivery, out string? error)
    {
        delivery = DeliveryFor(method);
        error = null;
        if (requested is null || requested == delivery)
        {
            return true;
        }

        error = $"{method} must use {Name(delivery)}";
        return false;
    }

    public static string Name(AntraxRpcDelivery delivery)
    {
        return delivery switch
        {
            AntraxRpcDelivery.Reliable => "reliable",
            AntraxRpcDelivery.Unreliable => "unreliable",
            AntraxRpcDelivery.UnreliableOrdered => "unreliable ordered",
            _ => "unknown",
        };
    }
}
