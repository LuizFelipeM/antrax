using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

/// <summary>
/// Drives several connections from one headless client to prove the combat slice.
/// </summary>
internal sealed class HarnessCombatClient : IDisposable
{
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

    private readonly List<Peer> _peers = [];
    private readonly CancellationToken _token;
    private readonly string _host;
    private readonly int _port;
    private readonly CombatView _view;

    private HarnessCombatClient(CombatView view, CancellationToken token)
    {
        _view = view;
        _token = token;
        _host = System.Environment.GetEnvironmentVariable("ANTRAX_HOST") ?? ProtocolDefaults.Host;
        var raw = System.Environment.GetEnvironmentVariable("ANTRAX_PORT");
        _port = int.TryParse(raw, out var port) ? port : ProtocolDefaults.Port;
    }

    public static async Task RunAsync(Node host)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(150));
        var view = new CombatView();
        host.AddChild(view);
        using var harness = new HarnessCombatClient(view, timeout.Token);
        await harness.RunMatchAsync();
        view.QueueFree();
    }

    public void Dispose()
    {
        foreach (var peer in _peers)
        {
            peer.Channel.Dispose();
        }
    }

    private async Task RunMatchAsync()
    {
        await AssertUnjoinedAsync();
        var peers = new List<Peer>();
        for (var i = 0; i < 4; i++)
        {
            peers.Add(await JoinAsync($"harness-combat-{i}"));
        }

        var first = peers[0];
        await AssertTrustBoundaryAsync(first);
        await ExpectErrorAsync(first, Pick(Characters.Vexa), "cannot change character now");
        foreach (var peer in peers)
        {
            await SendAsync(peer, new ProtocolMessage { Type = MessageTypes.Ready }, MessageTypes.LobbyState);
        }

        var start = await WaitPhaseAsync(first, MatchPhases.MatchStart);
        var conquer = peers.Where(p => Of(start, p).Side == LobbySides.Conquer).OrderBy(p => p.Id).ToArray();
        var protect = peers.Where(p => Of(start, p).Side == LobbySides.Protect).OrderBy(p => p.Id).ToArray();
        Require(conquer.Length == 2 && protect.Length == 2, "Expected a 2v2 match");
        var (brakk, vexa, oryn, fallback) = (conquer[0], conquer[1], protect[0], protect[1]);

        await ExpectErrorAsync(brakk, new ProtocolMessage { Type = MessageTypes.Character, Character = "nobody" }, "unknown character");
        await ExpectErrorAsync(brakk, new ProtocolMessage { Type = MessageTypes.Attack }, "cannot fight in this phase");
        await SendAsync(brakk, Pick(Characters.Brakk), MessageTypes.Combat);
        await ExpectErrorAsync(vexa, Pick(Characters.Brakk), "character already taken");
        await ExpectErrorAsync(brakk, Pick(Characters.Oryn), "cannot change character now");
        var picking = await CombatAsync(vexa);
        Require(CombatView.StatusFor(picking, vexa.Id).Contains("Brakk (Breaker) [taken]", StringComparison.Ordinal), "Pick status did not mark a taken character");
        await SendAsync(vexa, Pick(Characters.Vexa), MessageTypes.Combat);
        await SendAsync(oryn, Pick(Characters.Oryn), MessageTypes.Combat);
        foreach (var slot in Characters.SkillSlots)
        {
            await ExpectErrorAsync(brakk, new ProtocolMessage { Type = MessageTypes.Skill, Slot = slot }, "cannot fight in this phase");
        }

        await ExpectErrorAsync(brakk, new ProtocolMessage { Type = MessageTypes.Skill, Slot = "g" }, "unknown skill slot");
        GD.Print("CLIENT_COMBAT_PICK brakk=conquer vexa=conquer oryn=protect duplicate=rejected");
        GD.Print("CLIENT_COMBAT_SKILLS slots=rmb,q,e,space,f");

        var live = await WaitPhaseAsync(first, MatchPhases.RoundLive);
        Require(Of(live, fallback).Character == Characters.Vexa.Id, $"Fallback was {Of(live, fallback).Character}");
        foreach (var peer in peers)
        {
            var state = Of(live, peer);
            var character = Characters.Find(state.Character)!;
            Require(state.Health == character.Health && state.MaxHealth == character.Health && state.Alive == true, $"{character.Id} did not start at full health");
        }

        await ExpectErrorAsync(fallback, Pick(Characters.Brakk), "cannot change character now");
        GD.Print($"CLIENT_COMBAT_FALLBACK character={Of(live, fallback).Character}");

        var late = await JoinAsync("harness-combat-late");
        var withLate = await CombatAsync(late);
        var lateState = Of(withLate, late);
        var expectedLate = lateState.Side == LobbySides.Conquer ? Characters.Oryn : Characters.Brakk;
        Require(lateState.Character == expectedLate.Id, $"Late joiner got {lateState.Character}, expected {expectedLate.Id}");
        await ExpectErrorAsync(late, new ProtocolMessage { Type = MessageTypes.Attack }, "cannot play until the next round");
        GD.Print($"CLIENT_COMBAT_LATE side={lateState.Side} character={lateState.Character}");

        var speeds = await Task.WhenAll(MeasureSpeedAsync(brakk, Characters.Brakk), MeasureSpeedAsync(vexa, Characters.Vexa), MeasureSpeedAsync(oryn, Characters.Oryn));
        Require(speeds[0] > speeds[1] && speeds[1] > speeds[2], "Character speeds were out of order");

        await ExpectErrorAsync(oryn, new ProtocolMessage { Type = MessageTypes.Attack, AimX = 1 }, "attack aim requires aimX and aimY");

        // Oryn fires past the end of his range at Brakk.
        await WalkAllAsync((oryn, 8, -1), (brakk, -8, -1), (vexa, -18, 0), (fallback, 16, 0));
        await AttackAsync(oryn, brakk);
        await ExpectErrorAsync(oryn, new ProtocolMessage { Type = MessageTypes.Attack }, "attack on cooldown");
        await SettleAsync(first);
        await RequireHealthAsync(brakk, Characters.Brakk.Health, "Oryn hit beyond range");
        GD.Print("CLIENT_COMBAT_RANGE outOfRange=miss cooldown=rejected");

        // The mid Kiln wall blocks a projectile and a melee swing.
        await WalkAllAsync((vexa, -3.8, -1), (fallback, -1.2, -1));
        await AttackAsync(vexa, fallback);
        await SettleAsync(first);
        await RequireHealthAsync(fallback, Characters.Vexa.Health, "A projectile passed through cover");
        await WalkAllAsync((brakk, -3.8, -1), (fallback, -1.2, -1));
        var across = await CombatAsync(brakk);
        Require(Distance(Of(across, brakk), Of(across, fallback)) < Characters.Brakk.RangeMeters + Characters.HitboxRadiusMeters, "Melee cover check was out of range");
        await AttackAsync(brakk, fallback);
        await SettleAsync(first);
        await RequireHealthAsync(fallback, Characters.Vexa.Health, "A melee swing passed through cover");
        GD.Print("CLIENT_COMBAT_COVER projectile=blocked melee=blocked");

        // Vexa fires through teammate Brakk into the fallback Vexa.
        await WalkAllAsync((fallback, 8, 3));
        await WalkAllAsync((vexa, -4.5, 0), (brakk, 0, 0), (fallback, 4.5, 0), (oryn, 8, -1));
        var shot = await AttackAsync(vexa, fallback);
        Require(Of(shot, vexa).AttackCount == 2 && Of(shot, vexa).Cooldown > 0, "Attack count or cooldown was not reported");
        await WaitForProjectileAsync(first);
        await SettleAsync(first);
        await RequireHealthAsync(brakk, Characters.Brakk.Health, "Friendly fire damaged a teammate");
        await RequireHealthAsync(fallback, Characters.Vexa.Health - Characters.Vexa.Damage, "Vexa's bolt did not land");
        GD.Print("CLIENT_COMBAT_FRIENDLY_FIRE passed=teammate hit=enemy");

        await AttackAsync(oryn, brakk);
        await SettleAsync(first);
        await RequireHealthAsync(brakk, Characters.Brakk.Health - Characters.Oryn.Damage, "Oryn's shot did not land");
        var view = await CombatAsync(brakk);
        _view.Apply(view, brakk.Id);
        Require(Math.Abs(_view.HealthFraction(brakk.Id) - ((Characters.Brakk.Health - Characters.Oryn.Damage) / (float)Characters.Brakk.Health)) < 0.01f, "Health bar did not follow damage");

        await WalkAllAsync((brakk, 2.25, 0));
        await AttackAsync(brakk, fallback);
        await SettleAsync(first);
        await RequireHealthAsync(fallback, Characters.Vexa.Health - Characters.Vexa.Damage - Characters.Brakk.Damage, "Brakk's swing did not land");
        _view.Apply(await CombatAsync(brakk), brakk.Id);
        Require(_view.SwingCount == 0, "Immediate melee showed a range mark");
        Require(_view.CooldownShown < 1, "Cooldown bar did not show the cooldown");
        GD.Print("CLIENT_COMBAT_ATTACKS brakk=24 vexa=15 oryn=16");

        await KillAsync(fallback, brakk, vexa);
        var dead = await CombatAsync(fallback);
        Require(Of(dead, fallback).Health == 0 && Of(dead, fallback).Alive == false, "Target did not die");
        Require(dead.Phase == MatchPhases.RoundLive, "Round ended while a teammate was alive");
        Require(CombatView.StatusFor(dead, fallback.Id).Contains("Dead until next round", StringComparison.Ordinal), "Death status was missing");
        await ExpectErrorAsync(fallback, new ProtocolMessage { Type = MessageTypes.Attack }, "cannot fight while dead");
        await ExpectErrorAsync(fallback, new ProtocolMessage { Type = MessageTypes.Move, W = true }, "cannot move while dead");
        await ExpectErrorAsync(fallback, new ProtocolMessage { Type = MessageTypes.Aim, AimX = 0, AimY = 0 }, "cannot aim while dead");
        GD.Print("CLIENT_COMBAT_DEATH alive=false");

        await WalkAllAsync((oryn, 4.5, 0.75));
        await KillAsync(oryn, brakk, vexa);
        var ended = await CombatAsync(first);
        Require(ended.RoundEndCause == RoundEndOrder.Elimination && ended.Side == LobbySides.Conquer, $"Expected conquer elimination win, got {ended.RoundEndCause} {ended.Side}");
        Require(ended.Projectiles!.Count == 0, "Projectiles stayed after the round ended");
        await WaitPhaseAsync(first, MatchPhases.Intermission);
        await ExpectErrorAsync(brakk, new ProtocolMessage { Type = MessageTypes.Attack }, "cannot fight in this phase");
        await ExpectErrorAsync(brakk, Pick(Characters.Oryn), "cannot change character now");
        await SendAsync(fallback, new ProtocolMessage { Type = MessageTypes.Move, W = true }, MessageTypes.Arena);
        await SendAsync(fallback, new ProtocolMessage { Type = MessageTypes.Move }, MessageTypes.Arena);
        await SendAsync(fallback, new ProtocolMessage { Type = MessageTypes.Unready }, MessageTypes.LobbyState);
        GD.Print("CLIENT_COMBAT_ELIMINATION winner=conquer cause=elimination");

        var next = await WaitPhaseAsync(first, MatchPhases.RoundLive);
        foreach (var state in next.Players!)
        {
            var character = Characters.Find(state.Character)!;
            Require(state.OnMap == true && state.Alive == true && state.Health == character.Health && state.AttackCount == 0 && state.Cooldown == 0, $"Player {state.PlayerId} was not reset for the next round: onMap={state.OnMap} alive={state.Alive} health={state.Health} attacks={state.AttackCount} cooldown={state.Cooldown}");
        }

        Require(Of(next, brakk).Character == Characters.Brakk.Id && Of(next, fallback).Character == Characters.Vexa.Id, "Characters changed between rounds");
        GD.Print("CLIENT_COMBAT_RESET round=2");

        // One disconnect leaves a side short-handed; emptying it ends the round.
        var protectPeers = _peers.Where(p => Of(next, p).Side == LobbySides.Protect).ToList();
        await LeaveAsync(protectPeers[0], brakk);
        Require((await CombatAsync(brakk)).Phase == MatchPhases.RoundLive, "A short-handed side lost the round");
        foreach (var peer in protectPeers.Skip(1))
        {
            await LeaveAsync(peer, brakk);
        }

        var emptied = await CombatAsync(brakk);
        var score = await SendAsync(brakk, new ProtocolMessage { Type = MessageTypes.Score }, MessageTypes.Score);
        Require(emptied.RoundEndCause == RoundEndOrder.Elimination && score.ConquerScore == 2, "An emptied side did not lose by elimination");
        GD.Print("CLIENT_COMBAT_DISCONNECT shortHanded=continues emptied=elimination");
    }

    private async Task AssertUnjoinedAsync()
    {
        using var stray = await LiveGameClient.OpenAsync(_host, _port, _token);
        var peer = new Peer(stray, 0);
        foreach (var type in new[] { MessageTypes.Character, MessageTypes.Attack, MessageTypes.Skill, MessageTypes.Combat })
        {
            await ExpectErrorAsync(peer, new ProtocolMessage { Type = type }, $"join required before {type}");
        }
    }

    private async Task AssertTrustBoundaryAsync(Peer peer)
    {
        await ExpectErrorAsync(peer, new ProtocolMessage { Type = MessageTypes.Attack, Health = 999 }, "client cannot set combat state");
        await ExpectErrorAsync(peer, new ProtocolMessage { Type = MessageTypes.Attack, Damage = 999 }, "client cannot set combat state");
        await ExpectErrorAsync(peer, new ProtocolMessage { Type = MessageTypes.Combat, Alive = true }, "client cannot set combat state");
        await ExpectErrorAsync(peer, new ProtocolMessage { Type = MessageTypes.Combat, Projectiles = [] }, "client cannot set combat state");
        await ExpectErrorAsync(peer, new ProtocolMessage { Type = MessageTypes.Ping, RoundEndCause = RoundEndOrder.Elimination }, "client cannot set combat state");
        await ExpectErrorAsync(peer, new ProtocolMessage { Type = MessageTypes.Attack, PlayerId = peer.Id + 1 }, "client cannot choose playerId");
        await ExpectErrorAsync(peer, new ProtocolMessage { Type = MessageTypes.Attack, Character = Characters.Brakk.Id }, "client cannot pick a character on this message");
        await ExpectErrorAsync(peer, new ProtocolMessage { Type = MessageTypes.Move, Slot = "q" }, "client cannot send a skill slot on this message");
        GD.Print("CLIENT_COMBAT_CONTROL_REJECTED");
    }

    private async Task<double> MeasureSpeedAsync(Peer peer, Character character)
    {
        var before = Of(await CombatAsync(peer), peer);
        var keys = KeysToward(before.X < 0 ? 1 : -1, 0);
        var started = DateTime.UtcNow;
        await MoveAsync(peer, keys);
        await Task.Delay(800, _token);
        var after = Of(await MoveAsync(peer, default), peer);
        var seconds = (DateTime.UtcNow - started).TotalSeconds;
        var speed = Distance(before, after) / seconds;
        Require(Math.Abs(speed - character.SpeedMetersPerSecond) < 0.8, $"{character.Id} moved at {speed:F2} m/s");
        GD.Print($"CLIENT_COMBAT_SPEED character={character.Id} speed={speed:F2}");
        return speed;
    }

    private Task WalkAllAsync(params (Peer Peer, double X, double Y)[] targets)
    {
        return Task.WhenAll(targets.Select(target => WalkAsync(target.Peer, target.X, target.Y)));
    }

    private async Task WalkAsync(Peer peer, double x, double y)
    {
        var self = Of(await CombatAsync(peer), peer);
        foreach (var (wayX, wayY) in ArenaRoute.Waypoints(self.X!.Value, self.Y!.Value, x, y))
        {
            self = await WalkLegAsync(peer, wayX, wayY);
        }
    }

    private async Task<SessionPlayer> WalkLegAsync(Peer peer, double x, double y)
    {
        var self = Of(await CombatAsync(peer), peer);
        var speed = Characters.SpeedFor(self.Character);
        var deadline = DateTime.UtcNow.AddSeconds(25);
        while (true)
        {
            var dx = x - self.X!.Value;
            var dy = y - self.Y!.Value;
            var remaining = Math.Sqrt((dx * dx) + (dy * dy));
            if (remaining < 0.12)
            {
                return self;
            }

            Require(DateTime.UtcNow < deadline, $"Player {peer.Id} could not walk to ({x}, {y}) from ({self.X}, {self.Y})");
            var keys = KeysToward(dx, dy);
            var dir = ArenaMap.ScreenRelativeMove(keys.W, keys.A, keys.S, keys.D);
            var along = (dx * dir.X) + (dy * dir.Y);
            var ms = Math.Clamp(along / speed * 1000 * 0.7, 10, 250);
            await MoveAsync(peer, keys);
            await Task.Delay((int)ms, _token);
            self = Of(await MoveAsync(peer, default), peer);
        }
    }

    private async Task<ProtocolMessage> AttackAsync(Peer attacker, Peer target)
    {
        var state = await CombatAsync(attacker);
        var cooldown = Of(state, attacker).Cooldown ?? 0;
        if (cooldown > 0)
        {
            await Task.Delay((int)(cooldown * 1000) + 40, _token);
            state = await CombatAsync(attacker);
        }

        var aim = Of(state, target);
        return await SendAsync(attacker, new ProtocolMessage { Type = MessageTypes.Attack, AimX = aim.X, AimY = aim.Y }, MessageTypes.Combat);
    }

    private async Task KillAsync(Peer target, params Peer[] attackers)
    {
        for (var i = 0; i < 20; i++)
        {
            var state = await CombatAsync(attackers[0]);
            if (Of(state, target).Alive == false)
            {
                return;
            }

            Require(state.Phase == MatchPhases.RoundLive, "Round ended before the kill");
            await Task.WhenAll(attackers.Select(attacker => AttackAsync(attacker, target)));
            await SettleAsync(attackers[0]);
        }

        throw new InvalidOperationException($"Could not kill player {target.Id}");
    }

    private async Task WaitForProjectileAsync(Peer peer)
    {
        for (var i = 0; i < 40; i++)
        {
            var state = await CombatAsync(peer);
            if (state.Projectiles!.Count > 0)
            {
                _view.Apply(state, peer.Id);
                Require(_view.ProjectileCount == state.Projectiles.Count, "Projectile was not drawn");
                return;
            }

            await Task.Delay(5, _token);
        }

        throw new InvalidOperationException("No projectile was reported");
    }

    private async Task SettleAsync(Peer peer)
    {
        await Task.Delay(80, _token);
        while ((await CombatAsync(peer)).Projectiles!.Count > 0)
        {
            await Task.Delay(20, _token);
        }
    }

    private async Task RequireHealthAsync(Peer peer, int expected, string message)
    {
        var health = Of(await CombatAsync(peer), peer).Health;
        Require(health == expected, $"{message}: health={health}, expected {expected}");
    }

    private async Task<ProtocolMessage> WaitPhaseAsync(Peer peer, string phase)
    {
        while (true)
        {
            var state = await CombatAsync(peer);
            if (state.Phase == phase)
            {
                return state;
            }

            await Task.Delay(30, _token);
        }
    }

    private async Task LeaveAsync(Peer peer, Peer observer)
    {
        peer.Channel.Dispose();
        _peers.Remove(peer);
        while ((await CombatAsync(observer)).Players!.Any(player => player.PlayerId == peer.Id))
        {
            await Task.Delay(20, _token);
        }
    }

    private async Task<Peer> JoinAsync(string name)
    {
        var channel = await LiveGameClient.OpenAsync(_host, _port, _token);
        await channel.SendAsync(new ProtocolMessage { Type = MessageTypes.Join, Name = name }, _token);
        var ack = await channel.ReceiveAsync(_token);
        Require(ack.Type == MessageTypes.JoinAck && ack.PlayerId is not null, $"Join failed: {ack.Error}");
        var peer = new Peer(channel, ack.PlayerId!.Value);
        _peers.Add(peer);
        return peer;
    }

    private Task<ProtocolMessage> CombatAsync(Peer peer)
    {
        return SendAsync(peer, new ProtocolMessage { Type = MessageTypes.Combat }, MessageTypes.Combat);
    }

    private Task<ProtocolMessage> MoveAsync(Peer peer, (bool W, bool A, bool S, bool D) keys)
    {
        return SendAsync(peer, new ProtocolMessage { Type = MessageTypes.Move, W = keys.W, A = keys.A, S = keys.S, D = keys.D }, MessageTypes.Arena);
    }

    private async Task<ProtocolMessage> SendAsync(Peer peer, ProtocolMessage message, string expected)
    {
        var reply = await LiveGameClient.ExchangeAsync(peer.Channel, message, _token);
        Require(reply.Type == expected, $"Expected {expected} after {message.Type}, got {reply.Type} {reply.Error}");
        return reply;
    }

    private async Task ExpectErrorAsync(Peer peer, ProtocolMessage message, string error)
    {
        await peer.Channel.SendAsync(message, _token);
        var reply = await peer.Channel.ReceiveAsync(_token);
        Require(reply.Type == MessageTypes.Error && reply.Error == error, $"Expected error '{error}' after {message.Type}, got {reply.Type} {reply.Error}");
    }

    private static ProtocolMessage Pick(Character character)
    {
        return new ProtocolMessage { Type = MessageTypes.Character, Character = character.Id };
    }

    private static SessionPlayer Of(ProtocolMessage state, Peer peer)
    {
        return state.Players!.Single(player => player.PlayerId == peer.Id);
    }

    private static double Distance(SessionPlayer a, SessionPlayer b)
    {
        var dx = a.X!.Value - b.X!.Value;
        var dy = a.Y!.Value - b.Y!.Value;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    private static (bool W, bool A, bool S, bool D) KeysToward(double x, double y)
    {
        return Directions.MaxBy(keys =>
        {
            var move = ArenaMap.ScreenRelativeMove(keys.W, keys.A, keys.S, keys.D);
            return (move.X * x) + (move.Y * y);
        });
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private sealed record Peer(IGameClient Channel, int Id);
}
