using Antrax.Protocol;

namespace Antrax.Server;

internal static class SnapshotMessages
{
    public static ProtocolMessage Arena(GameSession session, bool push)
    {
        var arena = session.ArenaSnapshot();
        return new ProtocolMessage
        {
            Type = MessageTypes.Arena,
            Phase = arena.Phase,
            CanFight = arena.CanFight,
            Players = arena.Players,
            Projectiles = arena.Projectiles,
            Push = push ? true : null,
            Tick = session.ArenaTick,
        };
    }

    public static ProtocolMessage Combat(GameSession session, bool push)
    {
        var combat = session.ArenaSnapshot();
        return new ProtocolMessage
        {
            Type = MessageTypes.Combat,
            Phase = combat.Phase,
            CanFight = combat.CanFight,
            Players = combat.Players,
            Projectiles = combat.Projectiles,
            RoundEndCause = combat.LastRoundEndCause,
            Side = combat.LastRoundWinner,
            Push = push ? true : null,
            Tick = session.ArenaTick,
        };
    }

    public static ProtocolMessage Bomb(GameSession session, bool push)
    {
        var bomb = session.BombSnapshot();
        bomb.Push = push ? true : null;
        bomb.Tick = session.ArenaTick;
        return bomb;
    }
}
