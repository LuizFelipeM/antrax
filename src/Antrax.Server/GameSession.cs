using Antrax.Protocol;

namespace Antrax.Server;

/// <summary>
/// One dedicated server process owns one lobby of currently joined players.
/// The lobby holds a full 3v3 roster of six joined clients and still holds
/// a two-client join. Empty places stay empty: snapshots list only clients
/// that have joined on an open connection. A seventh concurrent join is refused.
/// Sides stay unassigned until a match is about to start.
/// After a match starts, a join is accepted while fewer than six players
/// are connected and a side still has an open slot. That player is assigned
/// the side with fewer players, or a random open side on a tie.
/// A disconnect after match start removes that player. Remaining players keep their sides.
/// </summary>
public sealed class GameSession
{
    private readonly object _gate = new();
    private readonly Dictionary<int, LobbyPlayer> _players = new();
    private bool _matchStarted;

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

    public bool TryJoin(int playerId, string name)
    {
        lock (_gate)
        {
            if (_players.TryGetValue(playerId, out var existing))
            {
                existing.Name = name;
                return true;
            }

            if (_players.Count >= ProtocolDefaults.FullRosterSize)
            {
                return false;
            }

            var player = new LobbyPlayer(name);
            if (_matchStarted)
            {
                if (!TryAssignLateSideLocked(out var side))
                {
                    return false;
                }

                player.Side = side;
            }

            _players[playerId] = player;
            return true;
        }
    }

    public bool Remove(int playerId)
    {
        lock (_gate)
        {
            if (!_players.Remove(playerId))
            {
                return false;
            }

            if (_matchStarted)
            {
                return false;
            }

            var started = TryStartLocked();
            return started;
        }
    }

    public bool TrySetReady(int playerId, bool ready, out string? error, out bool started)
    {
        lock (_gate)
        {
            started = false;
            if (!_players.TryGetValue(playerId, out var player))
            {
                error = "join required before ready";
                return false;
            }

            if (_matchStarted)
            {
                error = "match already started";
                return false;
            }

            player.Ready = ready;
            started = TryStartLocked();
            error = null;
            return true;
        }
    }

    public List<SessionPlayer> Snapshot()
    {
        lock (_gate)
        {
            return _players
                .Select(pair => new SessionPlayer { PlayerId = pair.Key, Name = pair.Value.Name })
                .OrderBy(player => player.PlayerId)
                .ToList();
        }
    }

    public LobbySnapshot LobbySnapshot()
    {
        lock (_gate)
        {
            return new LobbySnapshot
            {
                Phase = _matchStarted ? LobbyPhases.Started : LobbyPhases.Lobby,
                Players = _players
                    .Select(pair => new SessionPlayer
                    {
                        PlayerId = pair.Key,
                        Name = pair.Value.Name,
                        Ready = pair.Value.Ready,
                        Side = pair.Value.Side,
                    })
                    .OrderBy(player => player.PlayerId)
                    .ToList(),
            };
        }
    }

    private bool TryStartLocked()
    {
        if (_matchStarted)
        {
            return false;
        }

        var count = _players.Count;
        if (count < ProtocolDefaults.MinPlayersToStart || count % 2 != 0)
        {
            return false;
        }

        if (_players.Values.Any(player => !player.Ready))
        {
            return false;
        }

        var ids = _players.Keys.ToArray();
        Random.Shared.Shuffle(ids);
        var half = ids.Length / 2;
        for (var i = 0; i < ids.Length; i++)
        {
            _players[ids[i]].Side = i < half ? LobbySides.Conquer : LobbySides.Protect;
        }

        _matchStarted = true;
        return true;
    }

    private bool TryAssignLateSideLocked(out string side)
    {
        var conquer = _players.Values.Count(player => player.Side == LobbySides.Conquer);
        var protect = _players.Values.Count(player => player.Side == LobbySides.Protect);
        var conquerOpen = conquer < ProtocolDefaults.MaxSlotsPerSide;
        var protectOpen = protect < ProtocolDefaults.MaxSlotsPerSide;
        if (!conquerOpen && !protectOpen)
        {
            side = "";
            return false;
        }

        if (conquer < protect && conquerOpen)
        {
            side = LobbySides.Conquer;
            return true;
        }

        if (protect < conquer && protectOpen)
        {
            side = LobbySides.Protect;
            return true;
        }

        if (conquerOpen && protectOpen)
        {
            side = Random.Shared.Next(2) == 0 ? LobbySides.Conquer : LobbySides.Protect;
            return true;
        }

        side = conquerOpen ? LobbySides.Conquer : LobbySides.Protect;
        return true;
    }

    private sealed class LobbyPlayer(string name)
    {
        public string Name { get; set; } = name;

        public bool Ready { get; set; }

        public string? Side { get; set; }
    }
}

public sealed class LobbySnapshot
{
    public required string Phase { get; init; }

    public required List<SessionPlayer> Players { get; init; }
}
