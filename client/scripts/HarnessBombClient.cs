using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

/// <summary>
/// Drives several connections from one headless client to prove the bomb slice.
/// </summary>
internal sealed class HarnessBombClient : IDisposable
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
    private readonly BombView _view;

    private HarnessBombClient(BombView view, CancellationToken token)
    {
        _view = view;
        _token = token;
        _host = System.Environment.GetEnvironmentVariable("ANTRAX_HOST") ?? ProtocolDefaults.Host;
        var raw = System.Environment.GetEnvironmentVariable("ANTRAX_PORT");
        _port = int.TryParse(raw, out var port) ? port : ProtocolDefaults.Port;
    }

    public static async Task RunAsync(Node host, bool timerOnly)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(240));
        var view = new BombView();
        host.AddChild(view);
        using var harness = new HarnessBombClient(view, timeout.Token);
        if (timerOnly)
        {
            await harness.RunTimerMatchAsync();
        }
        else
        {
            await harness.RunMatchAsync();
        }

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
        AssertInputMap();
        await AssertUnjoinedAsync();
        var peers = await JoinManyAsync(4);
        var first = peers[0];
        await AssertTrustBoundaryAsync(first);
        Require((await BombAsync(first)).BombState == BombStates.None, "A bomb existed in the lobby");
        await ExpectErrorAsync(first, Hold(MessageTypes.BombPlant, true), "cannot use the bomb in this phase");

        var (conquer, protect) = await StartMatchAsync(peers);
        var (carrier, mate, guard, backup) = (conquer[0], conquer[1], protect[0], protect[1]);
        await PickAsync(carrier, Characters.Brakk);
        await PickAsync(mate, Characters.Vexa);
        await PickAsync(guard, Characters.Brakk);
        await PickAsync(backup, Characters.Vexa);
        await ExpectErrorAsync(carrier, new ProtocolMessage { Type = MessageTypes.BombThrow }, "cannot use the bomb in this phase");

        await WaitPhaseAsync(first, MatchPhases.RoundLive);
        foreach (var peer in peers)
        {
            var spawned = await BombAsync(peer);
            Require(spawned.BombState == BombStates.Floor && spawned.X == BombRules.SpawnX && spawned.Y == BombRules.SpawnY, $"Bomb did not spawn for player {peer.Id}");
            _view.Apply(spawned, peer.Id);
            Require(_view.SiteCount == 2 && _view.BombShown, "Bomb view did not draw the sites and the bomb");
        }

        GD.Print($"CLIENT_BOMB_SPAWN x={BombRules.SpawnX} y={BombRules.SpawnY} seenBy=both");

        var late = await JoinAsync("harness-bomb-late");
        await ExpectErrorAsync(late, Hold(MessageTypes.BombDefuse, true), "cannot play until the next round");
        await LeaveAsync(late, first);

        await ExpectErrorAsync(carrier, Hold(MessageTypes.BombPlant, true), "only the carrier can plant");
        await ExpectErrorAsync(carrier, new ProtocolMessage { Type = MessageTypes.BombPlant }, "bomb hold requires held");
        await ExpectErrorAsync(guard, Hold(MessageTypes.BombDefuse, true), "bomb is not planted");

        var siteA = BombRules.SiteA;
        await WalkAllAsync((mate, BombRules.SpawnX - 1, 3), (guard, BombRules.SiteA.X - 1.5, BombRules.SiteA.Y + 0.25), (backup, BombRules.SiteA.X, 16), (carrier, BombRules.SpawnX, BombRules.SpawnY - 3.3));
        await Task.Delay(100, _token);
        Require((await BombAsync(carrier)).BombState == BombStates.Floor, "Pickup reached beyond 2.25 m");
        await WalkAsync(carrier, BombRules.SpawnX, BombRules.SpawnY - 1.8);
        var carried = await WaitBombAsync(mate, b => b.BombState == BombStates.Carried);
        Require(carried.CarrierId == carrier.Id, "The conquer player in range did not pick up the bomb");
        Require((await BombAsync(guard)).CarrierId == carrier.Id, "Protect did not see the carrier");
        AssertInput(carrier, guard, carried);

        await ExpectErrorAsync(mate, Hold(MessageTypes.BombPlant, true), "only the carrier can plant");
        await ExpectErrorAsync(mate, new ProtocolMessage { Type = MessageTypes.BombThrow }, "only the carrier can throw the bomb");
        await ExpectErrorAsync(carrier, Hold(MessageTypes.BombPlant, true), "not on a bomb site");

        // A throw toward a far point lands 6 m away, and a teammate there picks it up.
        var from = Of(await CombatAsync(carrier), carrier);
        await WalkAsync(mate, from.X!.Value + 9, from.Y!.Value);
        await AimAsync(carrier, from.X.Value + 20, from.Y.Value);
        var thrown = await ThrowAsync(carrier);
        Require(thrown.BombState == BombStates.Thrown && thrown.CarrierId is null, "Throw did not leave the carrier");
        var caught = await WaitBombAsync(carrier, b => b.BombState != BombStates.Thrown);
        Require(caught.CarrierId == mate.Id, "Teammate did not pick up the thrown bomb");
        await ExpectErrorAsync(carrier, Hold(MessageTypes.BombPlant, true), "only the carrier can plant");

        var thrower = Of(await CombatAsync(mate), mate);
        await AimAsync(mate, thrower.X!.Value, thrower.Y!.Value + 30);
        await ThrowAsync(mate);
        var landed = await WaitBombAsync(mate, b => b.BombState != BombStates.Thrown);
        Require(landed.BombState == BombStates.Floor && Math.Abs(BombRules.Distance(thrower.X.Value, thrower.Y.Value, landed.X!.Value, landed.Y!.Value) - BombRules.ThrowRangeMeters) < 0.01, $"Throw landed at ({landed.X}, {landed.Y})");
        await WalkAsync(carrier, landed.X!.Value, landed.Y!.Value);
        await WaitBombAsync(carrier, b => b.CarrierId == carrier.Id);

        // A drop at the carrier's feet waits 1 s before the thrower can take it back.
        var self = Of(await CombatAsync(carrier), carrier);
        await AimAsync(carrier, self.X!.Value, self.Y!.Value);
        var dropped = await ThrowAsync(carrier);
        Require(dropped.BombState == BombStates.Floor, "A throw at the carrier's feet did not drop");
        await Task.Delay(400, _token);
        Require((await BombAsync(carrier)).BombState == BombStates.Floor, "The thrower picked the bomb back up at once");
        await WaitBombAsync(carrier, b => b.CarrierId == carrier.Id);

        // Cover stops a throw.
        await WalkAsync(carrier, -3.8, -1);
        await AimAsync(carrier, -0.4, -1);
        await ThrowAsync(carrier);
        var stopped = await WaitBombAsync(carrier, b => b.BombState != BombStates.Thrown);
        Require(stopped.X > -3.2 && stopped.X < -3.0 && !ArenaMap.IsBlocked(stopped.X!.Value, stopped.Y!.Value), $"Throw into cover landed at ({stopped.X}, {stopped.Y})");
        await WalkAsync(carrier, stopped.X!.Value, stopped.Y!.Value);
        await WaitBombAsync(carrier, b => b.CarrierId == carrier.Id);
        Require(!BombRules.InReach(-3.8, -1, -1.2, -1, BombRules.PickupRadiusMeters), "Pickup reached through a Kiln wall");
        Require(!BombRules.InReach(-3.8, -1, -1.2, -1, BombRules.DefuseRangeMeters), "Defuse reached through a Kiln wall");
        Require(BombRules.InReach(-3.8, -1, -3.8, -0.2, BombRules.PickupRadiusMeters), "Pickup beside cover was refused");
        GD.Print("CLIENT_BOMB_THROW range=9 handoff=mate repickup=locked cover=stops");

        // Protect standing on the bomb does not pick it up.
        await WalkAllAsync((carrier, BombRules.SiteA.X, BombRules.SiteA.Y + 0.25), (mate, 5, BombRules.SiteA.Y));
        var onGuard = Of(await CombatAsync(guard), guard);
        await AimAsync(carrier, onGuard.X!.Value, onGuard.Y!.Value);
        await ThrowAsync(carrier);
        await WaitBombAsync(guard, b => b.BombState != BombStates.Thrown);
        await Task.Delay(150, _token);
        var underGuard = await BombAsync(guard);
        Require(underGuard.BombState == BombStates.Floor && BombRules.Distance(onGuard.X.Value, onGuard.Y.Value, underGuard.X!.Value, underGuard.Y!.Value) < BombRules.PickupRadiusMeters, "Protect picked up the bomb or was out of range");
        await WalkAsync(carrier, siteA.X, siteA.Y);
        await WaitBombAsync(carrier, b => b.CarrierId == carrier.Id);
        GD.Print("CLIENT_BOMB_PICKUP radius=2.25 protect=ignored");


        await MoveAsync(carrier, KeysToward(1, 0));
        await ExpectErrorAsync(carrier, Hold(MessageTypes.BombPlant, true), "cannot plant or defuse while moving");
        await MoveAsync(carrier, default);
        await WalkAsync(carrier, siteA.X, siteA.Y);

        await AssertInterruptsAsync(carrier, MessageTypes.BombPlant, BombActions.Plant, guard);
        await StartHoldAsync(carrier, MessageTypes.BombPlant);
        self = Of(await CombatAsync(carrier), carrier);
        await AimAsync(carrier, self.X!.Value, self.Y!.Value);
        var cancelled = await ThrowAsync(carrier);
        Require(cancelled.BombAction == BombActions.None && cancelled.ProgressMs is null, "A throw did not interrupt the plant");
        await ReleaseAsync(carrier, MessageTypes.BombPlant);
        await WaitBombAsync(carrier, b => b.CarrierId == carrier.Id);
        GD.Print("CLIENT_BOMB_PLANT_INTERRUPT release=reset move=reset attack=reset throw=reset");

        var planted = await PlantAsync(carrier, siteA);
        var timer = await SendAsync(guard, new ProtocolMessage { Type = MessageTypes.Timer }, MessageTypes.Timer);
        Require(timer.Timer == 0, $"timer reported {timer.Timer} after a plant");
        Require(planted.SecureMs is > 0 and <= BombRules.SecureMilliseconds, $"secureMs was {planted.SecureMs}");
        _view.Apply(planted, guard.Id);
        Require(_view.Status.Contains("Bomb planted at A", StringComparison.Ordinal), "Secure countdown was not shown");
        GD.Print("CLIENT_BOMB_PLANT site=A timer=0");

        await ExpectErrorAsync(carrier, Hold(MessageTypes.BombDefuse, true), "only protect can defuse");
        await WalkAsync(backup, 5, BombRules.SiteA.Y);
        await ExpectErrorAsync(backup, Hold(MessageTypes.BombDefuse, true), "too far from the bomb");
        await WalkAsync(backup, BombRules.SiteA.X - 1.5, BombRules.SiteA.Y + 1.5);
        await AssertInterruptsAsync(guard, MessageTypes.BombDefuse, BombActions.Defuse, carrier);
        GD.Print("CLIENT_BOMB_DEFUSE_INTERRUPT release=reset move=reset attack=reset");

        await StartHoldAsync(guard, MessageTypes.BombDefuse);
        await ExpectErrorAsync(backup, Hold(MessageTypes.BombDefuse, true), "someone is already defusing");
        await AttackAsync(carrier, guard);
        await SettleAsync(carrier);
        var hurt = Of(await CombatAsync(guard), guard);
        var still = await BombAsync(guard);
        Require(hurt.Health < hurt.MaxHealth && still.BombAction == BombActions.Defuse && still.ActorId == guard.Id, "Damage interrupted the defuse");
        _view.Apply(still, guard.Id);
        Require(_view.ProgressShown > 0, "Defuse progress bar was not shown");
        GD.Print("CLIENT_BOMB_DAMAGE interrupted=false");

        var defused = await WaitRoundEndAsync(first);
        Require(defused.RoundEndCause == RoundEndOrder.Objective && defused.Side == LobbySides.Protect, $"Expected a protect defuse win, got {defused.RoundEndCause} {defused.Side}");
        Require(defused.BombState == BombStates.None, "The bomb stayed after the round ended");
        GD.Print("CLIENT_BOMB_DEFUSE winner=protect cause=objective");

        // Round 2: the carrier dies, a teammate takes the bomb, and protect is wiped after a plant.
        await WaitPhaseAsync(first, MatchPhases.RoundLive);
        await WalkAsync(mate, BombRules.SpawnX, BombRules.SpawnY + 0.75);
        await WaitBombAsync(mate, b => b.CarrierId == mate.Id);
        await WalkAllAsync((carrier, BombRules.SpawnX + 4, 3), (guard, BombRules.SpawnX + 1.8, BombRules.SpawnY + 0.75), (backup, BombRules.SpawnX + 6, 0));
        var dying = Of(await CombatAsync(mate), mate);
        await KillAsync(mate, guard, backup);
        var fallen = await BombAsync(carrier);
        Require(fallen.BombState == BombStates.Floor && fallen.X == dying.X && fallen.Y == dying.Y, "The bomb did not drop where the carrier died");
        await ExpectErrorAsync(mate, new ProtocolMessage { Type = MessageTypes.BombThrow }, "cannot use the bomb while dead");
        await WalkAsync(carrier, dying.X!.Value, dying.Y!.Value);
        await WaitBombAsync(carrier, b => b.CarrierId == carrier.Id);
        GD.Print("CLIENT_BOMB_DEATH_DROP repicked=mate");

        var siteB = BombRules.SiteB;
        await WalkAllAsync((carrier, siteB.X, siteB.Y), (guard, siteB.X + 2, siteB.Y), (backup, siteB.X - 1, siteB.Y - 2.25));
        await PlantAsync(carrier, siteB);
        GD.Print("CLIENT_BOMB_PLANT site=B");
        await KillAsync(guard, carrier);
        await LeaveAsync(backup, carrier);
        var afterWipe = await BombAsync(first);
        Require(afterWipe.Phase == MatchPhases.RoundLive && afterWipe.BombState == BombStates.Planted, "Eliminating protect after a plant ended the round");
        GD.Print("CLIENT_BOMB_POST_PLANT_ELIMINATION continues=true");
        var secured = await WaitRoundEndAsync(first);
        Require(secured.RoundEndCause == RoundEndOrder.Objective && secured.Side == LobbySides.Conquer, $"Expected a conquer secure win after protect was wiped, got {secured.RoundEndCause} {secured.Side}");
        GD.Print("CLIENT_BOMB_POST_PLANT_SECURE winner=conquer cause=objective");

        // Round 3 after the swap: a disconnected carrier drops the bomb, and a disconnected defuser stops defusing.
        var newcomer = await JoinAsync("harness-bomb-newcomer");
        var third = await WaitPhaseAsync(first, MatchPhases.RoundLive);
        Require(Of(third, guard).Side == LobbySides.Conquer, "Sides did not swap");
        await WalkAsync(guard, BombRules.SpawnX, BombRules.SpawnY);
        await WaitBombAsync(guard, b => b.CarrierId == guard.Id);
        await WalkAsync(newcomer, BombRules.SpawnX + 4, BombRules.SpawnY);
        var leaving = Of(await CombatAsync(guard), guard);
        await LeaveAsync(guard, newcomer);
        guard = newcomer;
        var left = await BombAsync(guard);
        Require(left.BombState == BombStates.Floor && left.X == leaving.X && left.Y == leaving.Y, "The bomb did not drop where the carrier disconnected");
        await WalkAsync(guard, leaving.X!.Value, leaving.Y!.Value);
        await WaitBombAsync(guard, b => b.CarrierId == guard.Id);
        GD.Print("CLIENT_BOMB_DISCONNECT_DROP repicked=mate");

        await WalkAllAsync((guard, siteA.X, siteA.Y), (mate, 5, siteA.Y));
        await WalkAsync(mate, siteA.X - 1.5, siteA.Y);
        await PlantAsync(guard, siteA);
        await StartHoldAsync(mate, MessageTypes.BombDefuse);
        await LeaveAsync(mate, guard);
        Require((await BombAsync(guard)).BombAction == BombActions.None, "A disconnected defuser kept defusing");
        await LeaveAsync(carrier, guard);
        var emptied = await BombAsync(guard);
        Require(emptied.Phase == MatchPhases.RoundLive && emptied.BombState == BombStates.Planted, "Emptying protect after a plant ended the round");
        var laterSecure = await WaitRoundEndAsync(guard);
        Require(laterSecure.RoundEndCause == RoundEndOrder.Objective && laterSecure.Side == LobbySides.Conquer, $"Expected a conquer secure win after protect disconnected, got {laterSecure.RoundEndCause} {laterSecure.Side}");
        GD.Print("CLIENT_BOMB_DEFUSER_DISCONNECT defuse=reset emptied=continues");
    }

    private async Task RunTimerMatchAsync()
    {
        var peers = await JoinManyAsync(2);
        var (conquer, protect) = await StartMatchAsync(peers);
        var carrier = conquer[0];
        await PickAsync(carrier, Characters.Brakk);
        await WaitPhaseAsync(carrier, MatchPhases.RoundLive);
        await WalkAsync(carrier, BombRules.SpawnX, BombRules.SpawnY - 1.5);
        await WaitBombAsync(carrier, b => b.CarrierId == carrier.Id);
        await WalkAsync(carrier, BombRules.SiteB.X, BombRules.SiteB.Y);

        // Plant shortly before the 180 s timer would expire.
        while ((await SendAsync(carrier, new ProtocolMessage { Type = MessageTypes.Timer }, MessageTypes.Timer)).Timer > 20)
        {
            await Task.Delay(20, _token);
        }

        var scale = int.TryParse(System.Environment.GetEnvironmentVariable("ANTRAX_HARNESS_BOMB_SCALE"), out var value) ? value : 1;
        await PlantAsync(carrier, BombRules.SiteB);
        await Task.Delay((int)(25000.0 / scale), _token);
        var past = await BombAsync(protect[0]);
        Require(past.Phase == MatchPhases.RoundLive && past.BombState == BombStates.Planted, "The round timer ended a planted round");
        var ended = await WaitRoundEndAsync(protect[0]);
        Require(ended.RoundEndCause == RoundEndOrder.Objective && ended.Side == LobbySides.Conquer, $"Expected a conquer secure win, got {ended.RoundEndCause} {ended.Side}");
        GD.Print("CLIENT_BOMB_PLANTED_CONTINUES");
        GD.Print("CLIENT_BOMB_SECURE winner=conquer cause=objective");

        // A plant that cannot finish before expiry loses to the timer.
        await WaitPhaseAsync(carrier, MatchPhases.RoundLive);
        await WalkAsync(carrier, BombRules.SpawnX, BombRules.SpawnY - 1.5);
        await WaitBombAsync(carrier, b => b.CarrierId == carrier.Id);
        await WalkAsync(carrier, BombRules.SiteB.X, BombRules.SiteB.Y);
        while ((await SendAsync(carrier, new ProtocolMessage { Type = MessageTypes.Timer }, MessageTypes.Timer)).Timer > 2)
        {
            await Task.Delay(5, _token);
        }

        await StartHoldAsync(carrier, MessageTypes.BombPlant);
        var expired = await WaitRoundEndAsync(carrier);
        Require(expired.RoundEndCause == RoundEndOrder.Timer && expired.Side == LobbySides.Protect, $"Expected a protect timer win, got {expired.RoundEndCause} {expired.Side}");
        GD.Print("CLIENT_BOMB_TIMER winner=protect cause=timer");
    }

    private static void AssertInputMap()
    {
        foreach (var (action, key) in new[] { (BombInput.UseAction, Key.C), (BombInput.ThrowAction, Key.G) })
        {
            Require(InputMap.HasAction(action), $"Missing input action {action}");
            Require(InputMap.ActionGetEvents(action).OfType<InputEventKey>().Any(e => e.PhysicalKeycode == key), $"{action} is not bound to {key}");
        }
    }

    private static void AssertInput(Peer carrier, Peer guard, ProtocolMessage carried)
    {
        var input = new BombInput();
        var press = input.Next(true, false, MatchPhases.RoundLive, LobbySides.Conquer, carrier.Id, carried);
        Require(press.Count == 1 && press[0].Type == MessageTypes.BombPlant && press[0].Held == true, "C did not start a plant");
        Require(input.Next(true, false, MatchPhases.RoundLive, LobbySides.Conquer, carrier.Id, carried).Count == 0, "Holding C resent the plant");
        var release = input.Next(false, false, MatchPhases.RoundLive, LobbySides.Conquer, carrier.Id, carried);
        Require(release.Count == 1 && release[0].Held == false, "Releasing C did not release the plant");
        var thrown = input.Next(false, true, MatchPhases.RoundLive, LobbySides.Conquer, carrier.Id, carried);
        Require(thrown.Count == 1 && thrown[0].Type == MessageTypes.BombThrow, "G did not throw");
        var planted = new ProtocolMessage { Type = MessageTypes.Bomb, BombState = BombStates.Planted };
        var defuse = new BombInput().Next(true, false, MatchPhases.RoundLive, LobbySides.Protect, guard.Id, planted);
        Require(defuse.Count == 1 && defuse[0].Type == MessageTypes.BombDefuse, "C did not start a defuse");
        GD.Print("CLIENT_BOMB_INPUT use=C throw=G");
    }

    private async Task AssertInterruptsAsync(Peer actor, string type, string action, Peer bystander)
    {
        var started = await StartHoldAsync(actor, type);
        Require(started.BombAction == action && started.ActorId == actor.Id, $"{action} did not start");
        await Task.Delay(100, _token);
        Require((await BombAsync(bystander)).ProgressMs > 0, $"{action} progress was not reported");
        await AimAsync(actor, 0, 0);
        Require((await BombAsync(actor)).BombAction == action, $"Aiming interrupted the {action}");
        await SendAsync(actor, new ProtocolMessage { Type = MessageTypes.Skill, Slot = "q" }, MessageTypes.Combat);
        Require((await BombAsync(actor)).BombAction == BombActions.None, $"A skill did not interrupt the {action}");
        await ExpectErrorAsync(actor, Hold(type, true), "release before restarting");
        await ReleaseAsync(actor, type);
        var restarted = await StartHoldAsync(actor, type);
        Require(restarted.BombAction == action, $"{action} did not restart after the skill interrupt");
        var otherType = type == MessageTypes.BombPlant ? MessageTypes.BombDefuse : MessageTypes.BombPlant;
        var otherAction = action == BombActions.Plant ? BombActions.Defuse : BombActions.Plant;
        await ExpectErrorAsync(actor, Hold(otherType, false), $"not holding {otherAction}");
        var released = await ReleaseAsync(actor, type);
        Require(released.BombAction == BombActions.None && released.ProgressMs is null, $"Releasing did not reset the {action}");

        var again = await StartHoldAsync(actor, type);
        Require(again.ProgressMs < 1000, $"The {action} did not restart from zero");
        var home = Of(await CombatAsync(actor), actor);
        await MoveAsync(actor, KeysToward(1, 0));
        await MoveAsync(actor, default);
        Require((await BombAsync(actor)).BombAction == BombActions.None, $"Moving did not interrupt the {action}");
        await ExpectErrorAsync(actor, Hold(type, true), "release before restarting");
        await ReleaseAsync(actor, type);
        await WalkAsync(actor, home.X!.Value, home.Y!.Value);

        await StartHoldAsync(actor, type);
        var other = Of(await CombatAsync(actor), bystander);
        await SendAsync(actor, new ProtocolMessage { Type = MessageTypes.Attack, AimX = (2 * home.X.Value) - other.X!.Value, AimY = (2 * home.Y.Value) - other.Y!.Value }, MessageTypes.Combat);
        Require((await BombAsync(actor)).BombAction == BombActions.None, $"Attacking did not interrupt the {action}");
        await ReleaseAsync(actor, type);
        await SettleAsync(actor);
    }

    private async Task<ProtocolMessage> PlantAsync(Peer carrier, BombSite site)
    {
        var started = await StartHoldAsync(carrier, MessageTypes.BombPlant);
        Require(started.SiteId == site.Id, $"Planting at {started.SiteId}, expected {site.Id}");
        var planted = await WaitBombAsync(carrier, b => b.BombState == BombStates.Planted);
        Require(planted.SiteId == site.Id && planted.CarrierId is null, "Planted bomb state was wrong");
        await ReleaseAsync(carrier, MessageTypes.BombPlant);
        return planted;
    }

    private async Task AssertUnjoinedAsync()
    {
        using var stray = await LiveGameClient.OpenAsync(_host, _port, _token);
        var peer = new Peer(stray, 0);
        foreach (var type in new[] { MessageTypes.Bomb, MessageTypes.BombThrow, MessageTypes.BombPlant, MessageTypes.BombDefuse })
        {
            await ExpectErrorAsync(peer, new ProtocolMessage { Type = type }, $"join required before {type}");
        }
    }

    private async Task AssertTrustBoundaryAsync(Peer peer)
    {
        await ExpectErrorAsync(peer, new ProtocolMessage { Type = MessageTypes.Bomb, BombState = BombStates.Planted }, "client cannot set bomb state");
        await ExpectErrorAsync(peer, new ProtocolMessage { Type = MessageTypes.BombPlant, Held = true, CarrierId = peer.Id }, "client cannot set bomb state");
        await ExpectErrorAsync(peer, new ProtocolMessage { Type = MessageTypes.BombPlant, Held = true, SiteId = "A" }, "client cannot set bomb state");
        await ExpectErrorAsync(peer, new ProtocolMessage { Type = MessageTypes.BombDefuse, Held = true, ProgressMs = 10000 }, "client cannot set bomb state");
        await ExpectErrorAsync(peer, new ProtocolMessage { Type = MessageTypes.Bomb, SecureMs = 0 }, "client cannot set bomb state");
        await ExpectErrorAsync(peer, new ProtocolMessage { Type = MessageTypes.Ping, ActorId = peer.Id }, "client cannot set bomb state");
        await ExpectErrorAsync(peer, new ProtocolMessage { Type = MessageTypes.BombThrow, BombAction = BombActions.Plant }, "client cannot set bomb state");
        await ExpectErrorAsync(peer, new ProtocolMessage { Type = MessageTypes.BombThrow, X = 4, Y = 8 }, "client cannot set position");
        await ExpectErrorAsync(peer, new ProtocolMessage { Type = MessageTypes.BombThrow, AimX = 4, AimY = 8 }, "client cannot set aim on this message");
        await ExpectErrorAsync(peer, new ProtocolMessage { Type = MessageTypes.Bomb, Held = true }, "client cannot send a bomb hold on this message");
        await ExpectErrorAsync(peer, new ProtocolMessage { Type = MessageTypes.BombPlant, Held = true, PlayerId = peer.Id + 1 }, "client cannot choose playerId");
        GD.Print("CLIENT_BOMB_CONTROL_REJECTED");
    }

    private async Task<List<Peer>> JoinManyAsync(int count)
    {
        var peers = new List<Peer>();
        for (var i = 0; i < count; i++)
        {
            peers.Add(await JoinAsync($"harness-bomb-{i}"));
        }

        return peers;
    }

    private async Task<(Peer[] Conquer, Peer[] Protect)> StartMatchAsync(List<Peer> peers)
    {
        foreach (var peer in peers)
        {
            await SendAsync(peer, new ProtocolMessage { Type = MessageTypes.Ready }, MessageTypes.LobbyState);
        }

        var start = await WaitPhaseAsync(peers[0], MatchPhases.MatchStart);
        var conquer = peers.Where(p => Of(start, p).Side == LobbySides.Conquer).OrderBy(p => p.Id).ToArray();
        var protect = peers.Where(p => Of(start, p).Side == LobbySides.Protect).OrderBy(p => p.Id).ToArray();
        Require(conquer.Length == peers.Count / 2 && protect.Length == peers.Count / 2, "Sides were not even");
        return (conquer, protect);
    }

    private Task<ProtocolMessage> PickAsync(Peer peer, Character character)
    {
        return SendAsync(peer, new ProtocolMessage { Type = MessageTypes.Character, Character = character.Id }, MessageTypes.Combat);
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

    private async Task AttackAsync(Peer attacker, Peer target)
    {
        var state = await CombatAsync(attacker);
        var cooldown = Of(state, attacker).Cooldown ?? 0;
        if (cooldown > 0)
        {
            await Task.Delay((int)(cooldown * 1000) + 40, _token);
            state = await CombatAsync(attacker);
        }

        var aim = Of(state, target);
        await SendAsync(attacker, new ProtocolMessage { Type = MessageTypes.Attack, AimX = aim.X, AimY = aim.Y }, MessageTypes.Combat);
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

    private async Task SettleAsync(Peer peer)
    {
        await Task.Delay(80, _token);
        while ((await CombatAsync(peer)).Projectiles!.Count > 0)
        {
            await Task.Delay(20, _token);
        }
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

    private async Task<ProtocolMessage> WaitBombAsync(Peer peer, Func<ProtocolMessage, bool> done)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (true)
        {
            var bomb = await BombAsync(peer);
            if (done(bomb))
            {
                return bomb;
            }

            Require(DateTime.UtcNow < deadline, $"Bomb stayed {bomb.BombState} action={bomb.BombAction} carrier={bomb.CarrierId} at ({bomb.X}, {bomb.Y})");
            await Task.Delay(15, _token);
        }
    }

    private async Task<ProtocolMessage> WaitRoundEndAsync(Peer peer)
    {
        while (true)
        {
            var bomb = await BombAsync(peer);
            if (bomb.Phase != MatchPhases.RoundLive)
            {
                return bomb;
            }

            await Task.Delay(20, _token);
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

    private Task<ProtocolMessage> BombAsync(Peer peer)
    {
        return SendAsync(peer, new ProtocolMessage { Type = MessageTypes.Bomb }, MessageTypes.Bomb);
    }

    private Task<ProtocolMessage> ThrowAsync(Peer peer)
    {
        return SendAsync(peer, new ProtocolMessage { Type = MessageTypes.BombThrow }, MessageTypes.Bomb);
    }

    private Task<ProtocolMessage> StartHoldAsync(Peer peer, string type)
    {
        return SendAsync(peer, Hold(type, true), MessageTypes.Bomb);
    }

    private Task<ProtocolMessage> ReleaseAsync(Peer peer, string type)
    {
        return SendAsync(peer, Hold(type, false), MessageTypes.Bomb);
    }

    private Task<ProtocolMessage> AimAsync(Peer peer, double x, double y)
    {
        return SendAsync(peer, new ProtocolMessage { Type = MessageTypes.Aim, AimX = x, AimY = y }, MessageTypes.Arena);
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

    private static ProtocolMessage Hold(string type, bool held)
    {
        return new ProtocolMessage { Type = type, Held = held };
    }

    private static SessionPlayer Of(ProtocolMessage state, Peer peer)
    {
        return state.Players!.Single(player => player.PlayerId == peer.Id);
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
