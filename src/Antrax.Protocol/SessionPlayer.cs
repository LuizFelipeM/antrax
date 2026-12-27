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
}
