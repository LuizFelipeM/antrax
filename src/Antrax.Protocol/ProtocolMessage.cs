using System.Text.Json.Serialization;

namespace Antrax.Protocol;

public sealed class ProtocolMessage
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "";

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("joinCode")]
    public string? JoinCode { get; set; }

    [JsonPropertyName("reconnectToken")]
    public string? ReconnectToken { get; set; }

    [JsonPropertyName("ok")]
    public bool? Ok { get; set; }

    [JsonPropertyName("playerId")]
    public int? PlayerId { get; set; }

    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("players")]
    public List<SessionPlayer>? Players { get; set; }

    [JsonPropertyName("phase")]
    public string? Phase { get; set; }

    [JsonPropertyName("ready")]
    public bool? Ready { get; set; }

    [JsonPropertyName("side")]
    public string? Side { get; set; }

    [JsonPropertyName("error")]
    public string? Error { get; set; }

    [JsonPropertyName("timer")]
    public int? Timer { get; set; }

    [JsonPropertyName("conquerScore")]
    public int? ConquerScore { get; set; }

    [JsonPropertyName("protectScore")]
    public int? ProtectScore { get; set; }

    [JsonPropertyName("canFight")]
    public bool? CanFight { get; set; }

    [JsonPropertyName("round")]
    public int? Round { get; set; }

    [JsonPropertyName("swapped")]
    public bool? Swapped { get; set; }

    [JsonPropertyName("w")]
    public bool? W { get; set; }

    [JsonPropertyName("a")]
    public bool? A { get; set; }

    [JsonPropertyName("s")]
    public bool? S { get; set; }

    [JsonPropertyName("d")]
    public bool? D { get; set; }

    [JsonPropertyName("x")]
    public double? X { get; set; }

    [JsonPropertyName("y")]
    public double? Y { get; set; }

    [JsonPropertyName("aimX")]
    public double? AimX { get; set; }

    [JsonPropertyName("aimY")]
    public double? AimY { get; set; }

    [JsonPropertyName("onMap")]
    public bool? OnMap { get; set; }

    [JsonPropertyName("character")]
    public string? Character { get; set; }

    [JsonPropertyName("health")]
    public int? Health { get; set; }

    [JsonPropertyName("maxHealth")]
    public int? MaxHealth { get; set; }

    [JsonPropertyName("alive")]
    public bool? Alive { get; set; }

    [JsonPropertyName("cooldown")]
    public double? Cooldown { get; set; }

    [JsonPropertyName("attackCount")]
    public int? AttackCount { get; set; }

    [JsonPropertyName("damage")]
    public int? Damage { get; set; }

    [JsonPropertyName("slot")]
    public string? Slot { get; set; }

    [JsonPropertyName("projectiles")]
    public List<ProjectileState>? Projectiles { get; set; }

    [JsonPropertyName("roundEndCause")]
    public string? RoundEndCause { get; set; }

    [JsonPropertyName("held")]
    public bool? Held { get; set; }

    [JsonPropertyName("bombState")]
    public string? BombState { get; set; }

    [JsonPropertyName("carrierId")]
    public int? CarrierId { get; set; }

    [JsonPropertyName("siteId")]
    public string? SiteId { get; set; }

    [JsonPropertyName("bombAction")]
    public string? BombAction { get; set; }

    [JsonPropertyName("actorId")]
    public int? ActorId { get; set; }

    [JsonPropertyName("progressMs")]
    public int? ProgressMs { get; set; }

    [JsonPropertyName("secureMs")]
    public int? SecureMs { get; set; }

    /// <summary>
    /// True when the server pushed this snapshot on its tick.
    /// Request/reply readers skip these messages.
    /// </summary>
    [JsonPropertyName("push")]
    public bool? Push { get; set; }

    /// <summary>
    /// Server arena tick that produced this snapshot. Late ticks are ignored.
    /// </summary>
    [JsonPropertyName("tick")]
    public int? Tick { get; set; }

    [JsonPropertyName("cyberCredits")]
    public int? CyberCredits { get; set; }

    [JsonPropertyName("saveCredits")]
    public int? SaveCredits { get; set; }

    [JsonPropertyName("saveBonus")]
    public int? SaveBonus { get; set; }

    [JsonPropertyName("purchase")]
    public string? Purchase { get; set; }

    [JsonPropertyName("item")]
    public string? Item { get; set; }

    [JsonPropertyName("targetId")]
    public int? TargetId { get; set; }

    [JsonPropertyName("canBuy")]
    public bool? CanBuy { get; set; }

    [JsonPropertyName("itemSlots")]
    public int? ItemSlots { get; set; }

    [JsonPropertyName("catalog")]
    public List<CatalogEntry>? Catalog { get; set; }

    [JsonPropertyName("storePlayers")]
    public List<StorePlayer>? StorePlayers { get; set; }
}
