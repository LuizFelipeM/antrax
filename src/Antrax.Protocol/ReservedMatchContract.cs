namespace Antrax.Protocol;

/// <summary>
/// Names and file ownership reserved for later feature work.
/// A later feature fills behavior against these names. It does not invent a
/// second loader, snapshot bag, or HUD shell. This type adds no game rules.
/// </summary>
public static class ReservedMatchContract
{
    public const string EconomyPlaytestFile = "playtest.json";

    public const string CharacterPlaytestFile = "playtest-numbers.json";

    public static readonly string[] ProtocolNames =
    [
        MessageTypes.Join,
        MessageTypes.JoinAck,
        MessageTypes.Ping,
        MessageTypes.Pong,
        MessageTypes.Session,
        MessageTypes.SessionState,
        MessageTypes.Ready,
        MessageTypes.Unready,
        MessageTypes.Lobby,
        MessageTypes.LobbyState,
        MessageTypes.Phase,
        MessageTypes.Timer,
        MessageTypes.Sides,
        MessageTypes.Score,
        MessageTypes.Move,
        MessageTypes.Aim,
        MessageTypes.Arena,
        MessageTypes.Character,
        MessageTypes.Attack,
        MessageTypes.Skill,
        MessageTypes.Combat,
        MessageTypes.Bomb,
        MessageTypes.BombThrow,
        MessageTypes.BombPlant,
        MessageTypes.BombDefuse,
        MessageTypes.CyberCredits,
        MessageTypes.Purchases,
        MessageTypes.Items,
        MessageTypes.Error,
    ];

    public static readonly string[] ArenaSnapshotFields =
    [
        "playerId",
        "name",
        "side",
        "onMap",
        "x",
        "y",
        "aimX",
        "aimY",
        "character",
        "health",
        "maxHealth",
        "alive",
        "cooldown",
        "attackCount",
        "skillRmb",
        "skillQ",
        "skillE",
        "skillSpace",
        "skillF",
        "charges",
        "shield",
        "items",
    ];

    public static readonly string[] StoreSnapshotFields =
    [
        "cyberCredits",
        "saveCredits",
        "saveBonus",
        "purchase",
        "item",
        "targetId",
        "canBuy",
        "itemSlots",
        "catalog",
        "storePlayers",
    ];

    public static readonly string[] HudSlots =
    [
        "score",
        "round",
        "timer",
        "role",
        "bomb",
        "skillBar",
        "itemRow",
        "store",
        "health",
        "feedback",
    ];

    public static readonly string[] ClientMessageTypes =
    [
        MessageTypes.Join,
        MessageTypes.Ping,
        MessageTypes.Session,
        MessageTypes.Ready,
        MessageTypes.Unready,
        MessageTypes.Lobby,
        MessageTypes.Phase,
        MessageTypes.Timer,
        MessageTypes.Sides,
        MessageTypes.Score,
        MessageTypes.Move,
        MessageTypes.Aim,
        MessageTypes.Arena,
        MessageTypes.Character,
        MessageTypes.Attack,
        MessageTypes.Skill,
        MessageTypes.Combat,
        MessageTypes.Bomb,
        MessageTypes.BombThrow,
        MessageTypes.BombPlant,
        MessageTypes.BombDefuse,
        MessageTypes.CyberCredits,
        MessageTypes.Purchases,
        MessageTypes.Items,
    ];
}
