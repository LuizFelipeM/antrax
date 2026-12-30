using Antrax.Protocol;

namespace Antrax.Rpc;

public static class RpcMethods
{
    public static readonly ushort[] ClientToServer =
    [
        16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39,
    ];

    public static readonly ushort[] ServerToClient =
    [
        48, 49, 50, 51, 52, 53, 54, 55, 56, 57, 58, 59, 60, 61, 62,
    ];

    public static bool IsKnown(RpcMethodId method)
    {
        var id = (ushort)method;
        return ClientToServer.Contains(id) || ServerToClient.Contains(id);
    }

    public static bool IsClientMethod(RpcMethodId method) => ClientToServer.Contains((ushort)method);

    public static bool IsServerMethod(RpcMethodId method) => ServerToClient.Contains((ushort)method);

    public static RpcMethodId FromMessage(ProtocolMessage message, bool push)
    {
        _ = push;
        return message.Type switch
        {
            MessageTypes.Join => RpcMethodId.Join,
            MessageTypes.Ping => RpcMethodId.Ping,
            MessageTypes.Session => RpcMethodId.Session,
            MessageTypes.Ready => RpcMethodId.Ready,
            MessageTypes.Unready => RpcMethodId.Unready,
            MessageTypes.Lobby => RpcMethodId.Lobby,
            MessageTypes.Phase when message.CanFight is null && message.Round is null => RpcMethodId.Phase,
            MessageTypes.Phase => RpcMethodId.PhaseState,
            MessageTypes.Timer when message.Timer is null => RpcMethodId.Timer,
            MessageTypes.Timer => RpcMethodId.TimerState,
            MessageTypes.Sides when message.Players is null && message.Swapped is null => RpcMethodId.Sides,
            MessageTypes.Sides => RpcMethodId.SidesState,
            MessageTypes.Score when message.ConquerScore is null && message.ProtectScore is null => RpcMethodId.Score,
            MessageTypes.Score => RpcMethodId.ScoreState,
            MessageTypes.Move => RpcMethodId.Move,
            MessageTypes.Aim => RpcMethodId.Aim,
            MessageTypes.Arena when message.Players is null => RpcMethodId.Arena,
            MessageTypes.Arena => RpcMethodId.ArenaState,
            MessageTypes.Character => RpcMethodId.Character,
            MessageTypes.Attack => RpcMethodId.Attack,
            MessageTypes.Skill => RpcMethodId.Skill,
            MessageTypes.Combat when message.Players is null => RpcMethodId.Combat,
            MessageTypes.Combat => RpcMethodId.CombatState,
            MessageTypes.Bomb when message.BombState is null => RpcMethodId.Bomb,
            MessageTypes.Bomb => RpcMethodId.BombState,
            MessageTypes.BombThrow => RpcMethodId.BombThrow,
            MessageTypes.BombPlant => RpcMethodId.BombPlant,
            MessageTypes.BombDefuse => RpcMethodId.BombDefuse,
            MessageTypes.CyberCredits when message.StorePlayers is null && message.CyberCredits is null => RpcMethodId.CyberCredits,
            MessageTypes.CyberCredits => RpcMethodId.CyberCreditsState,
            MessageTypes.Purchases when message.StorePlayers is null => RpcMethodId.Purchases,
            MessageTypes.Purchases => RpcMethodId.PurchasesState,
            MessageTypes.Items when message.StorePlayers is null && message.Catalog is null => RpcMethodId.Items,
            MessageTypes.Items => RpcMethodId.ItemsState,
            MessageTypes.JoinAck => RpcMethodId.JoinAck,
            MessageTypes.Pong => RpcMethodId.Pong,
            MessageTypes.SessionState => RpcMethodId.SessionState,
            MessageTypes.LobbyState => RpcMethodId.LobbyState,
            MessageTypes.Error => RpcMethodId.Refusal,
            _ => throw new InvalidDataException($"unknown type '{message.Type}'"),
        };
    }

    public static string ToMessageType(RpcMethodId method)
    {
        return method switch
        {
            RpcMethodId.Join => MessageTypes.Join,
            RpcMethodId.Ping => MessageTypes.Ping,
            RpcMethodId.Session => MessageTypes.Session,
            RpcMethodId.Ready => MessageTypes.Ready,
            RpcMethodId.Unready => MessageTypes.Unready,
            RpcMethodId.Lobby => MessageTypes.Lobby,
            RpcMethodId.Phase or RpcMethodId.PhaseState => MessageTypes.Phase,
            RpcMethodId.Timer or RpcMethodId.TimerState => MessageTypes.Timer,
            RpcMethodId.Sides or RpcMethodId.SidesState => MessageTypes.Sides,
            RpcMethodId.Score or RpcMethodId.ScoreState => MessageTypes.Score,
            RpcMethodId.Move => MessageTypes.Move,
            RpcMethodId.Aim => MessageTypes.Aim,
            RpcMethodId.Arena or RpcMethodId.ArenaState => MessageTypes.Arena,
            RpcMethodId.Character => MessageTypes.Character,
            RpcMethodId.Attack => MessageTypes.Attack,
            RpcMethodId.Skill => MessageTypes.Skill,
            RpcMethodId.Combat or RpcMethodId.CombatState => MessageTypes.Combat,
            RpcMethodId.Bomb or RpcMethodId.BombState => MessageTypes.Bomb,
            RpcMethodId.BombThrow => MessageTypes.BombThrow,
            RpcMethodId.BombPlant => MessageTypes.BombPlant,
            RpcMethodId.BombDefuse => MessageTypes.BombDefuse,
            RpcMethodId.CyberCredits or RpcMethodId.CyberCreditsState => MessageTypes.CyberCredits,
            RpcMethodId.Purchases or RpcMethodId.PurchasesState => MessageTypes.Purchases,
            RpcMethodId.Items or RpcMethodId.ItemsState => MessageTypes.Items,
            RpcMethodId.JoinAck => MessageTypes.JoinAck,
            RpcMethodId.Pong => MessageTypes.Pong,
            RpcMethodId.SessionState => MessageTypes.SessionState,
            RpcMethodId.LobbyState => MessageTypes.LobbyState,
            RpcMethodId.Refusal => MessageTypes.Error,
            _ => throw new InvalidDataException("unknown method id"),
        };
    }
}
