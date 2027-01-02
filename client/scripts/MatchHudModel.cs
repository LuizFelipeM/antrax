using System.Globalization;
using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

/// <summary>
/// Match HUD mapping shared by the windowed client and the headless HUD check.
/// The model only reads server state. It does not send protocol messages.
/// </summary>
internal sealed class MatchHudModel
{
    public const int FeedbackMilliseconds = 2000;
    public const int RoundStartMilliseconds = 2000;
    public const int DeathHoldMilliseconds = 1000;
    public const int NameLimit = 16;
    public const int HudRefreshMilliseconds = 500;
    public const string SpectateAction = "spectate_next";

    private readonly Dictionary<int, Vector2> _facing = [];
    private string? _feedback;
    private DateTime _feedbackUntil;
    private string? _lastPhase;
    private DateTime? _roundStartedAt;
    private DateTime? _diedAt;
    private bool _wasAlive = true;
    private int? _watchedId;
    private bool _watching;
    private string? _lastMatchLine;
    private int? _localTimer;
    private DateTime _timerReadAt;
    private int _myScore;
    private int _theirScore;

    public string ScoreText { get; private set; } = "";

    public string RoundLabel { get; private set; } = "";

    public string TimerText { get; private set; } = "";

    public bool TimerRed { get; private set; }

    public string RoleText { get; private set; } = "";

    public string BombText { get; private set; } = "";

    public double BombProgress { get; private set; }

    public bool BombProgressVisible { get; private set; }

    public string CharacterText { get; private set; } = "";

    public string HealthText { get; private set; } = "";

    public double HealthFraction { get; private set; }

    /// <summary>
    /// Remaining health over max health. The HUD bar and the overhead bar share this.
    /// A missing health or a non-positive max reads as empty.
    /// </summary>
    internal static double HealthFractionOf(int? health, int? maxHealth)
    {
        if (health is not { } hp || maxHealth is not { } max || max <= 0)
        {
            return 0;
        }

        return Math.Clamp(hp / (double)max, 0, 1);
    }

    public double CooldownFraction { get; private set; }

    public bool LocalBarsVisible { get; private set; }

    public string? LocalCharacterId { get; private set; }

    public double LocalAttackCooldown { get; private set; }

    public IReadOnlyList<double> LocalSkillCooldowns { get; private set; } = [0, 0, 0, 0, 0];

    public int LocalCharges { get; private set; }

    public string? Banner { get; private set; }

    public string? IntermissionPanel { get; private set; }

    public string? MatchPanel { get; private set; }

    public string? PickPanel { get; private set; }

    public bool PickPanelExpanded { get; private set; }

    public string? RoundStart { get; private set; }

    public string? SpectateLabel { get; private set; }

    public string Feedback => _feedback is not null && DateTime.UtcNow < _feedbackUntil ? _feedback : "";

    public string? LastMatchLine => _lastMatchLine;

    public IReadOnlyList<HudMarker> YourMarkers { get; private set; } = [];

    public IReadOnlyList<HudMarker> EnemyMarkers { get; private set; } = [];

    public bool Watching => _watching;

    public int? WatchedPlayerId => _watching ? _watchedId : null;

    public Vector3 CameraFocus { get; private set; }

    public void ClearMatch()
    {
        _facing.Clear();
        _feedback = null;
        _lastPhase = null;
        _roundStartedAt = null;
        _diedAt = null;
        _wasAlive = true;
        _watchedId = null;
        _watching = false;
        _localTimer = null;
        Banner = null;
        IntermissionPanel = null;
        MatchPanel = null;
        PickPanel = null;
        RoundStart = null;
        SpectateLabel = null;
        ScoreText = "";
        RoundLabel = "";
        TimerText = "";
    }

    public void ClearLastMatch()
    {
        _lastMatchLine = null;
    }

    public void NoteFeedback(string reason)
    {
        _feedback = reason;
        _feedbackUntil = DateTime.UtcNow.AddMilliseconds(FeedbackMilliseconds);
    }

    public void NoteServerError(string? requestType, string? error, bool bombRelease)
    {
        var reason = ReasonFor(requestType, error, bombRelease);
        if (reason is not null)
        {
            NoteFeedback(reason);
        }
    }

    public void NoteLocalPress(string press, ProtocolMessage? arena, ProtocolMessage? bomb, int playerId)
    {
        var reason = LocalReason(press, arena, bomb, playerId);
        if (reason is not null)
        {
            NoteFeedback(reason);
        }
    }

    public bool ReadSidesScore(
        ProtocolMessage firstSides,
        ProtocolMessage score,
        ProtocolMessage secondSides,
        int playerId)
    {
        if (firstSides.Swapped != secondSides.Swapped)
        {
            return false;
        }

        var self = Self(secondSides, playerId) ?? Self(firstSides, playerId);
        ApplyScore(self?.Side, score.ConquerScore ?? 0, score.ProtectScore ?? 0);
        return true;
    }

    public void Apply(
        ProtocolMessage arena,
        ProtocolMessage? bomb,
        ProtocolMessage? phase,
        ProtocolMessage? timer,
        ProtocolMessage? sides,
        ProtocolMessage? score,
        int playerId,
        DateTime utcNow)
    {
        var currentPhase = phase?.Phase ?? arena.Phase ?? MatchPhases.Lobby;
        if (currentPhase != _lastPhase)
        {
            if (currentPhase == MatchPhases.RoundLive)
            {
                _roundStartedAt = utcNow;
            }

            _lastPhase = currentPhase;
        }

        var round = phase?.Round ?? 0;
        if (timer?.Timer is { } remaining)
        {
            _localTimer = remaining;
            _timerReadAt = utcNow;
        }

        var displayedTimer = LocalTimer(utcNow);
        var self = Self(arena, playerId) ?? Self(sides, playerId);
        if (sides is not null && score is not null)
        {
            var side = Self(sides, playerId)?.Side ?? self?.Side;
            ApplyScore(side, score.ConquerScore ?? 0, score.ProtectScore ?? 0);
        }
        else if (self?.Side is not null && score is not null)
        {
            ApplyScore(self.Side, score.ConquerScore ?? 0, score.ProtectScore ?? 0);
        }

        ApplyRoundAndTimer(currentPhase, round, displayedTimer, bomb);
        ApplyRole(self?.Side);
        ApplyBomb(bomb, arena, playerId);
        ApplyLocalBars(arena, self, playerId);
        ApplyMarkers(arena, self);
        ApplyBanners(currentPhase, round, displayedTimer, arena, bomb, self, playerId);
        ApplyPick(currentPhase, arena, self, playerId);
        ApplySpectate(arena, bomb, self, playerId, utcNow);
        ApplyRoundStart(currentPhase, round, self, utcNow);
        RememberMatchResult(currentPhase, arena, self, playerId);
        UpdateFacing(arena);
    }

    public static Color BodyColor(ProtocolMessage arena, SessionPlayer player, int localId)
    {
        if (CombatView.IsDead(arena, player))
        {
            return new Color(0.45f, 0.45f, 0.45f);
        }

        if (player.PlayerId == localId)
        {
            return new Color(0.25f, 0.72f, 0.35f);
        }

        return SameTeam(arena, player, localId) ? TeamBlue : TeamRed;
    }

    public static Color TeamColor(ProtocolMessage arena, SessionPlayer player, int localId)
    {
        return SameTeam(arena, player, localId) || player.PlayerId == localId ? TeamBlue : TeamRed;
    }

    public static Color TeamBlue { get; } = new(0.25f, 0.5f, 0.95f);

    public static Color TeamRed { get; } = new(0.9f, 0.25f, 0.22f);

    public static string BodyLabel(SessionPlayer player)
    {
        var name = Ellipsize(player.Name);
        var character = Characters.Find(player.Character)?.Name;
        return character is null ? name : $"{name}\n{character}";
    }

    public Vector2 FacingOf(SessionPlayer player, string? side)
    {
        if (_facing.TryGetValue(player.PlayerId, out var facing))
        {
            return facing;
        }

        return SpawnFacing(side);
    }

    public static string Ellipsize(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Length <= NameLimit)
        {
            return name ?? "";
        }

        return name[..(NameLimit - 1)] + "…";
    }

    public static string? ReasonFor(string? requestType, string? error, bool bombRelease)
    {
        if (string.IsNullOrWhiteSpace(error))
        {
            return null;
        }

        if (requestType is MessageTypes.Move or MessageTypes.Aim)
        {
            return null;
        }

        if (error == "attack on cooldown")
        {
            return null;
        }

        if (error is "cannot fight in this phase" or "cannot fight while dead")
        {
            return null;
        }

        if (bombRelease)
        {
            return null;
        }

        return error switch
        {
            "character already taken" => "A teammate already picked that character",
            "cannot change character now" => "Your character is locked for this match",
            "not on a bomb site" => "Stand on site A or B to plant",
            "cannot plant or defuse while moving" => "Stop moving to plant or defuse",
            "too far from the bomb" => "Get closer to the bomb to defuse",
            "someone is already defusing" => "A teammate is already defusing",
            "release before restarting" => "Release C and press it again",
            "only the carrier can plant" or "only the carrier can throw the bomb" => "You are not carrying the bomb",
            "bomb is not planted" => "There is no planted bomb",
            "skill on cooldown" => null,
            "cannot play until the next round" => "You can play from the next round",
            "cannot use the bomb while dead" => "You are dead until the next round",
            _ when requestType is MessageTypes.Character or MessageTypes.BombPlant or MessageTypes.BombDefuse or MessageTypes.BombThrow
                => "That action is not available now",
            _ => null,
        };
    }

    public static string? LocalReason(string press, ProtocolMessage? arena, ProtocolMessage? bomb, int playerId)
    {
        var self = Self(arena, playerId);
        if (press is "pick" && self?.Character is not null)
        {
            return "Your character is locked for this match";
        }

        if (press is "skill")
        {
            return null;
        }

        var live = arena?.Phase == MatchPhases.RoundLive;
        if (!live || self is not { Alive: true })
        {
            return null;
        }

        if (press is "bomb_use" or "bomb_throw"
            && self.Side == LobbySides.Conquer
            && bomb?.CarrierId != playerId)
        {
            return "You are not carrying the bomb";
        }

        if (press is "bomb_use"
            && self.Side == LobbySides.Protect
            && bomb?.BombState != BombStates.Planted)
        {
            return "There is no planted bomb";
        }

        return null;
    }

    public static string RoundResult(string? winner, string? cause, string? localSide)
    {
        var won = winner is not null && winner == localSide;
        var title = won ? "Round won" : "Round lost";
        var text = (winner, cause) switch
        {
            (LobbySides.Conquer, RoundEndOrder.Objective) => "Bomb secured",
            (LobbySides.Protect, RoundEndOrder.Objective) => "Bomb defused",
            (LobbySides.Conquer, RoundEndOrder.Elimination) => "Protect eliminated",
            (LobbySides.Protect, RoundEndOrder.Elimination) => "Conquer eliminated",
            (LobbySides.Protect, RoundEndOrder.Timer) => "Time ran out",
            _ => cause ?? "",
        };
        return $"{title}\n{text}";
    }

    public void SpectateNext(ProtocolMessage arena, int playerId)
    {
        if (!_watching)
        {
            return;
        }

        var living = LivingTeammates(arena, playerId);
        if (living.Count == 0)
        {
            return;
        }

        var current = _watchedId ?? living[0].PlayerId;
        _watchedId = NextAfter(living, current).PlayerId;
    }

    private static SessionPlayer NextAfter(List<SessionPlayer> living, int playerId)
    {
        return living.FirstOrDefault(player => player.PlayerId > playerId) ?? living[0];
    }

    private void ApplyScore(string? side, int conquerScore, int protectScore)
    {
        _myScore = side == LobbySides.Protect ? protectScore : conquerScore;
        _theirScore = side == LobbySides.Protect ? conquerScore : protectScore;
        var myRole = RoleName(side);
        var enemyRole = side == LobbySides.Protect ? "Conquer" : "Protect";
        ScoreText = $"Your team ({myRole}) {_myScore} – {_theirScore} Enemy ({enemyRole})";
    }

    private void ApplyRoundAndTimer(string phase, int round, int timer, ProtocolMessage? bomb)
    {
        var planted = phase == MatchPhases.RoundLive && bomb?.BombState == BombStates.Planted;
        RoundLabel = phase switch
        {
            MatchPhases.MatchStart => "Round 1 starts in",
            MatchPhases.RoundLive => $"Round {Math.Max(round, 1)}",
            MatchPhases.RoundEnd => $"Round {Math.Max(round, 1)} over",
            MatchPhases.Intermission => $"Round {round + 1} starts in",
            MatchPhases.MatchEnd => "Match over",
            _ => "",
        };

        if (planted)
        {
            var seconds = (int)Math.Ceiling((bomb?.SecureMs ?? 0) / 1000.0);
            TimerText = $"Bomb {seconds}";
            TimerRed = true;
            return;
        }

        TimerText = phase == MatchPhases.RoundLive
            ? $"{timer / 60}:{timer % 60:00}"
            : timer.ToString(CultureInfo.InvariantCulture);
        TimerRed = phase == MatchPhases.RoundLive && timer <= 10;
    }

    private void ApplyRole(string? side)
    {
        RoleText = side == LobbySides.Protect
            ? "Protect: stop the plant or defuse"
            : side == LobbySides.Conquer
                ? "Conquer: plant the bomb on A or B"
                : "";
    }

    private void ApplyBomb(ProtocolMessage? bomb, ProtocolMessage arena, int playerId)
    {
        if (bomb is null)
        {
            BombText = "";
            BombProgressVisible = false;
            BombProgress = 0;
            return;
        }

        var names = (arena.Players ?? []).ToDictionary(player => player.PlayerId, player => Ellipsize(player.Name));
        var carrier = bomb.CarrierId is { } carrierId && names.TryGetValue(carrierId, out var carrierName)
            ? carrierName
            : null;
        var actor = bomb.ActorId is { } actorId && names.TryGetValue(actorId, out var actorName)
            ? actorName
            : null;
        BombText = bomb.BombState switch
        {
            BombStates.Floor => "Bomb on the floor",
            BombStates.Thrown => "Bomb thrown",
            BombStates.Carried when bomb.CarrierId == playerId => "You carry the bomb. Hold C on a site to plant, G to throw.",
            BombStates.Carried => carrier is null ? "Bomb carried" : $"Bomb carried by {carrier}",
            BombStates.Planted => $"Bomb planted at {bomb.SiteId}: {Math.Ceiling((bomb.SecureMs ?? 0) / 1000.0)} s. Protect holds C to defuse.",
            _ => "",
        };
        if (bomb.BombAction == BombActions.Plant)
        {
            BombText = string.IsNullOrEmpty(BombText)
                ? $"Planting at {bomb.SiteId}"
                : $"{BombText}\n{(actor is null ? "Planting" : $"{actor} is planting")} at {bomb.SiteId}";
        }
        else if (bomb.BombAction == BombActions.Defuse)
        {
            BombText = string.IsNullOrEmpty(BombText)
                ? "Defusing"
                : $"{BombText}\n{(actor is null ? "Defusing" : $"{actor} is defusing")}";
        }

        var duration = bomb.BombAction switch
        {
            BombActions.Plant => BombRules.PlantMilliseconds,
            BombActions.Defuse => BombRules.DefuseMilliseconds,
            _ => 0,
        };
        BombProgressVisible = duration > 0;
        BombProgress = duration > 0 ? Math.Clamp((double)(bomb.ProgressMs ?? 0) / duration, 0, 1) : 0;
    }

    private void ApplyLocalBars(ProtocolMessage arena, SessionPlayer? self, int playerId)
    {
        var character = Characters.Find(self?.Character);
        CharacterText = character?.Name ?? "";
        HealthText = self is { Health: { } health, MaxHealth: { } max } ? $"{health}/{max}" : "";
        HealthFraction = HealthFractionOf(self?.Health, self?.MaxHealth);
        CooldownFraction = character is null
            ? 0
            : 1 - Math.Clamp((self?.Cooldown ?? 0) / character.CooldownSeconds, 0, 1);
        LocalBarsVisible = !_watching && self is { OnMap: true } && arena.Phase == MatchPhases.RoundLive && self.Alive == true;
        LocalCharacterId = self?.Character;
        LocalAttackCooldown = self?.Cooldown ?? 0;
        LocalSkillCooldowns =
        [
            self?.SkillRmb ?? 0,
            self?.SkillQ ?? 0,
            self?.SkillE ?? 0,
            self?.SkillSpace ?? 0,
            self?.SkillF ?? 0,
        ];
        LocalCharges = self?.Charges ?? 0;
    }

    private void ApplyMarkers(ProtocolMessage arena, SessionPlayer? self)
    {
        var players = arena.Players ?? [];
        YourMarkers = players
            .Where(player => self?.Side is not null && player.Side == self.Side)
            .OrderBy(player => player.PlayerId)
            .Select(player => MarkerFor(arena, player))
            .ToList();
        EnemyMarkers = players
            .Where(player => self?.Side is not null && player.Side != self.Side)
            .OrderBy(player => player.PlayerId)
            .Select(player => MarkerFor(arena, player))
            .ToList();
    }

    private static HudMarker MarkerFor(ProtocolMessage arena, SessionPlayer player)
    {
        var waiting = player.OnMap != true;
        var dead = CombatView.IsDead(arena, player);
        return new HudMarker(player.PlayerId, Ellipsize(player.Name), waiting || dead);
    }

    private void ApplyBanners(
        string phase,
        int round,
        int timer,
        ProtocolMessage arena,
        ProtocolMessage? bomb,
        SessionPlayer? self,
        int playerId)
    {
        Banner = null;
        IntermissionPanel = null;
        MatchPanel = null;
        if (phase == MatchPhases.RoundEnd)
        {
            var winner = bomb?.Side ?? arena.Side;
            var cause = bomb?.RoundEndCause ?? arena.RoundEndCause;
            Banner = $"{RoundResult(winner, cause, self?.Side)}\n{ScoreText}";
        }
        else if (phase == MatchPhases.Intermission)
        {
            var winner = bomb?.Side ?? arena.Side;
            var cause = bomb?.RoundEndCause ?? arena.RoundEndCause;
            var nextRole = self?.Side;
            var swap = round > 0 && round % ProtocolDefaults.RoundsBeforeSwap == 0;
            var upcoming = swap
                ? (nextRole == LobbySides.Protect ? LobbySides.Conquer : LobbySides.Protect)
                : nextRole;
            var lines = new List<string>
            {
                RoundResult(winner, cause, self?.Side).Replace('\n', ' '),
                $"Round {round + 1} starts in {timer}",
                $"You will play {RoleName(upcoming)}",
            };
            if (swap)
            {
                lines.Add($"Sides swap next round. You will play {RoleName(upcoming)}.");
            }

            IntermissionPanel = string.Join("\n", lines);
        }
        else if (phase == MatchPhases.MatchEnd)
        {
            MatchPanel = MatchResultText(arena, self, timer);
        }
    }

    private void ApplyPick(string phase, ProtocolMessage arena, SessionPlayer? self, int playerId)
    {
        if (phase != MatchPhases.MatchStart || self is null)
        {
            PickPanel = null;
            PickPanelExpanded = false;
            return;
        }

        var players = arena.Players ?? [];
        var taken = players
            .Where(player => player.Side == self.Side && player.Character is not null)
            .Select(player => player.Character)
            .ToHashSet();
        var team = players
            .Where(player => player.Side == self.Side)
            .Select(player => $"{Ellipsize(player.Name)}: {Characters.Find(player.Character)?.Name ?? "picking"}");
        if (self.Character is null)
        {
            var options = Characters.All.Select((character, index) =>
                $"{index + 1} {character.Name} ({character.Role}) {character.Health} HP {character.Damage} dmg {character.RangeMeters} m{(taken.Contains(character.Id) ? " [taken]" : "")}");
            PickPanel = string.Join("\n", options) + "\n" + string.Join("\n", team);
            PickPanelExpanded = true;
        }
        else
        {
            PickPanel = string.Join("\n", team);
            PickPanelExpanded = false;
        }
    }

    private void ApplySpectate(
        ProtocolMessage arena,
        ProtocolMessage? bomb,
        SessionPlayer? self,
        int playerId,
        DateTime utcNow)
    {
        var live = arena.Phase == MatchPhases.RoundLive;
        var alive = self is { Alive: true, OnMap: true };
        if (_wasAlive && live && self is { Alive: false })
        {
            _diedAt = utcNow;
        }

        if (!live)
        {
            _diedAt = null;
            _watching = false;
            _watchedId = null;
            SpectateLabel = null;
            _wasAlive = self?.Alive != false;
            CameraFocus = BodyPoint(self);
            return;
        }

        _wasAlive = self?.Alive != false && self?.OnMap == true;
        var waiting = self is null || self.OnMap != true;
        var dead = self is { Alive: false };
        if (!waiting && !dead)
        {
            _watching = false;
            _watchedId = null;
            SpectateLabel = null;
            CameraFocus = BodyPoint(self);
            return;
        }

        if (dead && _diedAt is { } died && (utcNow - died).TotalMilliseconds < DeathHoldMilliseconds && self is { OnMap: true })
        {
            _watching = false;
            SpectateLabel = "Dead until next round";
            CameraFocus = BodyPoint(self);
            return;
        }

        _watching = true;
        var living = LivingTeammates(arena, playerId);
        if (living.Count == 0)
        {
            _watchedId = null;
            CameraFocus = BombOrCenter(bomb, self?.Side);
            SpectateLabel = dead ? "Dead until next round" : "Waiting for the next round";
            return;
        }

        if (_watchedId is { } current && living.All(player => player.PlayerId != current))
        {
            _watchedId = NextAfter(living, current).PlayerId;
        }
        else if (_watchedId is null)
        {
            _watchedId = waiting && !dead
                ? living[0].PlayerId
                : Nearest(living, self)?.PlayerId ?? living[0].PlayerId;
        }

        var watched = living.First(player => player.PlayerId == _watchedId);
        CameraFocus = BodyPoint(watched);
        var name = Ellipsize(watched.Name);
        SpectateLabel = dead
            ? $"Dead until next round. Watching {name} (click to switch)"
            : $"Waiting for the next round. Watching {name}";
        if (waiting)
        {
            var character = Characters.Find(self?.Character)?.Name;
            if (self?.Side is not null)
            {
                SpectateLabel += $". {RoleName(self.Side)}{(character is null ? "" : $" {character}")}";
            }
        }
    }

    private void ApplyRoundStart(string phase, int round, SessionPlayer? self, DateTime utcNow)
    {
        if (phase != MatchPhases.RoundLive || _roundStartedAt is null)
        {
            RoundStart = null;
            return;
        }

        if ((utcNow - _roundStartedAt.Value).TotalMilliseconds > RoundStartMilliseconds)
        {
            RoundStart = null;
            return;
        }

        RoundStart = $"Round {Math.Max(round, 1)}\n{RoleName(self?.Side)}";
    }

    private void RememberMatchResult(string phase, ProtocolMessage arena, SessionPlayer? self, int playerId)
    {
        if (phase != MatchPhases.MatchEnd || self?.Side is null)
        {
            return;
        }

        var victory = _myScore > _theirScore;
        _lastMatchLine = $"Last match: {(victory ? "Victory" : "Defeat")} {_myScore}–{_theirScore}";
    }

    private string MatchResultText(ProtocolMessage arena, SessionPlayer? self, int timer)
    {
        var players = arena.Players ?? [];
        var mine = players.Where(player => player.Side == self?.Side).OrderBy(player => player.PlayerId);
        var theirs = players.Where(player => player.Side != self?.Side && player.Side is not null).OrderBy(player => player.PlayerId);
        var won = _myScore > _theirScore;
        var lines = new List<string>
        {
            won ? "Victory" : "Defeat",
            $"{_myScore} – {_theirScore}",
            "Your team: " + string.Join(", ", mine.Select(PlayerLine)),
            "Enemy: " + string.Join(", ", theirs.Select(PlayerLine)),
            $"Returning to lobby in {timer}",
        };
        return string.Join("\n", lines);
    }

    private static string PlayerLine(SessionPlayer player)
    {
        return $"{Ellipsize(player.Name)} ({Characters.Find(player.Character)?.Name ?? "none"})";
    }

    private int LocalTimer(DateTime utcNow)
    {
        if (_localTimer is null)
        {
            return 0;
        }

        var elapsed = (int)Math.Floor((utcNow - _timerReadAt).TotalSeconds);
        return Math.Max(0, _localTimer.Value - elapsed);
    }

    private void UpdateFacing(ProtocolMessage arena)
    {
        foreach (var player in arena.Players ?? [])
        {
            if (player.OnMap != true || player.X is null || player.Y is null)
            {
                continue;
            }

            if (!_facing.ContainsKey(player.PlayerId))
            {
                _facing[player.PlayerId] = SpawnFacing(player.Side);
            }

            if (player.AimX is null || player.AimY is null)
            {
                continue;
            }

            var dx = player.AimX.Value - player.X.Value;
            var dy = player.AimY.Value - player.Y.Value;
            if ((dx * dx) + (dy * dy) > 0.0001)
            {
                var length = Math.Sqrt((dx * dx) + (dy * dy));
                _facing[player.PlayerId] = new Vector2((float)(dx / length), (float)(dy / length));
            }
        }
    }

    private static List<SessionPlayer> LivingTeammates(ProtocolMessage arena, int playerId)
    {
        var self = Self(arena, playerId);
        var live = arena.Phase == MatchPhases.RoundLive;
        return (arena.Players ?? [])
            .Where(player => player.PlayerId != playerId && player.Side == self?.Side && player.OnMap == true)
            .Where(player => !live || player.Alive == true)
            .OrderBy(player => player.PlayerId)
            .ToList();
    }

    private static SessionPlayer? Nearest(List<SessionPlayer> living, SessionPlayer? self)
    {
        if (self?.X is null || self.Y is null)
        {
            return living.FirstOrDefault();
        }

        return living
            .OrderBy(player => BombRules.Distance(self.X.Value, self.Y.Value, player.X ?? 0, player.Y ?? 0))
            .ThenBy(player => player.PlayerId)
            .FirstOrDefault();
    }

    private static Vector3 BodyPoint(SessionPlayer? player)
    {
        if (player?.X is null || player.Y is null)
        {
            return Vector3.Zero;
        }

        return ArenaCamera.WorldFromMap(player.X.Value, player.Y.Value);
    }

    private static Vector3 BombOrCenter(ProtocolMessage? bomb, string? viewerSide)
    {
        if (BombVisibility.SeesBomb(viewerSide, bomb))
        {
            return ArenaCamera.WorldFromMap(bomb!.X!.Value, bomb.Y!.Value);
        }

        return Vector3.Zero;
    }

    private static bool SameTeam(ProtocolMessage arena, SessionPlayer player, int localId)
    {
        var self = Self(arena, localId);
        return self?.Side is not null && player.Side == self.Side;
    }

    private static SessionPlayer? Self(ProtocolMessage? message, int playerId)
    {
        return message?.Players?.FirstOrDefault(player => player.PlayerId == playerId);
    }

    private static string RoleName(string? side)
    {
        return side == LobbySides.Protect ? "Protect" : side == LobbySides.Conquer ? "Conquer" : "";
    }

    private static Vector2 SpawnFacing(string? side)
    {
        return side == LobbySides.Protect ? new Vector2(-1, 0) : new Vector2(1, 0);
    }
}

internal readonly record struct HudMarker(int PlayerId, string Name, bool Dimmed);
