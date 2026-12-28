using System.Text.Json.Serialization;

namespace Antrax.Protocol;

public sealed class ProjectileState
{
    [JsonPropertyName("projectileId")]
    public int ProjectileId { get; set; }

    [JsonPropertyName("ownerId")]
    public int OwnerId { get; set; }

    [JsonPropertyName("character")]
    public string? Character { get; set; }

    [JsonPropertyName("x")]
    public double X { get; set; }

    [JsonPropertyName("y")]
    public double Y { get; set; }
}
