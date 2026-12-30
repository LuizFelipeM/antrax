using Antrax.Protocol;

namespace Antrax.Server;

/// <summary>
/// One dedicated server process owns one session of currently joined players.
/// The lobby holds a full 3v3 roster of six joined clients and still holds
/// a two-client join. Empty places stay empty. A seventh concurrent join is refused.
/// Display names must be unique. A lobby disconnect still issues a new id.
/// During a match the old player id stays reserved until the match ends.
/// After lobby start the server runs match start, live rounds, round end,
/// intermission, match end, and return to lobby. Round end lasts 5 seconds
/// and match end lasts 10 seconds on the phase clock.
/// </summary>
public sealed partial class GameSession
{
    private readonly object _gate = new();
    private readonly Dictionary<int, MatchPlayer> _players = new();
    private string _phase = MatchPhases.Lobby;
    private DateTime? _phaseEndsAt;
    private int _roundsPlayed;
    private int _conquerTeamWins;
    private int _protectTeamWins;
    private bool _sidesSwapped;
    private string? _lastRoundWinner;
    private string? _lastRoundEndCause;
    private readonly ArenaSimulation _arena = new();
    private readonly MatchEconomy _economy = new();
    private DateTime? _lastArenaTick;
    private int _arenaTick;
    private string? _objectiveWinner;

    public GameSession(ServerClock? clock = null)
    {
        Clock = clock ?? ServerClock.RealTime;
        PlaytestNumbers.Reload();
    }

    public ServerClock Clock { get; }

    public int ArenaTick
    {
        get
        {
            lock (_gate)
            {
                return _arenaTick;
            }
        }
    }

    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _players.Values.Count(player => player.Connected);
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

            var player = new MatchPlayer(name, NewReconnectToken());
            if (MatchPhases.IsMatchInProgress(_phase))
            {
                if (!TryAssignLateSideLocked(out var side))
                {
                    return JoinAttempt.Full;
                }

                player.Side = side;
                player.Team = TeamForCurrentSideLocked(side);
                player.CanPlay = false;
                player.Cash = ProtocolDefaults.StartingCash;
                _arena.MarkWaiting(playerId);
                var character = FreeCharacterLocked(player.Team);
                _arena.SetCharacter(playerId, character);
                player.CharacterId = character.Id;
            }

            _players[playerId] = player;
            if (MatchPhases.IsMatchInProgress(_phase))
            {
                _economy.EnsureStarter(playerId);
            }

            return JoinAttempt.Joined;
        }
    }

    public bool TryReconnect(string? reconnectToken, out int playerId, out JoinAttempt attempt)
    {
        playerId = 0;
        attempt = JoinAttempt.AlreadyJoined;
        if (string.IsNullOrWhiteSpace(reconnectToken))
        {
            return false;
        }

        lock (_gate)
        {
            if (!MatchPhases.IsMatchInProgress(_phase))
            {
                return false;
            }

            foreach (var pair in _players)
            {
                if (!TokenEquals(pair.Value.ReconnectToken, reconnectToken))
                {
                    continue;
                }

                if (pair.Value.Connected)
                {
                    attempt = JoinAttempt.AlreadyJoined;
                    return true;
                }

                pair.Value.Connected = true;
                pair.Value.CanPlay = false;
                pair.Value.Cash = _economy.CreditsOf(pair.Key);
                pair.Value.HeldCash = 0;
                _arena.MarkWaiting(pair.Key);
                if (pair.Value.CharacterId is { } characterId && Characters.Find(characterId) is { } character)
                {
                    _arena.SetCharacter(pair.Key, character);
                }

                RestoreReconnectLoadoutLocked(pair.Key);
                playerId = pair.Key;
                attempt = JoinAttempt.Joined;
                return true;
            }

            return false;
        }
    }

    public string? TokenOf(int playerId)
    {
        lock (_gate)
        {
            return _players.TryGetValue(playerId, out var player) ? player.ReconnectToken : null;
        }
    }

    public int CashOf(int playerId)
    {
        lock (_gate)
        {
            if (!_players.TryGetValue(playerId, out var player))
            {
                return 0;
            }

            if (!MatchPhases.IsMatchInProgress(_phase))
            {
                return 0;
            }

            return _economy.CreditsOf(playerId);
        }
    }

    public bool IsReserved(int playerId)
    {
        lock (_gate)
        {
            return _players.TryGetValue(playerId, out var player) && !player.Connected && MatchPhases.IsMatchInProgress(_phase);
        }
    }

    public bool Remove(int playerId)
    {
        lock (_gate)
        {
            if (!_players.TryGetValue(playerId, out var player) || !player.Connected)
            {
                return false;
            }

            if (MatchPhases.IsMatchInProgress(_phase))
            {
                HoldDisconnectedLocked(playerId, player);
                if (_phase == MatchPhases.RoundLive)
                {
                    TickBombLocked(0, Clock.PhaseNow());
                    EndRoundIfEliminatedLocked();
                }

                return false;
            }

            _players.Remove(playerId);
            _arena.Remove(playerId);
            _economy.Remove(playerId);

            if (CountLocked() == 0)
            {
                ResetToLobbyLocked();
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
            if (!TryGetConnectedLocked(playerId, out var player))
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

    public void TickArena(DateTime utcNow)
    {
        lock (_gate)
        {
            if (_lastArenaTick is null)
            {
                _lastArenaTick = utcNow;
                return;
            }

            var delta = (utcNow - _lastArenaTick.Value).TotalSeconds;
            _lastArenaTick = utcNow;
            if (delta > 0.25)
            {
                delta = 0.25;
            }

            _arena.Tick(delta, _phase);
            if (_phase == MatchPhases.RoundLive)
            {
                _arena.TickCombat(Math.Max(0, delta), utcNow);
                OnDeathDropItemsLocked();
                var phaseNow = Clock.PhaseNow();
                TickBombLocked(Math.Max(0, delta), phaseNow);
                EndRoundIfEliminatedLocked();
            }

            _arenaTick++;
        }
    }

    public bool TryPickCharacter(int playerId, string? characterId, out string error)
    {
        lock (_gate)
        {
            if (!TryGetConnectedLocked(playerId, out var player))
            {
                error = "join required before character";
                return false;
            }

            var character = Characters.Find(characterId);
            if (character is null)
            {
                error = "unknown character";
                return false;
            }

            if (_phase != MatchPhases.MatchStart || _arena.CharacterOf(playerId) is not null)
            {
                error = "cannot change character now";
                return false;
            }

            if (TeamCharactersLocked(player.Team).Contains(character))
            {
                error = "character already taken";
                return false;
            }

            _arena.SetCharacter(playerId, character);
            player.CharacterId = character.Id;
            ApplyLoadoutLocked(playerId, refillHealth: true);
            error = "";
            return true;
        }
    }

    public bool TryAttack(int playerId, double? aimX, double? aimY, out string error)
    {
        lock (_gate)
        {
            if (!TryGetConnectedLocked(playerId, out _))
            {
                error = "join required before attack";
                return false;
            }

            return _arena.TryAttack(playerId, aimX, aimY, _phase, DateTime.UtcNow, out error);
        }
    }

    public bool TrySkill(int playerId, string? slot, double? aimX, double? aimY, bool? held, out string error)
    {
        lock (_gate)
        {
            if (!TryGetConnectedLocked(playerId, out _))
            {
                error = "join required before skill";
                return false;
            }

            return _arena.TrySkill(playerId, slot, aimX, aimY, held, _phase, DateTime.UtcNow, out error);
        }
    }

    public bool TryThrowBomb(int playerId, out string error)
    {
        lock (_gate)
        {
            if (!TryGetConnectedLocked(playerId, out _))
            {
                error = "join required before bomb_throw";
                return false;
            }

            return _arena.TryThrowBomb(playerId, _phase, DateTime.UtcNow, out error);
        }
    }

    public bool TryHoldBomb(int playerId, string action, bool? held, out string error)
    {
        lock (_gate)
        {
            if (!TryGetConnectedLocked(playerId, out _))
            {
                error = "join required before bomb";
                return false;
            }

            return _arena.TryHoldBomb(playerId, action, held, _phase, Clock.PhaseNow(), out error);
        }
    }

    /// <summary>
    /// Hook for crowd-control effects such as stun or knock up. No effect calls it yet.
    /// A future effect calls it on the affected player to reset that player's plant or defuse.
    /// </summary>
    public bool ApplyCrowdControl(int playerId)
    {
        lock (_gate)
        {
            return _arena.InterruptBombAction(playerId);
        }
    }

    public ProtocolMessage BombSnapshot()
    {
        lock (_gate)
        {
            var message = _arena.BombSnapshot(Clock.PhaseNow());
            message.Phase = _phase;
            message.Side = _lastRoundWinner;
            message.RoundEndCause = _lastRoundEndCause;
            return message;
        }
    }

    public bool TryMove(int playerId, bool w, bool a, bool s, bool d, out string error)
    {
        lock (_gate)
        {
            if (!TryGetConnectedLocked(playerId, out _))
            {
                error = "join required before move";
                return false;
            }

            return _arena.TrySetMove(playerId, w, a, s, d, _phase, out error);
        }
    }

    public bool TryAim(int playerId, double aimX, double aimY, out string error)
    {
        lock (_gate)
        {
            if (!TryGetConnectedLocked(playerId, out _))
            {
                error = "join required before aim";
                return false;
            }

            return _arena.TrySetAim(playerId, aimX, aimY, _phase, out error);
        }
    }

    public ArenaSnapshot ArenaSnapshot()
    {
        lock (_gate)
        {
            var names = _players.Where(pair => pair.Value.Connected).ToDictionary(pair => pair.Key, pair => pair.Value.Name);
            var players = _arena.Snapshot(names).Where(entry => names.ContainsKey(entry.PlayerId)).ToList();
            FillArenaSnapshotSidesLocked(players);

            return new ArenaSnapshot
            {
                Phase = _phase,
                CanFight = MatchPhases.AllowsFighting(_phase),
                Players = players,
                Projectiles = _arena.ProjectileSnapshot(),
                LastRoundWinner = _lastRoundWinner,
                LastRoundEndCause = _lastRoundEndCause,
            };
        }
    }

    public List<SessionPlayer> Snapshot()
    {
        lock (_gate)
        {
            return _players
                .Where(pair => pair.Value.Connected)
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

    public PhaseSnapshot PhaseSnapshot()
    {
        lock (_gate)
        {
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

    public bool TryPurchase(int playerId, string? action, string? itemId, int? targetId, out string error)
    {
        lock (_gate)
        {
            if (!_players.ContainsKey(playerId))
            {
                error = "join required before purchases";
                return false;
            }

            if (!_economy.TryPurchase(playerId, action, itemId, targetId, _phase, id => TeamOfLocked(id), out error))
            {
                return false;
            }

            ApplyLoadoutLocked(playerId, refillHealth: _phase != MatchPhases.RoundLive);
            if (targetId is int receiver)
            {
                ApplyLoadoutLocked(receiver, refillHealth: _phase != MatchPhases.RoundLive);
            }

            return true;
        }
    }

    public ProtocolMessage StoreSnapshot(int viewerId, bool itemsMessage)
    {
        lock (_gate)
        {
            if (!_players.ContainsKey(viewerId))
            {
                return new ProtocolMessage { Type = MessageTypes.Error, Error = "join required before items" };
            }

            return _economy.Snapshot(viewerId, _phase, id => TeamOfLocked(id), _players.Keys, itemsMessage);
        }
    }

    public int CyberCreditsOf(int playerId)
    {
        lock (_gate)
        {
            return _players.ContainsKey(playerId) ? _economy.CreditsOf(playerId) : 0;
        }
    }

    public IReadOnlyList<string> ItemsOf(int playerId)
    {
        lock (_gate)
        {
            return _players.ContainsKey(playerId) ? _economy.ItemsOf(playerId) : [];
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
                if (_phaseEndsAt is null || utcNow < _phaseEndsAt.Value)
                {
                    return;
                }

                FinishRoundEndLocked();
                return;
            }

            if (_phase == MatchPhases.MatchEnd)
            {
                if (_phaseEndsAt is null || utcNow < _phaseEndsAt.Value)
                {
                    return;
                }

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
                if (_roundsPlayed > 0 && _roundsPlayed % ProtocolDefaults.RoundsBeforeSwap == 0)
                {
                    SwapSidesLocked();
                }

                StartLiveRoundLocked(utcNow);
                return;
            }

            if (_phase == MatchPhases.RoundLive)
            {
                // A plant due by expiry finishes on the next arena tick, after that tick's deaths.
                if (_arena.PlantFinishesBy(_phaseEndsAt.Value))
                {
                    return;
                }

                ExpireRoundLocked();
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

        var count = CountLocked();
        if (count < ProtocolDefaults.MinPlayersToStart || count % 2 != 0)
        {
            return false;
        }

        if (_players.Values.Where(player => player.Connected).Any(player => !player.Ready))
        {
            return false;
        }

        var ids = _players.Where(pair => pair.Value.Connected).Select(pair => pair.Key).ToArray();
        Random.Shared.Shuffle(ids);
        var half = ids.Length / 2;
        for (var i = 0; i < ids.Length; i++)
        {
            var side = i < half ? LobbySides.Conquer : LobbySides.Protect;
            _players[ids[i]].Side = side;
            _players[ids[i]].Team = side;
            _players[ids[i]].CanPlay = true;
            _players[ids[i]].Cash = ProtocolDefaults.StartingCash;
            _players[ids[i]].HeldCash = 0;
        }

        PlacePlayingPlayersLocked();
        PlaytestNumbers.Reload();
        _economy.StartMatch(_players.Keys);
        _economy.BeginBuyPhase();
        _phase = MatchPhases.MatchStart;
        _phaseEndsAt = Clock.PhaseNow().AddSeconds(ProtocolDefaults.MatchStartSeconds);
        _roundsPlayed = 0;
        _conquerTeamWins = 0;
        _protectTeamWins = 0;
        _sidesSwapped = false;
        _lastRoundWinner = null;
        _lastRoundEndCause = null;
        return true;
    }

    private void StartLiveRoundLocked(DateTime utcNow)
    {
        foreach (var player in _players.Values)
        {
            player.CanPlay = player.Connected;
        }

        foreach (var (playerId, player) in _players.OrderBy(pair => pair.Key))
        {
            if (!player.Connected)
            {
                continue;
            }

            if (_arena.CharacterOf(playerId) is null)
            {
                var character = player.CharacterId is { } stored && Characters.Find(stored) is { } found
                    ? found
                    : FreeCharacterLocked(player.Team);
                _arena.SetCharacter(playerId, character);
                player.CharacterId = character.Id;
            }
            else if (Characters.Find(_arena.CharacterOf(playerId)!.Id) is { } refreshed)
            {
                _arena.SetCharacter(playerId, refreshed);
            }

            ApplyLoadoutLocked(playerId, refillHealth: true);
        }

        PlacePlayingPlayersLocked();
        ResetRoundFeaturesLocked();
        _objectiveWinner = null;
        _arena.SpawnBomb(utcNow);
        _phase = MatchPhases.RoundLive;
        _phaseEndsAt = utcNow.AddSeconds(ProtocolDefaults.RoundSeconds);
        EndRoundIfEliminatedLocked();
    }

    private void TickBombLocked(double deltaSeconds, DateTime phaseNow)
    {
        _objectiveWinner = _arena.TickBomb(deltaSeconds, phaseNow, _phaseEndsAt);
        if (_arena.BombPlanted)
        {
            // A planted bomb keeps the round open until secure or defuse. Eliminating protect does not end it.
            _phaseEndsAt = null;
        }
    }

    private void EndRoundIfEliminatedLocked()
    {
        if (_phase != MatchPhases.RoundLive)
        {
            return;
        }

        var winner = RoundEndOrder.Resolve(_objectiveWinner, EliminationWinnerLocked(), timerWinner: null);
        if (winner is not null)
        {
            AwardRoundLocked(winner, _objectiveWinner is null ? RoundEndOrder.Elimination : RoundEndOrder.Objective);
        }
    }

    private void ExpireRoundLocked()
    {
        var eliminationWinner = EliminationWinnerLocked();
        var winner = RoundEndOrder.Resolve(_objectiveWinner, eliminationWinner, LobbySides.Protect);
        var cause = _objectiveWinner is not null
            ? RoundEndOrder.Objective
            : eliminationWinner is null ? RoundEndOrder.Timer : RoundEndOrder.Elimination;
        AwardRoundLocked(winner ?? LobbySides.Protect, cause);
    }

    private string? EliminationWinnerLocked()
    {
        if (!_arena.AnyAlive(LobbySides.Conquer))
        {
            return LobbySides.Protect;
        }

        if (_arena.AnyAlive(LobbySides.Protect))
        {
            return null;
        }

        // After a plant, wiping protect does not end the round. A living protect
        // player can still defuse, and conquer wins only when the secure finishes.
        return _arena.BombPlanted ? null : LobbySides.Conquer;
    }

    private HashSet<Character> TeamCharactersLocked(string? team)
    {
        return _players
            .Where(pair => pair.Value.Team == team)
            .Select(pair => _arena.CharacterOf(pair.Key) ?? Characters.Find(pair.Value.CharacterId))
            .OfType<Character>()
            .ToHashSet();
    }

    private Character FreeCharacterLocked(string? team)
    {
        var taken = TeamCharactersLocked(team);
        return Characters.FallbackOrder.First(character => !taken.Contains(character));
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
        AwardEconomyLocked(winningTeam);
        _arena.ClearAttacks();
        _arena.ClearBomb();
        _objectiveWinner = null;
        _phase = MatchPhases.RoundEnd;
        _phaseEndsAt = Clock.PhaseNow().AddSeconds(ProtocolDefaults.RoundEndSeconds);
        foreach (var player in _players.Values)
        {
            player.CanPlay = false;
        }
    }

    private void FinishRoundEndLocked()
    {
        var conquerScore = _sidesSwapped ? _protectTeamWins : _conquerTeamWins;
        var protectScore = _sidesSwapped ? _conquerTeamWins : _protectTeamWins;
        var winsNeeded = EconomyMath.WinsToTakeMatch(PlaytestNumbers.Current.Match.BestOf);
        if (conquerScore >= winsNeeded || protectScore >= winsNeeded)
        {
            _phase = MatchPhases.MatchEnd;
            _phaseEndsAt = Clock.PhaseNow().AddSeconds(ProtocolDefaults.MatchEndSeconds);
            return;
        }

        _phase = MatchPhases.Intermission;
        _phaseEndsAt = Clock.PhaseNow().AddSeconds(ProtocolDefaults.IntermissionSeconds);
        _economy.BeginBuyPhase();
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

        _sidesSwapped = !_sidesSwapped;
    }

    private void ResetToLobbyLocked()
    {
        _phase = MatchPhases.Lobby;
        _phaseEndsAt = null;
        _roundsPlayed = 0;
        _conquerTeamWins = 0;
        _protectTeamWins = 0;
        _sidesSwapped = false;
        _objectiveWinner = null;
        _lastRoundWinner = null;
        _lastRoundEndCause = null;
        foreach (var playerId in _players.Where(pair => !pair.Value.Connected).Select(pair => pair.Key).ToArray())
        {
            _players.Remove(playerId);
            _arena.Remove(playerId);
        }

        foreach (var player in _players.Values)
        {
            player.Ready = false;
            player.Side = null;
            player.Team = null;
            player.CanPlay = false;
            player.Cash = 0;
            player.HeldCash = 0;
            player.CharacterId = null;
        }

        _arena.Clear();
        _economy.Clear();
        _lastArenaTick = null;
        PlaytestNumbers.Reload();
    }

    private void PlacePlayingPlayersLocked()
    {
        var playing = _players
            .Where(pair => pair.Value.Connected && pair.Value.CanPlay && pair.Value.Side is not null)
            .Select(pair => (pair.Key, pair.Value.Side!))
            .ToList();
        _arena.PlacePlayingPlayers(playing);
        _lastArenaTick = DateTime.UtcNow;
    }

    private int CurrentRoundLocked()
    {
        if (_phase is MatchPhases.RoundLive)
        {
            return _roundsPlayed + 1;
        }

        return _roundsPlayed;
    }

    private void AwardEconomyLocked(string winningTeam)
    {
        if (_arena.LastPlanterId != 0)
        {
            _economy.NotePlanter(_arena.LastPlanterId);
        }

        if (_arena.LastDefuserId != 0)
        {
            _economy.NoteDefuser(_arena.LastDefuserId);
        }

        var losingTeam = winningTeam == LobbySides.Conquer ? LobbySides.Protect : LobbySides.Conquer;
        var teams = _players.ToDictionary(pair => pair.Key, pair => pair.Value.Team);
        _economy.AwardRound(winningTeam, losingTeam, teams, _arena.RoundDeaths);
        OnDeathDropItemsLocked();
    }

    private void OnDeathDropItemsLocked()
    {
        foreach (var (playerId, player) in _players)
        {
            _ = player;
            if (_arena.IsDead(playerId))
            {
                _economy.ClearItems(playerId);
                _arena.SetLoadout(playerId, ItemLoadout.Empty);
            }
        }
    }

    private void RestoreReconnectLoadoutLocked(int playerId)
    {
        ApplyLoadoutLocked(playerId, refillHealth: false);
    }

    private void ApplyLoadoutLocked(int playerId, bool refillHealth)
    {
        _economy.EnsureStarter(playerId);
        _arena.SetLoadout(playerId, _economy.LoadoutOf(playerId));
        if (refillHealth && _arena.CharacterOf(playerId) is { } character)
        {
            _arena.SetCharacter(playerId, character);
        }
    }

    private string? TeamOfLocked(int playerId)
    {
        return _players.TryGetValue(playerId, out var player) ? player.Team : null;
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
            .Where(pair => pair.Value.Connected)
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

    private void HoldDisconnectedLocked(int playerId, MatchPlayer player)
    {
        player.Connected = false;
        player.CanPlay = false;
        HoldDisconnectedCashLocked(playerId, player);
        ApplyMatchDisconnectArenaLocked(playerId);
    }

    private void HoldDisconnectedCashLocked(int playerId, MatchPlayer player)
    {
        player.HeldCash = _economy.CreditsOf(playerId);
        player.Cash = player.HeldCash;
    }

    private void ApplyMatchDisconnectArenaLocked(int playerId)
    {
        if (_phase == MatchPhases.RoundLive)
        {
            _arena.MarkDisconnectDeath(playerId);
            LoseDisconnectedItemsLocked(playerId);
            return;
        }

        _arena.TakeOffMap(playerId);
    }

    private void LoseDisconnectedItemsLocked(int playerId)
    {
        _economy.ClearItems(playerId);
        _arena.SetLoadout(playerId, ItemLoadout.Empty);
    }

    private void ResetRoundFeaturesLocked()
    {
        _arena.StartRound(DateTime.UtcNow);
    }

    private void FillArenaSnapshotSidesLocked(List<SessionPlayer> players)
    {
        foreach (var entry in players)
        {
            entry.Side = _players.TryGetValue(entry.PlayerId, out var owner) ? owner.Side : null;
        }
    }

    private bool TryGetConnectedLocked(int playerId, out MatchPlayer player)
    {
        return _players.TryGetValue(playerId, out player!) && player.Connected;
    }

    private int CountLocked()
    {
        return _players.Values.Count(player => player.Connected);
    }

    private static string NewReconnectToken()
    {
        return Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
    }

    private static bool TokenEquals(string expected, string offered)
    {
        var expectedBytes = System.Text.Encoding.UTF8.GetBytes(expected);
        var offeredBytes = System.Text.Encoding.UTF8.GetBytes(offered.Trim());
        if (expectedBytes.Length != offeredBytes.Length)
        {
            return false;
        }

        return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(expectedBytes, offeredBytes);
    }

    private sealed class MatchPlayer(string name, string reconnectToken)
    {
        public string Name { get; } = name;

        public string ReconnectToken { get; } = reconnectToken;

        public bool Connected { get; set; } = true;

        public bool Ready { get; set; }

        public string? Side { get; set; }

        public string? Team { get; set; }

        public bool CanPlay { get; set; }

        public string? CharacterId { get; set; }

        public int Cash { get; set; }

        public int HeldCash { get; set; }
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

public sealed class ArenaSnapshot
{
    public required string Phase { get; init; }

    public required bool CanFight { get; init; }

    public required List<SessionPlayer> Players { get; init; }

    public required List<ProjectileState> Projectiles { get; init; }

    public string? LastRoundWinner { get; init; }

    public string? LastRoundEndCause { get; init; }
}
