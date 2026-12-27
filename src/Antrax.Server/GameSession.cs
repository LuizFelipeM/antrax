using Antrax.Protocol;

namespace Antrax.Server;

/// <summary>
/// One dedicated server process owns one session of currently joined players.
/// The lobby holds a full 3v3 roster of six joined clients and still holds
/// a two-client join. Empty places stay empty. A seventh concurrent join is refused.
/// Display names must be unique. Player ids are not reused.
/// After lobby start the server runs match start, live rounds, round end,
/// intermission, match end, and return to lobby.
/// </summary>
public sealed class GameSession
{
    private readonly object _gate = new();
    private readonly Dictionary<int, MatchPlayer> _players = new();
    private string _phase = MatchPhases.Lobby;
    private DateTime? _phaseEndsAt;
    private int _roundsPlayed;
    private int _conquerTeamWins;
    private int _protectTeamWins;
    private bool _sidesSwapped;
    private bool _bombPlanted;
    private string? _lastRoundWinner;
    private string? _lastRoundEndCause;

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

    public bool MatchInProgress
    {
        get
        {
            lock (_gate)
            {
                return MatchPhases.IsMatchInProgress(_phase);
            }
        }
    }

    public JoinAttempt TryJoin(int playerId, string name)
    {
        lock (_gate)
        {
            if (_players.ContainsKey(playerId))
            {
                return JoinAttempt.AlreadyJoined;
            }

            if (_players.Count >= ProtocolDefaults.FullRosterSize)
            {
                return JoinAttempt.Full;
            }

            if (_players.Values.Any(player => string.Equals(player.Name, name, StringComparison.Ordinal)))
            {
                return JoinAttempt.NameTaken;
            }

            var player = new MatchPlayer(name);
            if (MatchPhases.IsMatchInProgress(_phase))
            {
                if (!TryAssignLateSideLocked(out var side))
                {
                    return JoinAttempt.Full;
                }

                player.Side = side;
                player.Team = TeamForCurrentSideLocked(side);
                player.CanPlay = false;
            }

            _players[playerId] = player;
            return JoinAttempt.Joined;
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

            if (_players.Count == 0)
            {
                ResetToLobbyLocked();
                return false;
            }

            if (MatchPhases.IsMatchInProgress(_phase))
            {
                return false;
            }

            return TryStartLocked();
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

            if (!MatchPhases.AllowsReadyChange(_phase))
            {
                error = "cannot change ready during a live round";
                return false;
            }

            player.Ready = ready;
            if (_phase == MatchPhases.Lobby)
            {
                started = TryStartLocked();
            }

            error = null;
            return true;
        }
    }

    public void Advance(DateTime utcNow)
    {
        lock (_gate)
        {
            AdvanceLocked(utcNow);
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
                Phase = MatchPhases.IsMatchInProgress(_phase) ? LobbyPhases.Started : LobbyPhases.Lobby,
                Players = SnapshotPlayersLocked(),
            };
        }
    }

    public PhaseSnapshot PhaseSnapshot(DateTime utcNow)
    {
        lock (_gate)
        {
            AdvanceLocked(utcNow);
            return new PhaseSnapshot
            {
                Phase = _phase,
                CanFight = MatchPhases.AllowsFighting(_phase),
                Round = CurrentRoundLocked(),
                LastRoundWinner = _lastRoundWinner,
                LastRoundEndCause = _lastRoundEndCause,
            };
        }
    }

    public int RemainingSeconds(DateTime utcNow)
    {
        lock (_gate)
        {
            AdvanceLocked(utcNow);
            if (_phaseEndsAt is null)
            {
                return 0;
            }

            var remaining = _phaseEndsAt.Value - utcNow;
            if (remaining <= TimeSpan.Zero)
            {
                return 0;
            }

            return (int)Math.Ceiling(remaining.TotalSeconds);
        }
    }

    public SidesSnapshot SidesSnapshot()
    {
        lock (_gate)
        {
            return new SidesSnapshot
            {
                Swapped = _sidesSwapped,
                Players = SnapshotPlayersLocked(),
            };
        }
    }

    public ScoreSnapshot ScoreSnapshot()
    {
        lock (_gate)
        {
            var conquerScore = _sidesSwapped ? _protectTeamWins : _conquerTeamWins;
            var protectScore = _sidesSwapped ? _conquerTeamWins : _protectTeamWins;
            return new ScoreSnapshot
            {
                ConquerScore = conquerScore,
                ProtectScore = protectScore,
            };
        }
    }

    private void AdvanceLocked(DateTime utcNow)
    {
        while (true)
        {
            if (_phase == MatchPhases.ReturnToLobby)
            {
                ResetToLobbyLocked();
                return;
            }

            if (_phase == MatchPhases.RoundEnd)
            {
                FinishRoundEndLocked();
                return;
            }

            if (_phase == MatchPhases.MatchEnd)
            {
                _phase = MatchPhases.ReturnToLobby;
                _phaseEndsAt = null;
                return;
            }

            if (_phaseEndsAt is null || utcNow < _phaseEndsAt.Value)
            {
                return;
            }

            if (_phase == MatchPhases.MatchStart)
            {
                StartLiveRoundLocked(utcNow);
                return;
            }

            if (_phase == MatchPhases.Intermission)
            {
                if (_roundsPlayed >= ProtocolDefaults.RoundsBeforeSwap && !_sidesSwapped)
                {
                    SwapSidesLocked();
                }

                StartLiveRoundLocked(utcNow);
                return;
            }

            if (_phase == MatchPhases.RoundLive)
            {
                if (_bombPlanted)
                {
                    // A planted bomb keeps the round open until secure, defuse,
                    // or planted-side elimination. Those events are not built yet.
                    _phaseEndsAt = null;
                    return;
                }

                var timerWinner = LobbySides.Protect;
                var winner = RoundEndOrder.Resolve(
                    objectiveWinner: null,
                    eliminationWinner: null,
                    timerWinner);
                AwardRoundLocked(winner ?? LobbySides.Protect, RoundEndOrder.Timer);
                return;
            }

            return;
        }
    }

    private bool TryStartLocked()
    {
        if (_phase != MatchPhases.Lobby)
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
            var side = i < half ? LobbySides.Conquer : LobbySides.Protect;
            _players[ids[i]].Side = side;
            _players[ids[i]].Team = side;
            _players[ids[i]].CanPlay = true;
        }

        _phase = MatchPhases.MatchStart;
        _phaseEndsAt = DateTime.UtcNow.AddSeconds(ProtocolDefaults.MatchStartSeconds);
        _roundsPlayed = 0;
        _conquerTeamWins = 0;
        _protectTeamWins = 0;
        _sidesSwapped = false;
        _bombPlanted = false;
        _lastRoundWinner = null;
        _lastRoundEndCause = null;
        return true;
    }

    private void StartLiveRoundLocked(DateTime utcNow)
    {
        foreach (var player in _players.Values)
        {
            player.CanPlay = true;
        }

        _bombPlanted = false;
        _phase = MatchPhases.RoundLive;
        _phaseEndsAt = utcNow.AddSeconds(ProtocolDefaults.RoundSeconds);
    }

    private void AwardRoundLocked(string winnerSide, string cause)
    {
        var winner = _players.Values.FirstOrDefault(player => player.Side == winnerSide);
        var winningTeam = winner?.Team ?? TeamForCurrentSideLocked(winnerSide);
        if (winningTeam == LobbySides.Conquer)
        {
            _conquerTeamWins++;
        }
        else
        {
            _protectTeamWins++;
        }

        _roundsPlayed++;
        _lastRoundWinner = winnerSide;
        _lastRoundEndCause = cause;
        _phase = MatchPhases.RoundEnd;
        _phaseEndsAt = null;
        foreach (var player in _players.Values)
        {
            player.CanPlay = false;
        }
    }

    private void FinishRoundEndLocked()
    {
        var conquerScore = _sidesSwapped ? _protectTeamWins : _conquerTeamWins;
        var protectScore = _sidesSwapped ? _conquerTeamWins : _protectTeamWins;
        if (conquerScore >= ProtocolDefaults.WinsToTakeMatch || protectScore >= ProtocolDefaults.WinsToTakeMatch)
        {
            _phase = MatchPhases.MatchEnd;
            _phaseEndsAt = null;
            return;
        }

        _phase = MatchPhases.Intermission;
        _phaseEndsAt = DateTime.UtcNow.AddSeconds(ProtocolDefaults.IntermissionSeconds);
    }

    private void SwapSidesLocked()
    {
        foreach (var player in _players.Values)
        {
            if (player.Side == LobbySides.Conquer)
            {
                player.Side = LobbySides.Protect;
            }
            else if (player.Side == LobbySides.Protect)
            {
                player.Side = LobbySides.Conquer;
            }
        }

        _sidesSwapped = true;
    }

    private void ResetToLobbyLocked()
    {
        _phase = MatchPhases.Lobby;
        _phaseEndsAt = null;
        _roundsPlayed = 0;
        _conquerTeamWins = 0;
        _protectTeamWins = 0;
        _sidesSwapped = false;
        _bombPlanted = false;
        _lastRoundWinner = null;
        _lastRoundEndCause = null;
        foreach (var player in _players.Values)
        {
            player.Ready = false;
            player.Side = null;
            player.Team = null;
            player.CanPlay = false;
        }
    }

    private int CurrentRoundLocked()
    {
        if (_phase is MatchPhases.RoundLive)
        {
            return _roundsPlayed + 1;
        }

        return _roundsPlayed;
    }

    private string TeamForCurrentSideLocked(string side)
    {
        if (_sidesSwapped)
        {
            return side == LobbySides.Conquer ? LobbySides.Protect : LobbySides.Conquer;
        }

        return side;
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

    private List<SessionPlayer> SnapshotPlayersLocked()
    {
        return _players
            .Select(pair => new SessionPlayer
            {
                PlayerId = pair.Key,
                Name = pair.Value.Name,
                Ready = pair.Value.Ready,
                Side = pair.Value.Side,
                CanPlay = MatchPhases.IsMatchInProgress(_phase) ? pair.Value.CanPlay : null,
            })
            .OrderBy(player => player.PlayerId)
            .ToList();
    }

    private sealed class MatchPlayer(string name)
    {
        public string Name { get; } = name;

        public bool Ready { get; set; }

        public string? Side { get; set; }

        public string? Team { get; set; }

        public bool CanPlay { get; set; }
    }
}

public enum JoinAttempt
{
    Joined,
    AlreadyJoined,
    Full,
    NameTaken,
}

public sealed class LobbySnapshot
{
    public required string Phase { get; init; }

    public required List<SessionPlayer> Players { get; init; }
}

public sealed class PhaseSnapshot
{
    public required string Phase { get; init; }

    public required bool CanFight { get; init; }

    public required int Round { get; init; }

    public string? LastRoundWinner { get; init; }

    public string? LastRoundEndCause { get; init; }
}

public sealed class SidesSnapshot
{
    public required bool Swapped { get; init; }

    public required List<SessionPlayer> Players { get; init; }
}

public sealed class ScoreSnapshot
{
    public required int ConquerScore { get; init; }

    public required int ProtectScore { get; init; }
}
