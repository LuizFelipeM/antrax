using System.Text.Json.Serialization;

namespace Antrax.Protocol;

public sealed class ProtocolMessage
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = "";

    [JsonPropertyName("name")]
    public string? Name { get; set; }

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
}
