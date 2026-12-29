namespace Antrax.Protocol;

/// <summary>
/// Explicit join outcome. A refused join is distinct from a lost connection.
/// </summary>
public sealed class JoinResult
{
    public required bool Ok { get; init; }

    public int PlayerId { get; init; }

    public string? ReconnectToken { get; init; }

    public string? Error { get; init; }

    public bool ConnectionLost { get; init; }

    public static JoinResult Accepted(int playerId, string? reconnectToken = null)
    {
        return new JoinResult { Ok = true, PlayerId = playerId, ReconnectToken = reconnectToken };
    }

    public static JoinResult Refused(string? error)
    {
        return new JoinResult { Ok = false, Error = error };
    }

    public static JoinResult Lost()
    {
        return new JoinResult { Ok = false, ConnectionLost = true };
    }
}
