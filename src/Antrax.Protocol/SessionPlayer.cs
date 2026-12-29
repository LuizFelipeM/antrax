using System.Text.Json.Serialization;

namespace Antrax.Protocol;

public sealed class SessionPlayer
{
    [JsonPropertyName("playerId")]
    public int PlayerId { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("ready")]
    public bool? Ready { get; set; }

    [JsonPropertyName("side")]
    public string? Side { get; set; }

    [JsonPropertyName("canPlay")]
    public bool? CanPlay { get; set; }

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

    [JsonPropertyName("items")]
    public List<string>? Items { get; set; }
}
