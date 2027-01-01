using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

/// <summary>
/// Drives several connections and the HUD model to prove the match HUD slice.
/// </summary>
internal sealed class HarnessMatchHudClient : IDisposable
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
    private readonly int _scale;
    private readonly CombatView _view;

    private HarnessMatchHudClient(CombatView view, CancellationToken token)
    {
        _view = view;
        _token = token;
        _host = System.Environment.GetEnvironmentVariable("ANTRAX_HOST") ?? ProtocolDefaults.Host;
        var rawPort = System.Environment.GetEnvironmentVariable("ANTRAX_PORT");
        _port = int.TryParse(rawPort, out var port) ? port : ProtocolDefaults.Port;
        var rawScale = System.Environment.GetEnvironmentVariable("ANTRAX_HARNESS_HUD_SCALE");
        _scale = int.TryParse(rawScale, out var scale) ? scale : 10;
    }

    public static async Task RunAsync(Node host)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(220));
        var view = new CombatView();
        host.AddChild(view);
        using var harness = new HarnessMatchHudClient(view, timeout.Token);
        await harness.RunAsync();
        view.QueueFree();
    }

    public void Dispose()
    {
        foreach (var peer in _peers)
        {
            peer.Channel.Dispose();
        }
    }

    private async Task RunAsync()
    {
        ProveMapping();
        var peers = await JoinManyAsync(4);
        await StartMatchAsync(peers);
        await WaitPhaseAsync(peers[0], MatchPhases.MatchStart);
        var start = await QueryAsync(peers[0], MessageTypes.Sides);
        var conquer = peers.Where(peer => Of(start, peer).Side == LobbySides.Conquer).OrderBy(peer => peer.Id).ToArray();
        var protect = peers.Where(peer => Of(start, peer).Side == LobbySides.Protect).OrderBy(peer => peer.Id).ToArray();
        Require(conquer.Length == 2 && protect.Length == 2, "Expected a 2v2 match");

        var hud = await ReadHudAsync(conquer[0]);
        Require(hud.RoundLabel == "Round 1 starts in", $"Match start label was '{hud.RoundLabel}'");
        Require(hud.ScoreText.StartsWith("Your team (Conquer)", StringComparison.Ordinal), $"Conquer score was '{hud.ScoreText}'");
        var protectHud = await ReadHudAsync(protect[0]);
        Require(protectHud.ScoreText.StartsWith("Your team (Protect)", StringComparison.Ordinal), $"Protect score was '{protectHud.ScoreText}'");
        GD.Print($"CLIENT_HUD_START label={hud.RoundLabel} score={hud.ScoreText}");

        await SendAsync(conquer[0], Pick(Characters.Brakk), MessageTypes.Combat);
        var taken = await ExpectErrorAsync(conquer[1], Pick(Characters.Brakk), "character already taken");
        hud.NoteServerError(MessageTypes.Character, taken, bombRelease: false);
        Require(hud.Feedback == "A teammate already picked that character", $"Pick refusal was '{hud.Feedback}'");
        await SendAsync(conquer[1], Pick(Characters.Vexa), MessageTypes.Combat);
        await SendAsync(protect[0], Pick(Characters.Brakk), MessageTypes.Combat);
        await SendAsync(protect[1], Pick(Characters.Vexa), MessageTypes.Combat);

        await WaitPhaseAsync(peers[0], MatchPhases.RoundLive);
        hud = await ReadHudAsync(conquer[0]);
        Require(hud.RoundLabel == "Round 1", $"Live label was '{hud.RoundLabel}'");
        Require(hud.TimerText.Contains(':', StringComparison.Ordinal), $"Live timer was '{hud.TimerText}'");
        GD.Print($"CLIENT_HUD_LIVE label={hud.RoundLabel} timer={hud.TimerText}");

        ProveColorsAndFacing(await ArenaAsync(conquer[0]), conquer[0].Id, hud);
        GD.Print("CLIENT_HUD_TEAMS colors=ok names=ok facing=ok");

        var late = await JoinAsync("harness-hud-late-name-too-long");
        var lateHud = await ReadHudAsync(late);
        Require(lateHud.Watching, "A late joiner did not watch a teammate");
        Require(lateHud.WatchedPlayerId is not null, "A late joiner had no watched teammate");
        var lateArena = await ArenaAsync(late);
        var expectedWatch = (lateArena.Players ?? [])
            .Where(player => player.Side == Of(lateArena, late).Side && player.PlayerId != late.Id && player.OnMap == true && player.Alive == true)
            .Select(player => player.PlayerId)
            .DefaultIfEmpty()
            .Min();
        Require(lateHud.WatchedPlayerId == expectedWatch, $"Late joiner watched {lateHud.WatchedPlayerId}, expected {expectedWatch}");
        Require(MatchHudModel.Ellipsize("harness-hud-late-name-too-long").EndsWith('…'), "A long name was not cut off");
        GD.Print($"CLIENT_HUD_LATE watching={lateHud.WatchedPlayerId}");

        var carrier = conquer[0];
        await WalkAsync(carrier, BombRules.SpawnX, BombRules.SpawnY);
        await WaitBombAsync(carrier, bomb => bomb.CarrierId == carrier.Id);
        var plantError = await ExpectErrorAsync(carrier, new ProtocolMessage { Type = MessageTypes.BombPlant, Held = true }, "not on a bomb site");
        hud = await ReadHudAsync(carrier);
        hud.NoteServerError(MessageTypes.BombPlant, plantError, bombRelease: false);
        Require(hud.Feedback == "Stand on site A or B to plant", $"Plant refusal was '{hud.Feedback}'");
        var moveError = await ExpectErrorAsync(late, new ProtocolMessage { Type = MessageTypes.Move, W = true }, "cannot play until the next round");
        hud.NoteServerError(MessageTypes.Move, moveError, bombRelease: false);
        Require(MatchHudModel.ReasonFor(MessageTypes.Move, moveError, false) is null, "Move errors must stay silent");
        Require(hud.Feedback == "Stand on site A or B to plant", "A move error replaced the plant refusal");
        GD.Print("CLIENT_HUD_REFUSE pick=taken plant=site move=silent");

        await WalkAsync(carrier, BombRules.SiteA.X, BombRules.SiteA.Y);
        await WaitBombAsync(carrier, bomb => bomb.CarrierId == carrier.Id);
        await HoldUntilAsync(carrier, MessageTypes.BombPlant, bomb => bomb.BombState == BombStates.Planted);
        hud = await ReadHudAsync(carrier);
        Require(hud.TimerText.StartsWith("Bomb ", StringComparison.Ordinal), $"Secure timer was '{hud.TimerText}'");
        Require(hud.TimerRed, "Secure timer was not red");
        GD.Print($"CLIENT_HUD_SECURE timer={hud.TimerText}");

        await WaitPhaseAsync(conquer[0], MatchPhases.RoundEnd);
        var endTimer = await QueryAsync(conquer[0], MessageTypes.Timer);
        Require(endTimer.Timer == ProtocolDefaults.RoundEndSeconds, $"Round end timer was {endTimer.Timer}");
        hud = await ReadHudAsync(conquer[0]);
        Require(hud.RoundLabel == "Round 1 over", $"Round end label was '{hud.RoundLabel}'");
        Require(hud.Banner is not null && hud.Banner.Contains("Round won", StringComparison.Ordinal) && hud.Banner.Contains("Bomb secured", StringComparison.Ordinal),
            $"Round banner was '{hud.Banner}'");
        GD.Print($"CLIENT_HUD_ROUND_END timer={endTimer.Timer} banner={hud.Banner!.Replace('\n', ' ')}");

        await WaitPhaseAsync(conquer[0], MatchPhases.Intermission);
        hud = await ReadHudAsync(conquer[0]);
        Require(hud.RoundLabel == "Round 2 starts in", $"Intermission label was '{hud.RoundLabel}'");
        await WaitPhaseAsync(conquer[0], MatchPhases.RoundLive);
        hud = await ReadHudAsync(conquer[0]);
        Require(!hud.Watching, "A dead player stayed watching after the next round started");
        lateHud = await ReadHudAsync(late);
        Require(!lateHud.Watching, "A late joiner stayed watching after the next round started");
        GD.Print("CLIENT_HUD_RETURN_BODY nextRound=true");

        var victim = conquer[1];
        await KillAsync(protect[0], victim, conquer[0]);
        hud = await ReadHudAsync(victim);
        Require(!hud.Watching, "The camera left the body during the 1 second death hold");
        await Task.Delay(MatchHudModel.DeathHoldMilliseconds + 80, _token);
        var deadArena = await ArenaAsync(victim);
        hud.Apply(deadArena, await QueryAsync(victim, MessageTypes.Bomb), await QueryAsync(victim, MessageTypes.Phase), await QueryAsync(victim, MessageTypes.Timer), await QueryAsync(victim, MessageTypes.Sides), await QueryAsync(victim, MessageTypes.Score), victim.Id, DateTime.UtcNow);
        Require(hud.Watching, "A dead player did not watch a teammate");
        Require(hud.WatchedPlayerId == conquer[0].Id, $"Dead player watched {hud.WatchedPlayerId}");
        Require(hud.SpectateLabel is not null && hud.SpectateLabel.Contains("click to switch", StringComparison.Ordinal),
            $"Death label was '{hud.SpectateLabel}'");
        Require(!hud.LocalBarsVisible, "Health bars stayed visible while watching");
        GD.Print($"CLIENT_HUD_DEAD watching={hud.WatchedPlayerId}");

        await WinByPlantAsync(conquer[0]);
        await WaitPhaseAsync(conquer[0], MatchPhases.RoundEnd);
        await WaitPhaseAsync(conquer[0], MatchPhases.Intermission);
        hud = await ReadHudAsync(conquer[0]);
        Require(hud.IntermissionPanel is not null && hud.IntermissionPanel.Contains("Sides swap next round", StringComparison.Ordinal),
            $"Swap intermission was '{hud.IntermissionPanel}'");
        var beforeSwap = await QueryAsync(conquer[0], MessageTypes.Score);
        Require(beforeSwap.ConquerScore == 2 && beforeSwap.ProtectScore == 0, $"Score before the swap was {beforeSwap.ConquerScore}-{beforeSwap.ProtectScore}");
        await WaitPhaseAsync(conquer[0], MatchPhases.RoundLive);
        var swapped = await QueryAsync(conquer[0], MessageTypes.Sides);
        Require(swapped.Swapped == true, "Sides did not swap after round 2");
        hud = await ReadHudAsync(conquer[0]);
        var self = Of(await ArenaAsync(conquer[0]), conquer[0]);
        Require(self.Side == LobbySides.Protect, $"After the swap the former conquer player is {self.Side}");
        var afterSwap = await QueryAsync(conquer[0], MessageTypes.Score);
        Require(afterSwap.ProtectScore == beforeSwap.ConquerScore && afterSwap.ConquerScore == beforeSwap.ProtectScore,
            $"Score fields did not follow the swap: {afterSwap.ConquerScore}-{afterSwap.ProtectScore}");
        Require(hud.ScoreText == $"Your team (Protect) {afterSwap.ProtectScore} – {afterSwap.ConquerScore} Enemy (Conquer)",
            $"Score after swap was '{hud.ScoreText}'");
        GD.Print($"CLIENT_HUD_SWAP score={hud.ScoreText}");

        await WaitPhaseAsync(conquer[0], MatchPhases.RoundEnd);
        await WaitPhaseAsync(conquer[0], MatchPhases.MatchEnd);
        var matchTimer = await QueryAsync(conquer[0], MessageTypes.Timer);
        Require(matchTimer.Timer == ProtocolDefaults.MatchEndSeconds, $"Match end timer was {matchTimer.Timer}");
        hud = await ReadHudAsync(conquer[0]);
        Require(hud.RoundLabel == "Match over", $"Match end label was '{hud.RoundLabel}'");
        Require(hud.MatchPanel is not null && (hud.MatchPanel.Contains("Victory", StringComparison.Ordinal) || hud.MatchPanel.Contains("Defeat", StringComparison.Ordinal)),
            $"Match panel was '{hud.MatchPanel}'");
        Require(hud.LastMatchLine is not null && hud.LastMatchLine.StartsWith("Last match:", StringComparison.Ordinal),
            $"Last match line was '{hud.LastMatchLine}'");
        GD.Print($"CLIENT_HUD_MATCH_END timer={matchTimer.Timer} result={hud.MatchPanel!.Split('\n')[0]}");
        GD.Print("HARNESS_MATCH_HUD_OK");
    }

    private static void ProveMapping()
    {
        var hud = new MatchHudModel();
        var sides = new ProtocolMessage
        {
            Type = MessageTypes.Sides,
            Swapped = false,
            Players =
            [
                new SessionPlayer { PlayerId = 1, Side = LobbySides.Conquer, Name = "Ana" },
                new SessionPlayer { PlayerId = 2, Side = LobbySides.Protect, Name = "Bea" },
            ],
        };
        var score = new ProtocolMessage { Type = MessageTypes.Score, ConquerScore = 2, ProtectScore = 1 };
        Require(hud.ReadSidesScore(sides, score, sides, 1), "A stable sides read was discarded");
        var arena = new ProtocolMessage
        {
            Type = MessageTypes.Arena,
            Phase = MatchPhases.RoundLive,
            Players = sides.Players,
            Side = LobbySides.Conquer,
            RoundEndCause = RoundEndOrder.Objective,
        };
        hud.Apply(arena, new ProtocolMessage { BombState = BombStates.None }, new ProtocolMessage { Phase = MatchPhases.RoundLive, Round = 2 }, new ProtocolMessage { Timer = 90 }, sides, score, 1, DateTime.UtcNow);
        Require(hud.ScoreText == "Your team (Conquer) 2 – 1 Enemy (Protect)", $"Mapped score was '{hud.ScoreText}'");

        var swapped = new ProtocolMessage
        {
            Type = MessageTypes.Sides,
            Swapped = true,
            Players =
            [
                new SessionPlayer { PlayerId = 1, Side = LobbySides.Protect, Name = "Ana" },
                new SessionPlayer { PlayerId = 2, Side = LobbySides.Conquer, Name = "Bea" },
            ],
        };
        var swappedScore = new ProtocolMessage { Type = MessageTypes.Score, ConquerScore = 1, ProtectScore = 2 };
        Require(hud.ReadSidesScore(swapped, swappedScore, swapped, 1), "A swapped sides read was discarded");
        arena.Players = swapped.Players;
        hud.Apply(arena, null, new ProtocolMessage { Phase = MatchPhases.RoundLive, Round = 3 }, new ProtocolMessage { Timer = 80 }, swapped, swappedScore, 1, DateTime.UtcNow);
        Require(hud.ScoreText.StartsWith("Your team (Protect) 2 – 1", StringComparison.Ordinal), $"Score left the player's team after the swap: '{hud.ScoreText}'");

        foreach (var (phase, round, timer, bomb, label, timerText) in new (string, int, int, ProtocolMessage?, string, string)[]
        {
            (MatchPhases.MatchStart, 0, 12, null, "Round 1 starts in", "12"),
            (MatchPhases.RoundLive, 2, 65, new ProtocolMessage { BombState = BombStates.Floor }, "Round 2", "1:05"),
            (MatchPhases.RoundLive, 2, 0, new ProtocolMessage { BombState = BombStates.Planted, SecureMs = 12500 }, "Round 2", "Bomb 13"),
            (MatchPhases.RoundEnd, 2, 4, null, "Round 2 over", "4"),
            (MatchPhases.Intermission, 2, 20, null, "Round 3 starts in", "20"),
            (MatchPhases.MatchEnd, 3, 8, null, "Match over", "8"),
        })
        {
            hud.Apply(arena, bomb, new ProtocolMessage { Phase = phase, Round = round }, new ProtocolMessage { Timer = timer }, swapped, swappedScore, 1, DateTime.UtcNow);
            Require(hud.RoundLabel == label, $"Phase {phase} label was '{hud.RoundLabel}'");
            Require(hud.TimerText == timerText, $"Phase {phase} timer was '{hud.TimerText}'");
        }

        Require(MatchHudModel.RoundResult(LobbySides.Conquer, RoundEndOrder.Objective, LobbySides.Conquer).Contains("Bomb secured", StringComparison.Ordinal), "Secure text missing");
        Require(MatchHudModel.RoundResult(LobbySides.Protect, RoundEndOrder.Objective, LobbySides.Conquer).Contains("Bomb defused", StringComparison.Ordinal), "Defuse text missing");
        Require(MatchHudModel.RoundResult(LobbySides.Conquer, RoundEndOrder.Elimination, LobbySides.Protect).Contains("Protect eliminated", StringComparison.Ordinal), "Protect elimination text missing");
        Require(MatchHudModel.RoundResult(LobbySides.Protect, RoundEndOrder.Elimination, LobbySides.Conquer).Contains("Conquer eliminated", StringComparison.Ordinal), "Conquer elimination text missing");
        Require(MatchHudModel.RoundResult(LobbySides.Protect, RoundEndOrder.Timer, LobbySides.Protect).Contains("Time ran out", StringComparison.Ordinal), "Timer text missing");
        Require(MatchHudModel.ReasonFor(MessageTypes.Move, "cannot move while dead", false) is null, "Move error was shown");
        Require(MatchHudModel.ReasonFor(MessageTypes.Character, "character already taken", false) == "A teammate already picked that character", "Taken pick text was wrong");
        Require(MatchHudModel.LocalReason("skill", arena, null, 1) is null, "Skill text was wrong");
        GD.Print("CLIENT_HUD_MAPPING score=left phases=ok causes=ok");
    }

    private void ProveColorsAndFacing(ProtocolMessage arena, int localId, MatchHudModel hud)
    {
        hud.Apply(arena, null, null, null, null, null, localId, DateTime.UtcNow);
        foreach (var player in arena.Players ?? [])
        {
            var color = MatchHudModel.BodyColor(arena, player, localId);
            if (player.PlayerId == localId)
            {
                Require(color.G > color.R && color.G > color.B, "The local player was not green");
            }
            else if (player.Side == Of(arena, new Peer(null!, localId)).Side)
            {
                Require(color.B > color.R, $"Teammate {player.PlayerId} was not blue");
            }
            else
            {
                Require(color.R > color.B, $"Enemy {player.PlayerId} was not red");
            }

            Require(MatchHudModel.BodyLabel(player).Contains(MatchHudModel.Ellipsize(player.Name), StringComparison.Ordinal), "A body was missing the player name");
            var facing = hud.FacingOf(player, player.Side);
            Require(facing.LengthSquared() > 0.5f, $"Player {player.PlayerId} had no facing");
        }

        _view.BindHud(hud);
        _view.Apply(arena, localId);
        Require(_view.HealthFraction(localId) > 0.9f, "Health bar was missing during a live round");
    }

    private async Task<MatchHudModel> ReadHudAsync(Peer peer)
    {
        var hud = new MatchHudModel();
        var arena = await ArenaAsync(peer);
        var bomb = await QueryAsync(peer, MessageTypes.Bomb);
        var phase = await QueryAsync(peer, MessageTypes.Phase);
        var timer = await QueryAsync(peer, MessageTypes.Timer);
        var first = await QueryAsync(peer, MessageTypes.Sides);
        var score = await QueryAsync(peer, MessageTypes.Score);
        var second = await QueryAsync(peer, MessageTypes.Sides);
        Require(hud.ReadSidesScore(first, score, second, peer.Id), "The HUD discarded a stable score read");
        hud.Apply(arena, bomb, phase, timer, second, score, peer.Id, DateTime.UtcNow);
        return hud;
    }

    private async Task WinByPlantAsync(Peer observer)
    {
        var bomb = await QueryAsync(observer, MessageTypes.Bomb);
        Peer carrier;
        if (bomb.CarrierId is { } carrierId)
        {
            carrier = _peers.First(peer => peer.Id == carrierId);
        }
        else
        {
            var arena = await ArenaAsync(observer);
            var conquer = (arena.Players ?? []).First(player =>
                player.Side == LobbySides.Conquer && player.OnMap == true && player.Alive == true);
            carrier = _peers.First(peer => peer.Id == conquer.PlayerId);
            bomb = await QueryAsync(carrier, MessageTypes.Bomb);
            await WalkAsync(carrier, bomb.X ?? BombRules.SpawnX, bomb.Y ?? BombRules.SpawnY);
            await WaitBombAsync(carrier, state => state.CarrierId == carrier.Id);
        }

        await WalkAsync(carrier, BombRules.SiteA.X, BombRules.SiteA.Y);
        await WaitBombAsync(carrier, state => state.CarrierId == carrier.Id);
        await HoldUntilAsync(carrier, MessageTypes.BombPlant, state => state.BombState == BombStates.Planted);
        await WaitPhaseAsync(observer, MatchPhases.RoundEnd);
    }

    private async Task KillAsync(Peer attacker, Peer victim, Peer observer)
    {
        var deadline = DateTime.UtcNow.AddSeconds(25);
        while (DateTime.UtcNow < deadline)
        {
            var arena = await ArenaAsync(observer);
            if (arena.Phase != MatchPhases.RoundLive)
            {
                return;
            }

            var target = Of(arena, victim);
            var self = Of(arena, attacker);
            if (target.Alive != true)
            {
                return;
            }

            if (self.Alive != true)
            {
                return;
            }

            if (Distance(self, target) > 1.6)
            {
                await MoveAsync(attacker, KeysToward(target.X!.Value - self.X!.Value, target.Y!.Value - self.Y!.Value));
            }
            else
            {
                await MoveAsync(attacker, default);
                await SendAsync(attacker, new ProtocolMessage { Type = MessageTypes.Aim, AimX = target.X, AimY = target.Y }, MessageTypes.Arena);
                if ((self.Cooldown ?? 0) <= 0)
                {
                    await attacker.Channel.SendAsync(new ProtocolMessage { Type = MessageTypes.Attack, AimX = target.X, AimY = target.Y }, _token);
                    await attacker.Channel.ReceiveAsync(_token);
                }
            }

            await Task.Delay(40, _token);
        }

        throw new InvalidOperationException($"Player {victim.Id} did not die");
    }

    private async Task WalkAsync(Peer peer, double x, double y)
    {
        var start = Of(await ArenaAsync(peer), peer);
        if (start.X is null || start.Y is null)
        {
            throw new InvalidOperationException($"Player {peer.Id} is off the map");
        }

        foreach (var (wayX, wayY) in ArenaRoute.Waypoints(start.X.Value, start.Y.Value, x, y))
        {
            var deadline = DateTime.UtcNow.AddSeconds(25);
            while (DateTime.UtcNow < deadline)
            {
                var self = Of(await ArenaAsync(peer), peer);
                if (self.X is null || self.Y is null)
                {
                    throw new InvalidOperationException($"Player {peer.Id} is off the map");
                }

                if (BombRules.Distance(self.X.Value, self.Y.Value, wayX, wayY) <= 0.6)
                {
                    await MoveAsync(peer, default);
                    break;
                }

                await MoveAsync(peer, KeysToward(wayX - self.X.Value, wayY - self.Y.Value));
                await Task.Delay(30, _token);
                if (DateTime.UtcNow >= deadline)
                {
                    throw new InvalidOperationException($"Player {peer.Id} did not reach {wayX},{wayY}");
                }
            }
        }

        var last = Of(await ArenaAsync(peer), peer);
        if (BombRules.Distance(last.X ?? 0, last.Y ?? 0, x, y) > 0.8)
        {
            throw new InvalidOperationException($"Player {peer.Id} did not reach {x},{y}");
        }
    }

    private async Task HoldUntilAsync(Peer peer, string type, Func<ProtocolMessage, bool> done)
    {
        await SendAsync(peer, new ProtocolMessage { Type = type, Held = true }, MessageTypes.Bomb);
        var deadline = DateTime.UtcNow.AddSeconds(8);
        while (DateTime.UtcNow < deadline)
        {
            var bomb = await QueryAsync(peer, MessageTypes.Bomb);
            if (done(bomb))
            {
                await SendAsync(peer, new ProtocolMessage { Type = type, Held = false }, MessageTypes.Bomb);
                return;
            }

            await Task.Delay(40, _token);
        }

        throw new InvalidOperationException($"{type} did not finish");
    }

    private async Task WaitBombAsync(Peer peer, Func<ProtocolMessage, bool> ready)
    {
        var deadline = DateTime.UtcNow.AddSeconds(8);
        while (DateTime.UtcNow < deadline)
        {
            var bomb = await QueryAsync(peer, MessageTypes.Bomb);
            if (ready(bomb))
            {
                return;
            }

            await Task.Delay(30, _token);
        }

        throw new InvalidOperationException("The bomb did not reach the expected state");
    }

    private async Task StartMatchAsync(List<Peer> peers)
    {
        foreach (var peer in peers)
        {
            await SendAsync(peer, new ProtocolMessage { Type = MessageTypes.Ready }, MessageTypes.LobbyState);
        }
    }

    private async Task<List<Peer>> JoinManyAsync(int count)
    {
        var peers = new List<Peer>();
        for (var i = 0; i < count; i++)
        {
            peers.Add(await JoinAsync($"harness-hud-{i}"));
        }

        return peers;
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

    private async Task<ProtocolMessage> WaitPhaseAsync(Peer peer, string phase)
    {
        var deadline = DateTime.UtcNow.AddSeconds(Math.Max(20, 220.0 / Math.Max(1, _scale) + 40));
        while (DateTime.UtcNow < deadline)
        {
            var state = await QueryAsync(peer, MessageTypes.Phase);
            if (state.Phase == phase)
            {
                return state;
            }

            await Task.Delay(30, _token);
        }

        throw new InvalidOperationException($"Timed out waiting for {phase}");
    }

    private Task<ProtocolMessage> ArenaAsync(Peer peer)
    {
        return SendAsync(peer, new ProtocolMessage { Type = MessageTypes.Arena }, MessageTypes.Arena);
    }

    private Task<ProtocolMessage> QueryAsync(Peer peer, string type)
    {
        return SendAsync(peer, new ProtocolMessage { Type = type }, type);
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

    private async Task<string?> ExpectErrorAsync(Peer peer, ProtocolMessage message, string error)
    {
        await peer.Channel.SendAsync(message, _token);
        var reply = await peer.Channel.ReceiveAsync(_token);
        Require(reply.Type == MessageTypes.Error && reply.Error == error, $"Expected error '{error}' after {message.Type}, got {reply.Type} {reply.Error}");
        return reply.Error;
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
        return BombRules.Distance(a.X!.Value, a.Y!.Value, b.X!.Value, b.Y!.Value);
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
