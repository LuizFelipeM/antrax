using System.Globalization;
using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

/// <summary>
/// Plays one scripted full match from the lobby back to the lobby.
/// One headless client opens every connection for a 1v1 or a 3v3 match.
/// </summary>
internal sealed class HarnessMatchClient : IDisposable
{
    private const int MaxScale = 8;
    private const double ArrivalMeters = 0.2;
    private const double CoverClearanceMeters = 0.8;
    private static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(10);

    private static readonly (bool W, bool A, bool S, bool D)[] Directions =
    [
        (true, false, false, false),
        (false, true, false, false),
        (false, false, true, false),
        (false, false, false, true),
        (true, true, false, false),
        (true, false, false, true),
        (false, true, true, false),
        (false, false, true, true),
    ];

    private static readonly (double X, double Y)[] Waypoints = BuildWaypoints();

    private readonly List<Peer> _peers = [];
    private readonly CancellationToken _token;
    private readonly string _host;
    private readonly int _port;
    private readonly int _scale;
    private readonly string _label;
    private Peer[] _teamOne = [];
    private Peer[] _teamTwo = [];

    private HarnessMatchClient(int size, CancellationToken token)
    {
        _token = token;
        _label = size == 2 ? "1v1" : "3v3";
        _host = System.Environment.GetEnvironmentVariable("ANTRAX_HOST") ?? ProtocolDefaults.Host;
        _port = ReadInt("ANTRAX_PORT", ProtocolDefaults.Port, 1, 65535);
        _scale = ReadInt("ANTRAX_HARNESS_MATCH_SCALE", 1, 1, MaxScale);
    }

    private Peer Observer => _peers[0];

    private bool Full => _peers.Count == ProtocolDefaults.FullRosterSize;

    public static async Task RunAsync(int size)
    {
        Require(size is 2 or ProtocolDefaults.FullRosterSize, $"Unsupported match size {size}");
        var scale = ReadInt("ANTRAX_HARNESS_MATCH_SCALE", 1, 1, MaxScale);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(150 + (300.0 / scale)));
        using var harness = new HarnessMatchClient(size, timeout.Token);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        Task? keepAlive = null;
        try
        {
            for (var i = 0; i < size; i++)
            {
                harness._peers.Add(await harness.JoinAsync($"harness-match-{harness._label}-{i}"));
            }

            keepAlive = harness.KeepAliveAsync(stop.Token);
            var match = harness.PlayAsync();
            if (await Task.WhenAny(match, keepAlive) == keepAlive)
            {
                await timeout.CancelAsync();
                try
                {
                    await match;
                }
                catch (Exception ex) when (ex is OperationCanceledException or InvalidOperationException or IOException)
                {
                    // The keepalive failure below is the cause to report.
                }
                await keepAlive;
            }

            await match;
        }
        finally
        {
            await stop.CancelAsync();
            if (keepAlive is not null)
            {
                try
                {
                    await keepAlive;
                }
                catch (OperationCanceledException)
                {
                    // The keepalive stops with the match.
                }
                catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
                {
                    GD.PrintErr($"HARNESS_MATCH_KEEPALIVE: {ex.Message}");
                }
            }
        }
    }

    public void Dispose()
    {
        foreach (var peer in _peers)
        {
            peer.Dispose();
        }
    }

    private async Task PlayAsync()
    {
        await AssertLobbyAsync("CLIENT_MATCH_LOBBY");
        await AssertControlRejectedAsync();

        (_teamOne, _teamTwo) = await StartMatchAsync();
        GD.Print($"CLIENT_MATCH_START match={_label} players={_peers.Count}");
        await PickAsync();

        await StartRoundAsync(1, swapped: false, conquerScore: 0, protectScore: 0);
        await SecureRoundAsync();
        await EndRoundAsync(1, LobbySides.Conquer, RoundEndOrder.Objective, 1, 0);

        await StartRoundAsync(2, swapped: false, conquerScore: 1, protectScore: 0);
        await EliminationRoundAsync();
        await EndRoundAsync(2, LobbySides.Conquer, RoundEndOrder.Elimination, 2, 0);

        await StartRoundAsync(3, swapped: true, conquerScore: 0, protectScore: 2);
        GD.Print($"CLIENT_MATCH_SWAP match={_label} round=3 score=0-2");
        await DefuseRoundAsync();
        await EndMatchAsync();

        await AssertLobbyAsync("CLIENT_MATCH_RETURN_LOBBY");
        await StartMatchAsync();
        GD.Print($"CLIENT_MATCH_REMATCH match={_label} score=0-0 picks=none");
    }

    private async Task AssertLobbyAsync(string marker)
    {
        var phase = await QueryAsync(Observer, MessageTypes.Phase);
        Require(phase.Phase == MatchPhases.Lobby && phase.Round == 0 && phase.CanFight == false && phase.Side is null,
            $"Expected a clean lobby, got {phase.Phase} round={phase.Round} winner={phase.Side}");
        await AssertScoreAsync(0, 0);

        var sides = await QueryAsync(Observer, MessageTypes.Sides);
        Require(sides.Swapped == false, "The side swap stayed set in the lobby");
        var lobby = await SendAsync(Observer, new ProtocolMessage { Type = MessageTypes.Lobby }, MessageTypes.LobbyState);
        Require(lobby.Phase == LobbyPhases.Lobby, $"Lobby state reported {lobby.Phase}");
        foreach (var players in new[] { sides.Players ?? [], lobby.Players ?? [] })
        {
            Require(players.Count == _peers.Count, $"Lobby listed {players.Count} players, expected {_peers.Count}");
            foreach (var peer in _peers)
            {
                var entry = players.SingleOrDefault(player => player.PlayerId == peer.Id);
                Require(entry is not null && entry.Name == peer.Name, $"Lobby lost player {peer.Id} {peer.Name}");
                Require(entry!.Ready == false && entry.Side is null, $"Player {peer.Id} kept ready or a side in the lobby");
            }
        }

        var combat = await CombatAsync(Observer);
        Require((combat.Players ?? []).All(player => player.Character is null && player.OnMap != true), "Characters or bodies stayed in the lobby");
        Require(combat.RoundEndCause is null && combat.Side is null, "The last round result stayed in the lobby");
        Require((await BombAsync(Observer)).BombState == BombStates.None, "A bomb existed in the lobby");
        GD.Print($"{marker} match={_label} players={_peers.Count}");
    }

    private async Task AssertControlRejectedAsync()
    {
        await ExpectErrorAsync(Observer, new ProtocolMessage { Type = MessageTypes.Score, ConquerScore = ProtocolDefaults.WinsToTakeMatch }, "client cannot set score");
        await ExpectErrorAsync(Observer, new ProtocolMessage { Type = MessageTypes.Sides, Swapped = true }, "client cannot set side swap");
        await ExpectErrorAsync(Observer, new ProtocolMessage { Type = MessageTypes.Phase, Round = 3 }, "client cannot set round");
        await ExpectErrorAsync(Observer, new ProtocolMessage { Type = MessageTypes.Ready, PlayerId = _peers[1].Id }, "client cannot choose playerId");
        GD.Print($"CLIENT_MATCH_CONTROL_REJECTED match={_label}");
    }

    private async Task<(Peer[] Conquer, Peer[] Protect)> StartMatchAsync()
    {
        for (var i = 0; i < _peers.Count; i++)
        {
            var reply = await SendAsync(_peers[i], new ProtocolMessage { Type = MessageTypes.Ready }, MessageTypes.LobbyState);
            var expected = i == _peers.Count - 1 ? LobbyPhases.Started : LobbyPhases.Lobby;
            Require(reply.Phase == expected, $"After {i + 1} ready players the lobby was {reply.Phase}");
        }

        var phase = await QueryAsync(Observer, MessageTypes.Phase);
        Require(phase.Phase == MatchPhases.MatchStart && phase.Round == 0 && phase.CanFight == false && phase.Side is null,
            $"Expected a fresh match start, got {phase.Phase} round={phase.Round}");
        AssertTimer(await QueryAsync(Observer, MessageTypes.Timer), ProtocolDefaults.MatchStartSeconds);
        await AssertScoreAsync(0, 0);

        var sides = await QueryAsync(Observer, MessageTypes.Sides);
        Require(sides.Swapped == false, "A new match started swapped");
        var conquer = _peers.Where(peer => Of(sides, peer).Side == LobbySides.Conquer).OrderBy(peer => peer.Id).ToArray();
        var protect = _peers.Where(peer => Of(sides, peer).Side == LobbySides.Protect).OrderBy(peer => peer.Id).ToArray();
        Require(conquer.Length == _peers.Count / 2 && protect.Length == conquer.Length, $"Sides were uneven: {conquer.Length}v{protect.Length}");

        var combat = await CombatAsync(Observer);
        Require(_peers.All(peer => Of(combat, peer).Character is null), "A match started with a character already picked");
        return (conquer, protect);
    }

    private async Task PickAsync()
    {
        Character[] one = Full ? [Characters.Brakk, Characters.Vexa, Characters.Oryn] : [Characters.Brakk];
        Character[] two = Full ? [Characters.Brakk, Characters.Vexa, Characters.Oryn] : [Characters.Oryn];
        foreach (var (team, picks) in new[] { (_teamOne, one), (_teamTwo, two) })
        {
            for (var i = 0; i < team.Length; i++)
            {
                team[i].Character = picks[i];
                var reply = await SendAsync(team[i], new ProtocolMessage { Type = MessageTypes.Character, Character = picks[i].Id }, MessageTypes.Combat);
                Require(Of(reply, team[i]).Character == picks[i].Id, $"Player {team[i].Id} could not pick {picks[i].Id}");
            }
        }

        GD.Print($"CLIENT_MATCH_PICKS match={_label} teamOne={string.Join(',', one.Select(c => c.Id))} teamTwo={string.Join(',', two.Select(c => c.Id))}");
    }

    private async Task StartRoundAsync(int round, bool swapped, int conquerScore, int protectScore)
    {
        var phase = await WaitPhaseAsync(MatchPhases.RoundLive, round);
        Require(phase.CanFight == true, $"Round {round} started without fighting allowed");
        AssertTimer(await QueryAsync(Observer, MessageTypes.Timer), ProtocolDefaults.RoundSeconds);

        var views = await Task.WhenAll(_peers.Select(ReadViewAsync));
        var view = views[0];
        Require(views.All(other => other == view), $"Players saw different match state in round {round}: {string.Join(" | ", views.Distinct())}");
        Require(view.Phase == MatchPhases.RoundLive && view.Round == round, $"Expected live round {round}, got {view.Phase} {view.Round}");
        Require(view.Swapped == swapped, $"Round {round} reported swapped={view.Swapped}");
        Require(view.ConquerScore == conquerScore && view.ProtectScore == protectScore,
            $"Round {round} started at {view.ConquerScore}-{view.ProtectScore}, expected {conquerScore}-{protectScore}");

        var sides = await QueryAsync(Observer, MessageTypes.Sides);
        var combat = await CombatAsync(Observer);
        Require(combat.Players?.Count == _peers.Count, $"Round {round} had {combat.Players?.Count} bodies");
        Require(combat.Projectiles is { Count: 0 }, $"Round {round} started with projectiles");
        var conquer = swapped ? _teamTwo : _teamOne;
        var protect = swapped ? _teamOne : _teamTwo;
        foreach (var (team, side) in new[] { (conquer, LobbySides.Conquer), (protect, LobbySides.Protect) })
        {
            for (var slot = 0; slot < team.Length; slot++)
            {
                var peer = team[slot];
                var entry = Of(sides, peer);
                Require(entry.Side == side && entry.CanPlay == true, $"Player {peer.Id} was {entry.Side} in round {round}, expected {side}");
                var body = Of(combat, peer);
                Require(body.OnMap == true && body.Side == side, $"Player {peer.Id} was not on the map for {side} in round {round}");
                Require(body.X == ArenaMap.SpawnXForSide(side) && body.Y == ArenaMap.SlotY[slot],
                    $"Player {peer.Id} spawned at ({body.X}, {body.Y}) in round {round}");
                Require(body.Character == peer.Character!.Id, $"Player {peer.Id} played {body.Character} in round {round}");
                Require(body.Alive == true && body.Health == peer.Character.Health && body.MaxHealth == peer.Character.Health,
                    $"Player {peer.Id} started round {round} with {body.Health} health");
                Require(body.Cooldown == 0 && body.AttackCount == 0, $"Player {peer.Id} started round {round} without a ready attack");
            }
        }

        foreach (var peer in new[] { conquer[0], protect[0] })
        {
            var bomb = await BombAsync(peer);
            Require(bomb.BombState == BombStates.Floor && bomb.X == BombRules.SpawnX && bomb.Y == BombRules.SpawnY && bomb.CarrierId is null,
                $"Round {round} started with the bomb {bomb.BombState} at ({bomb.X}, {bomb.Y})");
        }
    }

    private async Task SecureRoundAsync()
    {
        var carrier = _teamOne[0];
        if (Full)
        {
            var finder = _teamOne[1];
            await Task.WhenAll(PickUpAsync(finder), WalkAsync(carrier, -13.5, 0));
            var target = Of(await CombatAsync(finder), carrier);
            await SendAsync(finder, new ProtocolMessage { Type = MessageTypes.Aim, AimX = target.X, AimY = target.Y }, MessageTypes.Arena);
            var thrown = await SendAsync(finder, new ProtocolMessage { Type = MessageTypes.BombThrow }, MessageTypes.Bomb);
            Require(thrown.BombState == BombStates.Thrown && thrown.CarrierId is null, $"The throw left the bomb {thrown.BombState}");
            var caught = await WaitBombAsync(finder, bomb => bomb.BombState != BombStates.Thrown, 5);
            Require(caught.CarrierId == carrier.Id, $"The handoff ended {caught.BombState} with carrier {caught.CarrierId}");
            GD.Print($"CLIENT_MATCH_HANDOFF match={_label} from=vexa to=brakk");
        }
        else
        {
            await PickUpAsync(carrier);
        }

        var site = BombRules.SiteA;
        await WalkAsync(carrier, site.X - 1.5, site.Y - 2.25);
        var planted = await PlantAsync(carrier, site);
        Require(planted.SecureMs is > 0 and <= BombRules.SecureMilliseconds, $"secureMs was {planted.SecureMs}");
        var timer = await QueryAsync(_teamTwo[0], MessageTypes.Timer);
        Require(timer.Timer == 0, $"timer reported {timer.Timer} after a plant");
        var seen = await BombAsync(_teamTwo[0]);
        Require(seen.BombState == BombStates.Planted && seen.SiteId == site.Id, "Protect did not see the planted bomb");
        GD.Print($"CLIENT_MATCH_PLANT match={_label} round=1 site={site.Id}");
    }

    private async Task EliminationRoundAsync()
    {
        // Each attacker takes its own lane. Brakk meets the weakest target so one death comes first.
        var lanes = _teamOne.Select((attacker, i) => (Attacker: attacker, Target: _teamTwo[_teamTwo.Length - 1 - i], Y: Full ? (i - 1) * 5.25 : 0)).ToArray();
        await Task.WhenAll(lanes.SelectMany(lane => new[]
        {
            WalkAsync(lane.Attacker, -1.2, lane.Y),
            WalkAsync(lane.Target, 1.2, lane.Y),
        }));

        if (!Full)
        {
            await FightAsync(lanes[0].Attacker, lanes[0].Target);
            return;
        }

        var gates = lanes.Skip(1).Select(_ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).ToArray();
        var fights = lanes.Select((lane, i) => FightAsync(lane.Attacker, lane.Target, i == 0 ? null : gates[i - 1].Task)).ToArray();
        try
        {
            for (var i = 0; i < lanes.Length - 1; i++)
            {
                await fights[i];
                var victim = lanes[i].Target;
                var state = await CombatAsync(Observer);
                Require(state.Phase == MatchPhases.RoundLive, $"The round ended after {i + 1} deaths with {state.RoundEndCause}");
                Require(Of(state, victim).Alive == false && Of(state, victim).Health == 0, $"Player {victim.Id} was not dead");
                var alive = _teamTwo.Count(peer => Of(state, peer).Alive == true);
                Require(alive == _teamTwo.Length - 1 - i, $"{alive} enemies were alive after {i + 1} deaths");
                await ExpectErrorAsync(victim, new ProtocolMessage { Type = MessageTypes.Move, W = true }, "cannot move while dead");
                await ExpectErrorAsync(victim, new ProtocolMessage { Type = MessageTypes.Attack, AimX = 0, AimY = 0 }, "cannot fight while dead");
                GD.Print($"CLIENT_MATCH_PARTIAL match={_label} alive={alive}");
                gates[i].TrySetResult();
            }

            await fights[^1];
        }
        finally
        {
            foreach (var gate in gates)
            {
                gate.TrySetResult();
            }

            try
            {
                await Task.WhenAll(fights);
            }
            catch (Exception ex) when (ex is OperationCanceledException or InvalidOperationException or IOException)
            {
                // The failure that left the loop above is the one to report.
            }
        }
    }

    private async Task DefuseRoundAsync()
    {
        var site = BombRules.SiteB;
        var carrier = _teamTwo[0];
        var defuser = _teamOne[0];
        var (plantX, plantY) = (site.X - 1.5, site.Y + 2.25);

        if (Full)
        {
            var fallen = _teamTwo[2];
            var approach = new[]
            {
                WalkAsync(_teamOne[0], -7.2, 0),
                WalkAsync(_teamOne[1], -5.25, 2.25),
                WalkAsync(_teamOne[2], -5.25, -2.25),
                WalkAsync(carrier, -15, -4.5),
            };
            await Task.WhenAll(approach.Append(CarryAsync(fallen, -9, 0)));
            var dying = Of(await CombatAsync(Observer), fallen);
            await Task.WhenAll(_teamOne.Select(attacker => FightAsync(attacker, fallen)));
            var dropped = await BombAsync(carrier);
            Require(dropped.Phase == MatchPhases.RoundLive && dropped.BombState == BombStates.Floor && dropped.X == dying.X && dropped.Y == dying.Y,
                $"After the carrier died the bomb was {dropped.BombState} at ({dropped.X}, {dropped.Y})");
            await Task.WhenAll(PickUpAsync(carrier), WalkAsync(defuser, plantX + 1.5, plantY - 0.75));
            GD.Print($"CLIENT_MATCH_DROP match={_label} from=oryn to=brakk");
            await WalkAsync(carrier, plantX, plantY);
        }
        else
        {
            await Task.WhenAll(CarryAsync(carrier, plantX, plantY), WalkAsync(defuser, plantX + 1.5, plantY - 0.75));
        }

        await PlantAsync(carrier, site);
        GD.Print($"CLIENT_MATCH_PLANT match={_label} round=3 site={site.Id}");
        var defuse = await SendAsync(defuser, new ProtocolMessage { Type = MessageTypes.BombDefuse, Held = true }, MessageTypes.Bomb);
        Require(defuse.BombAction == BombActions.Defuse && defuse.ActorId == defuser.Id, "The defuse did not start");
    }

    private async Task EndRoundAsync(int round, string winner, string cause, int conquerScore, int protectScore)
    {
        var ended = await WaitRoundEndAsync();
        Require(ended.Side == winner && ended.RoundEndCause == cause, $"Round {round} ended {ended.Side} by {ended.RoundEndCause}, expected {winner} by {cause}");
        Require(ended.BombState == BombStates.None, $"The bomb stayed after round {round}");
        Require(ended.CanFight == false, $"Fighting stayed allowed after round {round}");

        var phase = await WaitPhaseAsync(MatchPhases.Intermission, round);
        Require(phase.CanFight == false && phase.Side == winner, $"Intermission after round {round} reported {phase.Side}");
        await AssertScoreAsync(conquerScore, protectScore);
        AssertTimer(await QueryAsync(Observer, MessageTypes.Timer), ProtocolDefaults.IntermissionSeconds);
        var sides = await QueryAsync(Observer, MessageTypes.Sides);
        Require(sides.Swapped == false && _teamOne.All(peer => Of(sides, peer).Side == LobbySides.Conquer), $"Sides changed during intermission {round}");
        await ExpectErrorAsync(_teamOne[0], new ProtocolMessage { Type = MessageTypes.Attack, AimX = 0, AimY = 0 }, "cannot fight in this phase");
        GD.Print($"CLIENT_MATCH_ROUND match={_label} round={round} winner={winner} cause={cause} score={conquerScore}-{protectScore}");
    }

    private async Task EndMatchAsync()
    {
        var ended = await WaitRoundEndAsync();
        var seen = "server-log";
        if (ended.Phase != MatchPhases.Lobby)
        {
            Require(ended.Phase is MatchPhases.RoundEnd or MatchPhases.MatchEnd or MatchPhases.ReturnToLobby, $"Round 3 led to {ended.Phase}");
            Require(ended.Side == LobbySides.Protect && ended.RoundEndCause == RoundEndOrder.Objective, $"Round 3 ended {ended.Side} by {ended.RoundEndCause}");
            Require(ended.BombState == BombStates.None, "The bomb stayed after round 3");
            var score = await QueryAsync(Observer, MessageTypes.Score);
            var after = await CombatAsync(Observer);
            if (after.Phase != MatchPhases.Lobby)
            {
                Require(score.ConquerScore == 0 && score.ProtectScore == ProtocolDefaults.WinsToTakeMatch, $"The match ended {score.ConquerScore}-{score.ProtectScore}");
                seen = "client";
            }
        }

        var deadline = Deadline(60);
        while (true)
        {
            var state = await CombatAsync(Observer);
            if (state.Phase == MatchPhases.Lobby)
            {
                break;
            }

            Require(state.Phase is MatchPhases.RoundEnd or MatchPhases.MatchEnd or MatchPhases.ReturnToLobby, $"Match end led to {state.Phase}");
            Require(DateTime.UtcNow < deadline, $"The match stayed in {state.Phase}");
            await Task.Delay(20, _token);
        }

        GD.Print($"CLIENT_MATCH_END match={_label} round=3 winner=protect cause=objective score=0-3 seenBy={seen}");
    }

    private async Task CarryAsync(Peer carrier, double x, double y)
    {
        await PickUpAsync(carrier);
        await WalkAsync(carrier, x, y);
        Require((await BombAsync(carrier)).CarrierId == carrier.Id, $"Player {carrier.Id} lost the bomb on the way");
    }

    private async Task PickUpAsync(Peer carrier)
    {
        var bomb = await BombAsync(carrier);
        Require(bomb.BombState == BombStates.Floor, $"No bomb on the floor to pick up: {bomb.BombState}");
        await WalkAsync(carrier, bomb.X!.Value, bomb.Y!.Value);
        var carried = await WaitBombAsync(carrier, state => state.BombState == BombStates.Carried, 3);
        Require(carried.CarrierId == carrier.Id, $"Player {carried.CarrierId} picked up the bomb instead of {carrier.Id}");
    }

    private async Task<ProtocolMessage> PlantAsync(Peer carrier, BombSite site)
    {
        var started = await SendAsync(carrier, new ProtocolMessage { Type = MessageTypes.BombPlant, Held = true }, MessageTypes.Bomb);
        Require(started.BombAction == BombActions.Plant && started.ActorId == carrier.Id && started.SiteId == site.Id, $"The plant on {site.Id} did not start");
        var planted = await WaitBombAsync(carrier, bomb => bomb.BombState == BombStates.Planted, Scaled(BombRules.PlantMilliseconds) + 5);
        Require(planted.SiteId == site.Id && planted.CarrierId is null, $"The bomb was planted on {planted.SiteId}");
        return planted;
    }

    private async Task FightAsync(Peer attacker, Peer target, Task? finishAfter = null)
    {
        var character = attacker.Character!;
        var deadline = Deadline(20);
        while (true)
        {
            var state = await CombatAsync(attacker);
            if (state.Phase != MatchPhases.RoundLive)
            {
                return;
            }

            var enemy = Of(state, target);
            if (enemy.Alive == false)
            {
                return;
            }

            Require(DateTime.UtcNow < deadline, $"Player {attacker.Id} could not kill player {target.Id}, who had {enemy.Health} health");
            var cooldown = Of(state, attacker).Cooldown ?? 0;
            if (cooldown > 0)
            {
                await Task.Delay((int)(cooldown * 1000) + 25, _token);
                continue;
            }

            // Hold the finishing blow until the partial elimination has been checked.
            if (finishAfter is { IsCompleted: false } && enemy.Health <= character.Damage * 2)
            {
                await finishAfter.WaitAsync(_token);
                continue;
            }

            var reply = await ExchangeAsync(attacker, new ProtocolMessage { Type = MessageTypes.Attack, AimX = enemy.X, AimY = enemy.Y });
            if (reply.Type == MessageTypes.Error && reply.Error is "attack on cooldown" or "cannot fight in this phase")
            {
                await Task.Delay(20, _token);
                continue;
            }

            Require(reply.Type == MessageTypes.Combat, $"Attack failed: {reply.Type} {reply.Error}");
            await Task.Delay(40, _token);
        }
    }

    private async Task WalkAsync(Peer peer, double x, double y)
    {
        var self = Of(await CombatAsync(peer), peer);
        foreach (var (stepX, stepY) in Route(self.X!.Value, self.Y!.Value, x, y))
        {
            self = await WalkLegAsync(peer, self, stepX, stepY);
        }
    }

    private async Task<SessionPlayer> WalkLegAsync(Peer peer, SessionPlayer self, double x, double y)
    {
        var speed = peer.Character!.SpeedMetersPerSecond;
        var deadline = Deadline(15);
        (bool W, bool A, bool S, bool D) held = default;
        while (true)
        {
            var dx = x - self.X!.Value;
            var dy = y - self.Y!.Value;
            var remaining = Math.Sqrt((dx * dx) + (dy * dy));
            if (remaining < ArrivalMeters)
            {
                if (held == default)
                {
                    return self;
                }

                held = default;
                self = Of(await MoveAsync(peer, held), peer);
                continue;
            }

            Require(DateTime.UtcNow < deadline, $"Player {peer.Id} could not walk to ({x}, {y}) from ({self.X}, {self.Y})");
            var keys = KeysToward(dx, dy);
            if (keys != held)
            {
                held = keys;
                self = Of(await MoveAsync(peer, keys), peer);
            }

            var dir = ArenaMap.ScreenRelativeMove(keys.W, keys.A, keys.S, keys.D);
            var along = Math.Max(0, (dx * dir.X) + (dy * dir.Y));
            await Task.Delay((int)Math.Clamp(along / speed * 1000 * 0.6, 10, 80), _token);
            self = Of(await CombatAsync(peer), peer);
        }
    }

    private static List<(double X, double Y)> Route(double fromX, double fromY, double toX, double toY)
    {
        if (Clear(fromX, fromY, toX, toY))
        {
            return [(toX, toY)];
        }

        var nodes = new List<(double X, double Y)> { (fromX, fromY), (toX, toY) };
        nodes.AddRange(Waypoints);
        var cost = Enumerable.Repeat(double.MaxValue, nodes.Count).ToArray();
        var previous = new int[nodes.Count];
        var done = new bool[nodes.Count];
        cost[0] = 0;
        while (true)
        {
            var current = Enumerable.Range(0, nodes.Count).Where(i => !done[i]).MinBy(i => cost[i]);
            Require(cost[current] < double.MaxValue, $"No route from ({fromX}, {fromY}) to ({toX}, {toY})");
            if (current == 1)
            {
                break;
            }

            done[current] = true;
            for (var next = 1; next < nodes.Count; next++)
            {
                var (ax, ay) = nodes[current];
                var (bx, by) = nodes[next];
                var total = cost[current] + BombRules.Distance(ax, ay, bx, by);
                if (!done[next] && total < cost[next] && Clear(ax, ay, bx, by))
                {
                    cost[next] = total;
                    previous[next] = current;
                }
            }
        }

        var path = new List<(double X, double Y)>();
        for (var i = 1; i != 0; i = previous[i])
        {
            path.Insert(0, nodes[i]);
        }

        return path;
    }

    private static bool Clear(double fromX, double fromY, double toX, double toY)
    {
        var length = BombRules.Distance(fromX, fromY, toX, toY);
        return length <= 0
            || CombatGeometry.ObstacleDistance(fromX, fromY, (toX - fromX) / length, (toY - fromY) / length, length, CoverClearanceMeters, fromX, fromY) is null;
    }

    private static (double X, double Y)[] BuildWaypoints()
    {
        const double offsetX = ArenaMap.CoverHalfLengthMeters + CoverClearanceMeters + 0.6;
        const double offsetY = ArenaMap.CoverHalfThicknessMeters + CoverClearanceMeters + 0.6;
        return ArenaMap.CoverCenters
            .SelectMany(cover => new[] { (cover.X - offsetX, cover.Y - offsetY), (cover.X + offsetX, cover.Y - offsetY), (cover.X - offsetX, cover.Y + offsetY), (cover.X + offsetX, cover.Y + offsetY) })
            .ToArray();
    }

    private async Task<MatchView> ReadViewAsync(Peer peer)
    {
        var phase = await QueryAsync(peer, MessageTypes.Phase);
        var sides = await QueryAsync(peer, MessageTypes.Sides);
        var score = await QueryAsync(peer, MessageTypes.Score);
        var roster = string.Join(',', (sides.Players ?? []).Select(player => $"{player.PlayerId}:{player.Side}:{player.CanPlay}"));
        return new MatchView(phase.Phase, phase.Round, sides.Swapped, score.ConquerScore, score.ProtectScore, roster);
    }

    private async Task AssertScoreAsync(int conquerScore, int protectScore)
    {
        var score = await QueryAsync(Observer, MessageTypes.Score);
        Require(score.ConquerScore == conquerScore && score.ProtectScore == protectScore,
            $"Score was {score.ConquerScore}-{score.ProtectScore}, expected {conquerScore}-{protectScore}");
    }

    private void AssertTimer(ProtocolMessage timer, int seconds)
    {
        var slack = Math.Max(5, _scale * 2);
        Require(timer.Timer <= seconds && timer.Timer >= seconds - slack, $"timer was {timer.Timer}, expected near {seconds}");
    }

    private async Task<ProtocolMessage> WaitPhaseAsync(string phase, int round)
    {
        var deadline = Deadline(Scaled(ProtocolDefaults.IntermissionSeconds * 1000) + 60);
        while (true)
        {
            var state = await CombatAsync(Observer);
            if (state.Phase == phase)
            {
                var current = await QueryAsync(Observer, MessageTypes.Phase);
                Require(current.Phase == phase && current.Round == round, $"Expected {phase} in round {round}, got {current.Phase} in round {current.Round}");
                return current;
            }

            Require(state.Phase is not (MatchPhases.Lobby or MatchPhases.MatchEnd or MatchPhases.ReturnToLobby), $"The match reached {state.Phase} before {phase} in round {round}");
            Require(DateTime.UtcNow < deadline, $"Timed out in {state.Phase} waiting for {phase} in round {round}");
            await Task.Delay(20, _token);
        }
    }

    private async Task<ProtocolMessage> WaitRoundEndAsync()
    {
        var deadline = Deadline(Scaled(BombRules.SecureMilliseconds) + 15);
        while (true)
        {
            var bomb = await BombAsync(Observer);
            if (bomb.Phase != MatchPhases.RoundLive)
            {
                var combat = await CombatAsync(Observer);
                bomb.CanFight = combat.CanFight;
                return bomb;
            }

            Require(DateTime.UtcNow < deadline, $"The round did not end. Bomb {bomb.BombState} action={bomb.BombAction}");
            await Task.Delay(10, _token);
        }
    }

    private async Task<ProtocolMessage> WaitBombAsync(Peer peer, Func<ProtocolMessage, bool> done, double seconds)
    {
        var deadline = Deadline(seconds);
        while (true)
        {
            var bomb = await BombAsync(peer);
            if (done(bomb))
            {
                return bomb;
            }

            Require(bomb.Phase == MatchPhases.RoundLive, $"The round ended while waiting for the bomb: {bomb.Side} by {bomb.RoundEndCause}");
            Require(DateTime.UtcNow < deadline, $"Bomb stayed {bomb.BombState} action={bomb.BombAction} carrier={bomb.CarrierId} at ({bomb.X}, {bomb.Y})");
            await Task.Delay(15, _token);
        }
    }

    private async Task KeepAliveAsync(CancellationToken stop)
    {
        while (true)
        {
            await Task.Delay(TimeSpan.FromSeconds(2), stop);
            foreach (var peer in _peers)
            {
                if (DateTime.UtcNow - peer.LastSent > KeepAlive)
                {
                    var pong = await SendAsync(peer, new ProtocolMessage { Type = MessageTypes.Ping, Id = "match-keepalive" }, MessageTypes.Pong);
                    Require(pong.Id == "match-keepalive" && pong.PlayerId == peer.Id, $"Player {peer.Id} got a wrong pong");
                }
            }
        }
    }

    private async Task<Peer> JoinAsync(string name)
    {
        var channel = await LiveGameClient.OpenAsync(_host, _port, _token);
        try
        {
            await channel.SendAsync(new ProtocolMessage { Type = MessageTypes.Join, Name = name }, _token);
            var ack = await channel.ReceiveAsync(_token);
            Require(ack.Type == MessageTypes.JoinAck && ack.Ok == true && ack.PlayerId is not null && ack.Name == name, $"Join failed for {name}: {ack.Error}");
            Require(_peers.All(peer => peer.Id != ack.PlayerId), $"Player id {ack.PlayerId} was reused");
            return new Peer(channel, ack.PlayerId!.Value, name);
        }
        catch
        {
            channel.Dispose();
            throw;
        }
    }

    private Task<ProtocolMessage> QueryAsync(Peer peer, string type)
    {
        return SendAsync(peer, new ProtocolMessage { Type = type }, type);
    }

    private Task<ProtocolMessage> CombatAsync(Peer peer) => QueryAsync(peer, MessageTypes.Combat);

    private Task<ProtocolMessage> BombAsync(Peer peer) => QueryAsync(peer, MessageTypes.Bomb);

    private Task<ProtocolMessage> MoveAsync(Peer peer, (bool W, bool A, bool S, bool D) keys)
    {
        return SendAsync(peer, new ProtocolMessage { Type = MessageTypes.Move, W = keys.W, A = keys.A, S = keys.S, D = keys.D }, MessageTypes.Arena);
    }

    private async Task<ProtocolMessage> SendAsync(Peer peer, ProtocolMessage message, string expected)
    {
        var reply = await ExchangeAsync(peer, message);
        Require(reply.Type == expected, $"Player {peer.Id} expected {expected} after {message.Type}, got {reply.Type} {reply.Error}");
        return reply;
    }

    private async Task ExpectErrorAsync(Peer peer, ProtocolMessage message, string error)
    {
        var reply = await ExchangeAsync(peer, message);
        Require(reply.Type == MessageTypes.Error && reply.Error == error, $"Expected error '{error}' after {message.Type}, got {reply.Type} {reply.Error}");
    }

    private async Task<ProtocolMessage> ExchangeAsync(Peer peer, ProtocolMessage message)
    {
        // One request at a time per connection, so the keepalive cannot mix replies.
        await peer.Gate.WaitAsync(_token);
        try
        {
            var reply = await LiveGameClient.ExchangeAsync(peer.Channel, message, _token);
            peer.LastSent = DateTime.UtcNow;
            return reply;
        }
        finally
        {
            peer.Gate.Release();
        }
    }

    private double Scaled(int gameMilliseconds) => gameMilliseconds / 1000.0 / _scale;

    private static DateTime Deadline(double seconds) => DateTime.UtcNow.AddSeconds(seconds);

    private static SessionPlayer Of(ProtocolMessage state, Peer peer)
    {
        var player = state.Players?.SingleOrDefault(entry => entry.PlayerId == peer.Id);
        Require(player is not null, $"{state.Type} did not list player {peer.Id}");
        return player!;
    }

    private static (bool W, bool A, bool S, bool D) KeysToward(double x, double y)
    {
        return Directions.MaxBy(keys =>
        {
            var move = ArenaMap.ScreenRelativeMove(keys.W, keys.A, keys.S, keys.D);
            return (move.X * x) + (move.Y * y);
        });
    }

    private static int ReadInt(string name, int fallback, int min, int max)
    {
        var raw = System.Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return fallback;
        }

        Require(int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value >= min && value <= max, $"Invalid {name}: {raw}");
        return value;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private sealed record MatchView(string? Phase, int? Round, bool? Swapped, int? ConquerScore, int? ProtectScore, string Roster);

    private sealed class Peer(IGameClient channel, int id, string name) : IDisposable
    {
        private long _lastSent = DateTime.UtcNow.Ticks;

        public IGameClient Channel { get; } = channel;

        public int Id { get; } = id;

        public string Name { get; } = name;

        public SemaphoreSlim Gate { get; } = new(1, 1);

        public DateTime LastSent
        {
            get => new(Interlocked.Read(ref _lastSent), DateTimeKind.Utc);
            set => Interlocked.Exchange(ref _lastSent, value.Ticks);
        }

        public Character? Character { get; set; }

        public void Dispose()
        {
            Channel.Dispose();
            Gate.Dispose();
        }
    }
}
