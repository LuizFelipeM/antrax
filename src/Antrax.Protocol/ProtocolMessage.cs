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

    [JsonPropertyName("error")]
    public string? Error { get; set; }
}
