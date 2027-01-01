using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Antrax.Protocol;
using Antrax.Rpc;

namespace Antrax.EndToEndTests;

public sealed class ProtocolPathTests
{
    [Fact]
    public async Task ShortClientAndServerPathOverTheProtocol()
    {
        await using var server = await TestServer.StartAsync(clockScale: 10);
        await using var ada = await ProtocolClient.JoinAsync(server.Port, server.Fingerprint, "ada");
        await using var beau = await ProtocolClient.JoinAsync(server.Port, server.Fingerprint, "beau");

        Assert.NotEqual(ada.PlayerId, beau.PlayerId);

        var pong = await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ping, Id = "e2e-ping" });
        Assert.Equal(MessageTypes.Pong, pong.Type);
        Assert.Equal("e2e-ping", pong.Id);

        var session = await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Session });
        Assert.Equal(MessageTypes.SessionState, session.Type);
        Assert.Equal(2, session.Players?.Count);

        var refused = await ada.RequestAsync(new ProtocolMessage
        {
            Type = MessageTypes.Move,
            X = 1,
            Y = 2,
            W = true,
        });
        Assert.Equal(MessageTypes.Error, refused.Type);
        Assert.Equal("client cannot set position", refused.Error);

        var lobby = await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Lobby });
        Assert.Equal(LobbyPhases.Lobby, lobby.Phase);
        Assert.All(lobby.Players!, player => Assert.Null(player.Side));

        await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ready });
        var started = await beau.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ready });
        Assert.Equal(LobbyPhases.Started, started.Phase);

        var phase = await WaitForPhaseAsync(ada, MatchPhases.MatchStart);
        Assert.Equal(MatchPhases.MatchStart, phase.Phase);
        Assert.False(phase.CanFight);

        var sides = await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Sides });
        Assert.Contains(sides.Players!, player => player.Side == LobbySides.Conquer);
        Assert.Contains(sides.Players!, player => player.Side == LobbySides.Protect);

        var credits = await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.CyberCredits });
        Assert.Equal(MessageTypes.CyberCredits, credits.Type);
        Assert.Equal(400, credits.CyberCredits);
        var bought = await ada.RequestAsync(new ProtocolMessage
        {
            Type = MessageTypes.Purchases,
            Purchase = PurchaseActions.Buy,
            Item = "crystal-chip",
        });
        Assert.Equal(MessageTypes.Purchases, bought.Type);
        Assert.Equal(200, bought.CyberCredits);
        var items = await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Items });
        Assert.Contains(items.StorePlayers!.Single(player => player.PlayerId == ada.PlayerId).Items!, item => item == "crystal-chip");

        await WaitForPhaseAsync(ada, MatchPhases.RoundLive, TimeSpan.FromSeconds(12));
        var arena = await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Arena });
        Assert.Equal(MatchPhases.RoundLive, arena.Phase);
        Assert.All(arena.Players!, player => Assert.True(player.OnMap));

        await ada.SendIntentAsync(new ProtocolMessage { Type = MessageTypes.Move, W = true });
        Assert.Equal(MessageTypes.Arena, (await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Arena })).Type);

        await ada.SendIntentAsync(new ProtocolMessage { Type = MessageTypes.Move, W = true });
        await ada.SendIntentAsync(new ProtocolMessage { Type = MessageTypes.Aim, AimX = 1, AimY = 0 });
        var pongAfterIntent = await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ping, Id = "after-intent" });
        Assert.Equal(MessageTypes.Pong, pongAfterIntent.Type);

        var bomb = await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Bomb });
        Assert.Equal(BombStates.Floor, bomb.BombState);
        Assert.Equal(BombRules.SpawnX, bomb.X);

        var score = await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Score });
        Assert.Equal(0, score.ConquerScore);
        Assert.Equal(0, score.ProtectScore);

        await AssertBombVisibilityAsync(ada, beau, sides);
    }

    [Fact]
    public async Task LiveMatchKeepsWorldMetersWhileTheCameraSitsAtTheMidpoint()
    {
        Assert.Equal(45, ArenaMap.CameraYawDegrees);
        Assert.Equal(36, ArenaMap.CameraPitchDownDegrees);
        Assert.Equal((27 + 16) / 2.0, ArenaMap.CameraHeightMeters);
        Assert.Equal((18 + 8.5) / 2.0, ArenaMap.CameraViewHeightMeters);
        Assert.Equal(64, ArenaMap.WidthMeters);
        Assert.Equal(42, ArenaMap.DepthMeters);
        Assert.Equal(-28, ArenaMap.ConquerSpawnX);
        Assert.Equal(26, ArenaMap.ProtectSpawnX);
        Assert.Equal(0.6, Characters.HitboxRadiusMeters);
        Assert.Equal(10.2, Characters.Brakk.SpeedMetersPerSecond);
        Assert.Equal(3.0, Characters.Brakk.RangeMeters);

        await using var server = await TestServer.StartAsync();
        await using var ada = await ProtocolClient.JoinAsync(server.Port, server.Fingerprint, "ada");
        await using var beau = await ProtocolClient.JoinAsync(server.Port, server.Fingerprint, "beau");
        await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ready });
        await beau.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ready });

        var limit = DateTime.UtcNow + TimeSpan.FromSeconds(8);
        ProtocolMessage? arena = null;
        while (DateTime.UtcNow < limit)
        {
            arena = ada.Snapshots.LatestArena;
            if (arena is { Push: true, Phase: MatchPhases.RoundLive })
            {
                break;
            }

            await Task.Delay(20);
        }

        Assert.NotNull(arena);
        Assert.Equal(MatchPhases.RoundLive, arena!.Phase);
        Assert.All(arena.Players!, player => Assert.True(player.OnMap));
        Assert.Contains(arena.Players!, player => player.X == ArenaMap.ConquerSpawnX);
        Assert.Contains(arena.Players!, player => player.X == ArenaMap.ProtectSpawnX);

        await ada.SendIntentAsync(new ProtocolMessage { Type = MessageTypes.Move, W = true });
        var moved = await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Arena });
        Assert.Equal(MessageTypes.Arena, moved.Type);
        Assert.Equal(MatchPhases.RoundLive, moved.Phase);
        Assert.All(moved.Players!, player => Assert.True(player.OnMap));
    }

    [Fact]
    public async Task ServerPushesArenaAndBombSnapshotsWithoutAPoll()
    {
        await using var server = await TestServer.StartAsync();
        await using var ada = await ProtocolClient.JoinAsync(server.Port, server.Fingerprint, "ada");
        await using var beau = await ProtocolClient.JoinAsync(server.Port, server.Fingerprint, "beau");
        await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ready });
        await beau.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ready });

        // Pushes start in match_start, when the bomb is still none. The floor spawn is a live-round snapshot.
        var limit = DateTime.UtcNow + TimeSpan.FromSeconds(8);
        while (DateTime.UtcNow < limit)
        {
            var arena = ada.Snapshots.LatestArena;
            var bomb = ada.Snapshots.LatestBomb;
            if (arena is { Push: true, Phase: MatchPhases.RoundLive }
                && bomb is { Push: true, BombState: BombStates.Floor })
            {
                break;
            }

            await Task.Delay(20);
        }

        Assert.NotNull(ada.Snapshots.LatestArena);
        Assert.Equal(true, ada.Snapshots.LatestArena!.Push);
        Assert.Equal(MatchPhases.RoundLive, ada.Snapshots.LatestArena.Phase);
        Assert.NotNull(ada.Snapshots.LatestArena.Tick);
        Assert.All(ada.Snapshots.LatestArena.Players!, player => Assert.True(player.OnMap));
        Assert.NotNull(ada.Snapshots.LatestBomb);
        Assert.Equal(true, ada.Snapshots.LatestBomb!.Push);
        Assert.Equal(BombStates.Floor, ada.Snapshots.LatestBomb.BombState);
        Assert.Equal(BombRules.SpawnX, ada.Snapshots.LatestBomb.X);
        Assert.Equal(BombRules.SpawnY, ada.Snapshots.LatestBomb.Y);
    }

    [Fact]
    public async Task DuplicateNameSeventhJoinAndJoinCodeAreRefused()
    {
        await using var open = await TestServer.StartAsync();
        await using var first = await ProtocolClient.JoinAsync(open.Port, open.Fingerprint, "ada");
        var duplicate = await ProtocolClient.TryJoinAsync(open.Port, open.Fingerprint, "ada");
        Assert.Equal("name already in use", duplicate.Error);

        var extras = new List<ProtocolClient>();
        try
        {
            for (var i = 2; i <= 6; i++)
            {
                extras.Add(await ProtocolClient.JoinAsync(open.Port, open.Fingerprint, $"p{i}"));
            }

            var seventh = await ProtocolClient.TryJoinAsync(open.Port, open.Fingerprint, "p7");
            Assert.Equal("lobby is full", seventh.Error);
        }
        finally
        {
            foreach (var client in extras)
            {
                await client.DisposeAsync();
            }
        }

        await using var locked = await TestServer.StartAsync(joinCode: "abcdefgh");
        var missing = await ProtocolClient.TryJoinAsync(locked.Port, locked.Fingerprint, "ada");
        Assert.Equal("invalid join code", missing.Error);
        var wrong = await ProtocolClient.TryJoinAsync(locked.Port, locked.Fingerprint, "ada", "wrongcode");
        Assert.Equal("invalid join code", wrong.Error);
        await using var accepted = await ProtocolClient.JoinAsync(locked.Port, locked.Fingerprint, "ada", "abcdefgh");
        Assert.True(accepted.PlayerId > 0);
    }

    [Fact]
    public async Task LobbyDisconnectIssuesANewPlayerIdAndALostConnectionLeavesTheOtherPlayer()
    {
        await using var server = await TestServer.StartAsync();
        var ada = await ProtocolClient.JoinAsync(server.Port, server.Fingerprint, "ada");
        var firstId = ada.PlayerId;
        var token = ada.ReconnectToken;
        await ada.DisposeAsync();

        await using var beau = await ProtocolClient.JoinAsync(server.Port, server.Fingerprint, "beau");
        await using var cam = await ProtocolClient.JoinAsync(server.Port, server.Fingerprint, "cam");
        Assert.NotEqual(firstId, cam.PlayerId);
        var session = await beau.RequestAsync(new ProtocolMessage { Type = MessageTypes.Session });
        Assert.Equal(2, session.Players?.Count);
        Assert.DoesNotContain(session.Players!, player => player.PlayerId == firstId);

        var stale = await ProtocolClient.TryJoinAsync(server.Port, server.Fingerprint, "ada", reconnectToken: token);
        Assert.Null(stale.Error);
        Assert.NotEqual(firstId, stale.PlayerId);
    }

    [Fact]
    public async Task MatchReconnectUsesTheTokenAndALateJoinCannotTakeTheReservedSlot()
    {
        await using var server = await TestServer.StartAsync();
        var ada = await ProtocolClient.JoinAsync(server.Port, server.Fingerprint, "ada");
        await using var beau = await ProtocolClient.JoinAsync(server.Port, server.Fingerprint, "beau");
        Assert.False(string.IsNullOrWhiteSpace(ada.ReconnectToken));
        var reservedId = ada.PlayerId;
        var token = ada.ReconnectToken;

        await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ready });
        await beau.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ready });
        await WaitForPhaseAsync(beau, MatchPhases.MatchStart);
        await ada.DisposeAsync();

        var nameOnly = await ProtocolClient.TryJoinAsync(server.Port, server.Fingerprint, "ada");
        Assert.Equal("name already in use", nameOnly.Error);

        await using var late = await ProtocolClient.JoinAsync(server.Port, server.Fingerprint, "cam");
        Assert.NotEqual(reservedId, late.PlayerId);

        await using var returned = await ProtocolClient.JoinAsync(server.Port, server.Fingerprint, "ada", reconnectToken: token);
        Assert.Equal(reservedId, returned.PlayerId);
        var refusedToken = await returned.RequestAsync(new ProtocolMessage
        {
            Type = MessageTypes.Ping,
            Id = "token-on-ping",
            ReconnectToken = token,
        });
        Assert.Equal(MessageTypes.Error, refusedToken.Type);
        Assert.Equal("reconnectToken is only allowed on join", refusedToken.Error);
        var sides = await returned.RequestAsync(new ProtocolMessage { Type = MessageTypes.Sides });
        var self = Assert.Single(sides.Players!, player => player.PlayerId == reservedId);
        Assert.False(self.CanPlay);
        var session = await beau.RequestAsync(new ProtocolMessage { Type = MessageTypes.Session });
        Assert.Contains(session.Players!, player => player.PlayerId == reservedId);
    }

    [Fact]
    public async Task IdleClientIsDisconnectedAfterTheTimeout()
    {
        await using var server = await TestServer.StartAsync(idleScale: 60);
        await using var ada = await ProtocolClient.JoinAsync(server.Port, server.Fingerprint, "ada");
        await Task.Delay(TimeSpan.FromSeconds(5));
        await Assert.ThrowsAnyAsync<Exception>(() => ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ping, Id = "idle" }));
    }

    private static async Task<ProtocolMessage> WaitForPhaseAsync(ProtocolClient client, string phase, TimeSpan? timeout = null)
    {
        var limit = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(3));
        ProtocolMessage last = new();
        while (DateTime.UtcNow < limit)
        {
            last = await client.RequestAsync(new ProtocolMessage { Type = MessageTypes.Phase });
            if (last.Phase == phase)
            {
                return last;
            }

            await Task.Delay(50);
        }

        Assert.Fail($"phase stayed {last.Phase} instead of {phase}");
        return last;
    }

    private static async Task AssertBombVisibilityAsync(ProtocolClient ada, ProtocolClient beau, ProtocolMessage sides)
    {
        var conquerId = sides.Players!.Single(player => player.Side == LobbySides.Conquer).PlayerId;
        var conquer = ada.PlayerId == conquerId ? ada : beau;
        var protect = ada.PlayerId == conquerId ? beau : ada;

        var floor = await WaitBombAsync(protect, bomb => bomb.BombState == BombStates.Floor);
        Assert.True(BombVisibility.SeesBomb(LobbySides.Protect, floor));
        Assert.True(BombVisibility.SeesBomb(LobbySides.Conquer, floor));
        Assert.False(BombVisibility.DrawsBombArrow(LobbySides.Protect));
        Assert.False(BombVisibility.DrawsBombArrow(LobbySides.Conquer));

        await WalkToAsync(conquer, BombRules.SpawnX, BombRules.SpawnY, 1.2);
        var carried = await WaitBombAsync(protect, bomb => bomb.BombState == BombStates.Carried);
        Assert.Equal(conquer.PlayerId, carried.CarrierId);
        Assert.NotNull(carried.X);
        Assert.NotNull(carried.Y);
        Assert.Equal(BombStates.Carried, (await conquer.RequestAsync(new ProtocolMessage { Type = MessageTypes.Bomb })).BombState);
        Assert.False(BombVisibility.SeesBomb(LobbySides.Protect, carried));
        Assert.True(BombVisibility.SeesBomb(LobbySides.Conquer, carried));

        var carrier = (await conquer.RequestAsync(new ProtocolMessage { Type = MessageTypes.Arena }))
            .Players!.Single(player => player.PlayerId == conquer.PlayerId);
        await conquer.SendIntentAsync(new ProtocolMessage
        {
            Type = MessageTypes.Aim,
            AimX = (carrier.X ?? 0) + 4,
            AimY = carrier.Y ?? 0,
        });
        await Task.Delay(50);
        var thrown = await conquer.RequestAsync(new ProtocolMessage { Type = MessageTypes.BombThrow });
        Assert.Equal(MessageTypes.Bomb, thrown.Type);
        var dropped = await WaitBombAsync(protect, bomb => bomb.BombState is BombStates.Thrown or BombStates.Floor);
        Assert.True(BombVisibility.SeesBomb(LobbySides.Protect, dropped));
        Assert.True(BombVisibility.SeesBomb(LobbySides.Conquer, dropped));
        var landed = await WaitBombAsync(protect, bomb => bomb.BombState == BombStates.Floor);
        Assert.True(BombVisibility.SeesBomb(LobbySides.Protect, landed));

        await Task.Delay(1100);
        await WalkToAsync(conquer, landed.X ?? BombRules.SpawnX, landed.Y ?? BombRules.SpawnY, 1.2);
        carried = await WaitBombAsync(protect, bomb => bomb.BombState == BombStates.Carried);
        Assert.False(BombVisibility.SeesBomb(LobbySides.Protect, carried));

        await WalkToAsync(conquer, BombRules.SiteA.X, BombRules.SiteA.Y, 1.2);
        await StopAsync(conquer);
        var plant = await conquer.RequestAsync(new ProtocolMessage { Type = MessageTypes.BombPlant, Held = true });
        Assert.Equal(MessageTypes.Bomb, plant.Type);
        var planted = await WaitBombAsync(protect, bomb => bomb.BombState == BombStates.Planted, TimeSpan.FromSeconds(6));
        Assert.Equal("A", planted.SiteId);
        Assert.True(BombVisibility.SeesBomb(LobbySides.Protect, planted));
        Assert.True(BombVisibility.SeesBomb(LobbySides.Conquer, planted));
        await conquer.RequestAsync(new ProtocolMessage { Type = MessageTypes.BombPlant, Held = false });
    }

    private static async Task WalkToAsync(ProtocolClient client, double targetX, double targetY, double arriveMeters)
    {
        var limit = DateTime.UtcNow + TimeSpan.FromSeconds(12);
        while (DateTime.UtcNow < limit)
        {
            var arena = await client.RequestAsync(new ProtocolMessage { Type = MessageTypes.Arena });
            if (arena.Phase != MatchPhases.RoundLive)
            {
                Assert.Fail($"walk stopped because phase was {arena.Phase}");
            }

            var self = arena.Players!.Single(player => player.PlayerId == client.PlayerId);
            var fromX = self.X ?? 0;
            var fromY = self.Y ?? 0;
            if (BombRules.Distance(fromX, fromY, targetX, targetY) <= arriveMeters)
            {
                await StopAsync(client);
                return;
            }

            var route = ArenaRoute.Waypoints(fromX, fromY, targetX, targetY);
            var (wayX, wayY) = route[0];
            if (route.Count > 1 && BombRules.Distance(fromX, fromY, wayX, wayY) <= 0.45)
            {
                (wayX, wayY) = route[1];
            }

            await StepTowardAsync(client, wayX - fromX, wayY - fromY);
            await Task.Delay(40);
        }

        var last = (await client.RequestAsync(new ProtocolMessage { Type = MessageTypes.Arena }))
            .Players!.Single(player => player.PlayerId == client.PlayerId);
        Assert.Fail($"player {client.PlayerId} did not reach ({targetX}, {targetY}) from ({last.X}, {last.Y})");
    }

    private static async Task StepTowardAsync(ProtocolClient client, double dx, double dy)
    {
        var bestDot = double.NegativeInfinity;
        var best = (W: false, A: false, S: false, D: false);
        foreach (var w in new[] { false, true })
        {
            foreach (var a in new[] { false, true })
            {
                foreach (var s in new[] { false, true })
                {
                    foreach (var d in new[] { false, true })
                    {
                        if (w == s && a == d)
                        {
                            continue;
                        }

                        var (mx, my) = ArenaMap.ScreenRelativeMove(w, a, s, d);
                        var dot = (mx * dx) + (my * dy);
                        if (dot > bestDot)
                        {
                            bestDot = dot;
                            best = (w, a, s, d);
                        }
                    }
                }
            }
        }

        await client.SendIntentAsync(new ProtocolMessage
        {
            Type = MessageTypes.Move,
            W = best.W,
            A = best.A,
            S = best.S,
            D = best.D,
        });
    }

    private static async Task StopAsync(ProtocolClient client)
    {
        await client.SendIntentAsync(new ProtocolMessage { Type = MessageTypes.Move });
        await Task.Delay(80);
    }

    private static async Task<ProtocolMessage> WaitBombAsync(
        ProtocolClient client,
        Func<ProtocolMessage, bool> done,
        TimeSpan? timeout = null)
    {
        var limit = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(8));
        ProtocolMessage last = new();
        while (DateTime.UtcNow < limit)
        {
            last = await client.RequestAsync(new ProtocolMessage { Type = MessageTypes.Bomb });
            if (done(last))
            {
                return last;
            }

            await Task.Delay(40);
        }

        Assert.Fail($"bomb stayed {last.BombState} at ({last.X}, {last.Y})");
        return last;
    }
}

internal sealed class TestServer : IAsyncDisposable
{
    private readonly Process _process;

    private TestServer(Process process, int port, string fingerprint, string identityPath, StringBuilder log)
    {
        _process = process;
        Port = port;
        Fingerprint = fingerprint;
        IdentityPath = identityPath;
        Log = log;
    }

    public int Port { get; }

    public string Fingerprint { get; }

    public string IdentityPath { get; }

    public StringBuilder Log { get; }

    public static async Task<TestServer> StartAsync(string? joinCode = null, int idleScale = 1, bool dropNextUdpSnapshot = false, int? port = null, string? identityPath = null, string? buildId = null, int clockScale = 20)
    {
        port ??= FreePort();
        identityPath ??= Path.Combine(Path.GetTempPath(), "antrax-e2e-identity-" + Guid.NewGuid().ToString("N"));
        var dll = ServerDllPath();
        var start = new ProcessStartInfo
        {
            FileName = "dotnet",
            ArgumentList = { "exec", dll },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.Environment["ANTRAX_HOST"] = "127.0.0.1";
        start.Environment["ANTRAX_PORT"] = port.Value.ToString(CultureInfo.InvariantCulture);
        start.Environment["ANTRAX_HARNESS_CLOCK_SCALE"] = clockScale.ToString(CultureInfo.InvariantCulture);
        start.Environment["ANTRAX_HARNESS_IDLE_SCALE"] = idleScale.ToString(CultureInfo.InvariantCulture);
        start.Environment[RpcServerIdentity.PathVariable] = identityPath;
        start.Environment.Remove("ANTRAX_JOIN_CODE");
        start.Environment.Remove("ANTRAX_UDP_DROP_NEXT_SNAPSHOT");
        start.Environment.Remove(RpcBuildId.EnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(buildId))
        {
            start.Environment[RpcBuildId.EnvironmentVariable] = buildId;
        }
        if (joinCode is not null)
        {
            start.Environment["ANTRAX_JOIN_CODE"] = joinCode;
        }

        if (dropNextUdpSnapshot)
        {
            start.Environment["ANTRAX_UDP_DROP_NEXT_SNAPSHOT"] = "1";
        }

        var process = Process.Start(start) ?? throw new InvalidOperationException("server process did not start");
        var log = new StringBuilder();
        var ready = await WaitForReadyAsync(process, log);
        if (!ready.Ok)
        {
            var error = await process.StandardError.ReadToEndAsync();
            process.Kill(entireProcessTree: true);
            throw new InvalidOperationException($"server did not print SERVER_READY: {error}");
        }

        return new TestServer(process, port.Value, ready.Fingerprint, identityPath, log);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
                await _process.WaitForExitAsync();
            }
        }
        catch (InvalidOperationException)
        {
        }

        _process.Dispose();
    }

    private static async Task<(bool Ok, string Fingerprint)> WaitForReadyAsync(Process process, StringBuilder log)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var fingerprint = "";
        while (!timeout.IsCancellationRequested)
        {
            var line = await process.StandardOutput.ReadLineAsync(timeout.Token);
            if (line is null)
            {
                return (false, fingerprint);
            }

            log.AppendLine(line);
            if (line.StartsWith("SERVER_FINGERPRINT ", StringComparison.Ordinal))
            {
                fingerprint = line["SERVER_FINGERPRINT ".Length..].Trim();
            }

            if (line.Contains("SERVER_READY", StringComparison.Ordinal))
            {
                _ = DrainAsync(process, log);
                return (true, fingerprint);
            }
        }

        return (false, fingerprint);
    }

    private static async Task DrainAsync(Process process, StringBuilder log)
    {
        try
        {
            while (await process.StandardOutput.ReadLineAsync() is { } line)
            {
                log.AppendLine(line);
            }
        }
        catch (Exception)
        {
        }
    }

    private static int FreePort()
    {
        using var socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)socket.Client.LocalEndPoint!).Port;
    }

    private static string ServerDllPath()
    {
        var configured = Environment.GetEnvironmentVariable("ANTRAX_SERVER_DLL");
        if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured))
        {
            return configured;
        }

        var root = FindRoot();
        var built = Path.Combine(root, "src", "Antrax.Server", "bin", "Debug", "net10.0", "Antrax.Server.dll");
        if (File.Exists(built))
        {
            return built;
        }

        throw new FileNotFoundException("Build the server before the end-to-end tests.", built);
    }

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Antrax.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not find Antrax.slnx from the test output.");
    }
}

internal sealed class ProtocolClient : IAsyncDisposable
{
    private readonly IGameClient _channel;

    private ProtocolClient(IGameClient channel, int playerId)
    {
        _channel = channel;
        PlayerId = playerId;
    }

    public int PlayerId { get; }

    public string? ReconnectToken { get; private init; }

    public SnapshotBuffer Snapshots => _channel.Snapshots;

    public string? Error { get; private init; }

    public static async Task<ProtocolClient> JoinAsync(int port, string fingerprint, string name, string? joinCode = null, string? reconnectToken = null)
    {
        var attempt = await ConnectAndJoinAsync(port, fingerprint, name, joinCode, reconnectToken);
        if (attempt.Client is null)
        {
            throw new InvalidOperationException($"join failed: {attempt.Error}");
        }

        return attempt.Client;
    }

    public static async Task<(string? Error, int PlayerId)> TryJoinAsync(int port, string fingerprint, string name, string? joinCode = null, string? reconnectToken = null)
    {
        var attempt = await ConnectAndJoinAsync(port, fingerprint, name, joinCode, reconnectToken);
        if (attempt.Client is not null)
        {
            await attempt.Client.DisposeAsync();
            return (null, attempt.Client.PlayerId);
        }

        return (attempt.Error, 0);
    }

    public Task<ProtocolMessage> RequestAsync(ProtocolMessage message)
    {
        return RequestCoreAsync(message);
    }

    public async Task SendIntentAsync(ProtocolMessage message)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await _channel.SendIntentAsync(message, timeout.Token);
    }

    public async ValueTask DisposeAsync()
    {
        _channel.Dispose();
        await Task.CompletedTask;
    }

    private async Task<ProtocolMessage> RequestCoreAsync(ProtocolMessage message)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        return await _channel.RequestAsync(message, timeout.Token);
    }

    private static async Task<(ProtocolClient? Client, string? Error)> ConnectAndJoinAsync(int port, string fingerprint, string name, string? joinCode, string? reconnectToken = null)
    {
        var channel = await UdpGameClient.OpenAsync("127.0.0.1", port, fingerprint, CancellationToken.None);
        var result = await channel.JoinAsync(name, joinCode, CancellationToken.None, reconnectToken);
        if (result.ConnectionLost)
        {
            channel.Dispose();
            return (null, "connection lost");
        }

        if (!result.Ok)
        {
            channel.Dispose();
            return (null, result.Error);
        }

        return (new ProtocolClient(channel, result.PlayerId) { ReconnectToken = result.ReconnectToken }, null);
    }
}
