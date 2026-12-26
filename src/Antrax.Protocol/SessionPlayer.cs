using System.Text.Json.Serialization;

namespace Antrax.Protocol;

public sealed class SessionPlayer
{
    [JsonPropertyName("playerId")]
    public int PlayerId { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }
}
