namespace Antrax.Server;

internal sealed class PlayerIds
{
    private readonly object _gate = new();
    private int _next;

    public bool TryJoin(GameSession session, string name, out int playerId, out JoinAttempt attempt)
    {
        lock (_gate)
        {
            var candidate = _next + 1;
            attempt = session.TryJoin(candidate, name);
            if (attempt != JoinAttempt.Joined)
            {
                playerId = 0;
                return false;
            }

            _next = candidate;
            playerId = candidate;
            return true;
        }
    }

    public bool TryReconnect(GameSession session, string? reconnectToken, out int playerId, out JoinAttempt attempt)
    {
        lock (_gate)
        {
            return session.TryReconnect(reconnectToken, out playerId, out attempt);
        }
    }
}
