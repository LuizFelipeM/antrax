using Antrax.Protocol;

namespace Antrax.Server;

/// <summary>
/// One dedicated server process owns one session of currently joined players.
/// The session holds a full 3v3 roster of six joined clients and still holds
/// a two-client join. Empty places stay empty: the snapshot lists only clients
/// that have joined on an open connection. A seventh concurrent join is not
/// given a rule in this slice.
/// </summary>
public sealed class GameSession
{
    private readonly object _gate = new();
    private readonly Dictionary<int, string> _players = new();

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _players.Count;
            }
        }
    }

    public void AddOrUpdate(int playerId, string name)
    {
        lock (_gate)
        {
            _players[playerId] = name;
        }
    }

    public void Remove(int playerId)
    {
        lock (_gate)
        {
            _players.Remove(playerId);
        }
    }

    public List<SessionPlayer> Snapshot()
    {
        lock (_gate)
        {
            return _players
                .Select(pair => new SessionPlayer { PlayerId = pair.Key, Name = pair.Value })
                .OrderBy(player => player.PlayerId)
                .ToList();
        }
    }
}
