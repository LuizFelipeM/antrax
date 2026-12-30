namespace Antrax.Protocol;

public static class MessageTypes
{
    public const string Join = "join";
    public const string JoinAck = "join_ack";
    public const string Ping = "ping";
    public const string Pong = "pong";
    public const string Session = "session";
    public const string SessionState = "session_state";
    public const string Ready = "ready";
    public const string Unready = "unready";
    public const string Lobby = "lobby";
    public const string LobbyState = "lobby_state";
    public const string Phase = "phase";
    public const string Timer = "timer";
    public const string Sides = "sides";
    public const string Score = "score";
    public const string Move = "move";
    public const string Aim = "aim";
    public const string Arena = "arena";
    public const string Character = "character";
    public const string Attack = "attack";
    public const string Skill = "skill";
    public const string Combat = "combat";
    public const string Bomb = "bomb";
    public const string BombThrow = "bomb_throw";
    public const string BombPlant = "bomb_plant";
    public const string BombDefuse = "bomb_defuse";
    public const string CyberCredits = "cyber credits";
    public const string Purchases = "purchases";
    public const string Items = "items";
    public const string Error = "error";

    public static bool IsPushedSnapshot(ProtocolMessage message)
    {
        return message.Push == true
            && message.Type is Arena or Combat or Bomb;
    }
}
