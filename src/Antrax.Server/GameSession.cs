using System.Collections.Concurrent;
using Antrax.Protocol;

namespace Antrax.Server;

/// <summary>
/// One dedicated server process owns one session of currently joined players.
/// </summary>
public sealed class GameSession
{
    private readonly ConcurrentDictionary<int, string> _players = new();

    public void AddOrUpdate(int playerId, string name)
    {
        _players[playerId] = name;
    }

    public void Remove(int playerId)
    {
        _players.TryRemove(playerId, out _);
    }

    public List<SessionPlayer> Snapshot()
    {
        return _players
            .Select(pair => new SessionPlayer { PlayerId = pair.Key, Name = pair.Value })
            .OrderBy(player => player.PlayerId)
            .ToList();
    }
}
