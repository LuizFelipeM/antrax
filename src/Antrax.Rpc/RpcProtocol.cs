namespace Antrax.Rpc;

public static class RpcProtocol
{
    public static ReadOnlySpan<byte> Magic => "ANRX"u8;

    public const ushort Version = 3;
    public const int PrefixSize = 8;
    public const int MaxFrameSize = 1400;
    public const int ClientHelloPadSize = 512;
    public const int MaxBuildIdBytes = 64;
    public const int NonceSize = 16;
    public const int CookieSize = 32;
    public const int AesNonceSize = 12;
    public const int AesTagSize = 16;
    public const int AesKeySize = 32;
    public const int FingerprintSize = 32;
    public const int MaxPendingAuth = 32;
    public const int AuthTimeoutMilliseconds = 3000;
    public const int CookieWindowSeconds = 30;
    public const int MaxNameBytes = 16;
    public const int MaxJoinCodeBytes = 64;
    public const int MaxReconnectTokenBytes = 64;
    public const int MaxProbeIdBytes = 64;
    public const int MaxRefusalBytes = 128;
    public const int MaxPlayers = 6;
    public const int MaxProjectiles = 32;
    public const int MaxCatalogItems = 32;
    public const int MaxItemSlots = 8;
}

public enum RpcPacketKind : byte
{
    ClientHello = 1,
    Cookie = 2,
    ServerHello = 3,
    AuthRefuse = 4,
    AuthFinish = 5,
    AuthOk = 6,
    Rpc = 7,
    Disconnect = 8,
}

public enum RpcDelivery : byte
{
    Reliable = 1,
    Unreliable = 2,
    UnreliableOrdered = 3,
}

public enum RpcChannel : byte
{
    Control = 0,
    Intent = 1,
    Snapshot = 2,
}

public enum RpcMethodId : ushort
{
    Join = 16,
    Ping = 17,
    Session = 18,
    Ready = 19,
    Unready = 20,
    Lobby = 21,
    Phase = 22,
    Timer = 23,
    Sides = 24,
    Score = 25,
    Move = 26,
    Aim = 27,
    Arena = 28,
    Character = 29,
    Attack = 30,
    Skill = 31,
    Combat = 32,
    Bomb = 33,
    BombThrow = 34,
    BombPlant = 35,
    BombDefuse = 36,
    CyberCredits = 37,
    Purchases = 38,
    Items = 39,
    JoinAck = 48,
    Pong = 49,
    SessionState = 50,
    LobbyState = 51,
    PhaseState = 52,
    TimerState = 53,
    SidesState = 54,
    ScoreState = 55,
    ArenaState = 56,
    CombatState = 57,
    BombState = 58,
    Refusal = 59,
    CyberCreditsState = 60,
    PurchasesState = 61,
    ItemsState = 62,
}

public static class RpcAuthReasons
{
    public const string UnsupportedProtocolVersion = "unsupported protocol version";
    public const string AuthFailed = "auth failed";
    public const string FingerprintMismatch = "fingerprint mismatch";
}
