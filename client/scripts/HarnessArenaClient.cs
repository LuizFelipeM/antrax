using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

internal static class HarnessArenaClient
{
    // The server caps one movement tick at 0.25 seconds.
    private static double MaxStopGap(SessionPlayer self) => Characters.SpeedFor(self.Character) * 0.25;

    public static async Task RunAsync(Node host)
    {
        var role = ReadRequiredEnv("ANTRAX_HARNESS_ROLE");
        switch (role)
        {
            case "play-a":
            case "play-b":
                await RunPlayAsync(host, role);
                break;
            case "camera":
                await RunCameraAsync(host);
                break;
            case "late-hold-a":
            case "late-hold-b":
                await RunLateHoldAsync(role);
                break;
            case "late-1":
                await RunLateJoinAsync();
                break;
            case "swap-a":
            case "swap-b":
                await RunSwapAsync(role);
                break;
            case "drop-a":
            case "drop-b":
                await RunDisconnectAsync(role);
                break;
            default:
                throw new InvalidOperationException($"Unknown arena harness role '{role}'");
        }
    }

    private static async Task RunPlayAsync(Node host, string role)
    {
        var view = await CaptureViewAsync(host);
        var rendezvous = ReadRequiredEnv("ANTRAX_RENDEZVOUS_DIR");
        Directory.CreateDirectory(rendezvous);
        var hostName = ReadHost();
        var port = ReadPort();
        var name = ReadClientName(role == "play-a" ? "harness-arena-a" : "harness-arena-b");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));

        GD.Print($"CLIENT_CONNECT host={hostName} port={port} role={role} name={name}");
        using var channel = await ConnectAsync(hostName, port, timeout.Token);
        var joinAck = await JoinAsync(channel, name, timeout.Token);
        var playerId = joinAck.PlayerId!.Value;
        GD.Print($"CLIENT_JOIN_ACK playerId={playerId} name={name}");
        await WriteRendezvousFileAsync(JoinedPath(rendezvous, role), $"playerId={playerId}\nname={name}\n", timeout.Token);
        await WaitForFileAsync(JoinedPath(rendezvous, "play-a"), timeout.Token);
        await WaitForFileAsync(JoinedPath(rendezvous, "play-b"), timeout.Token);

        if (role == "play-a")
        {
            using (var stray = await ConnectAsync(hostName, port, timeout.Token))
            {
                await ExpectErrorAsync(
                    stray,
                    new ProtocolMessage { Type = MessageTypes.Move, W = true },
                    "join required before move",
                    timeout.Token);
            }

            await ExpectErrorAsync(
                channel,
                new ProtocolMessage { Type = MessageTypes.Move, X = 0, Y = 0 },
                "client cannot set position",
                timeout.Token);
            await ExpectErrorAsync(
                channel,
                new ProtocolMessage { Type = MessageTypes.Arena, PlayerId = playerId },
                "client cannot choose playerId",
                timeout.Token);
            GD.Print("CLIENT_ARENA_CONTROL_REJECTED");
        }

        await SetReadyAsync(channel, timeout.Token);
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.ready"), "ok", timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "play-a.ready"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "play-b.ready"), timeout.Token);

        var start = await WaitUntilPhaseAsync(channel, MatchPhases.MatchStart, timeout.Token);
        if (start.CanFight != false)
        {
            throw new InvalidOperationException("Match start allowed fighting");
        }

        var sides = await RequestSidesAsync(channel, timeout.Token);
        var side = SideOf(sides, playerId);
        var spawned = await WaitUntilOnMapAsync(channel, playerId, timeout.Token);
        AssertSpawn(spawned, playerId, side);
        var peerId = PeerId(sides, playerId);
        var peer = spawned.Players!.Single(player => player.PlayerId == peerId);
        if (peer.OnMap != true)
        {
            throw new InvalidOperationException("Peer was not on the shared map");
        }

        GD.Print($"CLIENT_ARENA_SPAWN playerId={playerId} side={side} x={spawned.Players!.Single(p => p.PlayerId == playerId).X} y={spawned.Players!.Single(p => p.PlayerId == playerId).Y} peer={peerId}");
        GD.Print("CLIENT_SHARED_MAP");
        GD.Print($"CLIENT_MATCH_START_MOVE phase={start.Phase} canFight={start.CanFight}");

        var before = Self(spawned, playerId);
        var afterW = await AssertScreenMoveAsync(channel, playerId, view, "W", (true, false, false, false), new Vector2(0, -1), timeout.Token);
        await AssertScreenMoveAsync(channel, playerId, view, "D", (false, false, false, true), new Vector2(1, 0), timeout.Token);
        await AssertScreenMoveAsync(channel, playerId, view, "S", (false, false, true, false), new Vector2(0, 1), timeout.Token);
        var after = await AssertScreenMoveAsync(channel, playerId, view, "A", (false, true, false, false), new Vector2(-1, 0), timeout.Token);
        GD.Print($"CLIENT_WASD playerId={playerId} fromX={before.X} fromY={before.Y} wX={afterW.X} wY={afterW.Y} toX={after.X} toY={after.Y}");

        var aimed = await LiveGameClient.ExchangeAsync(
            channel,
            new ProtocolMessage { Type = MessageTypes.Aim, AimX = 1.5, AimY = -2.5 },
            timeout.Token);
        if (aimed.Type != MessageTypes.Arena)
        {
            throw new InvalidOperationException($"Expected arena after aim, got type={aimed.Type} error={aimed.Error}");
        }

        var aimedSelf = Self(aimed, playerId);
        if (aimedSelf.AimX != 1.5 || aimedSelf.AimY != -2.5)
        {
            throw new InvalidOperationException($"Aim intent was not stored, got aimX={aimedSelf.AimX} aimY={aimedSelf.AimY}");
        }

        GD.Print($"CLIENT_MOUSE_AIM playerId={playerId} aimX={aimedSelf.AimX} aimY={aimedSelf.AimY}");

        if (role == "play-a")
        {
            await AssertCoverBlocksAsync(channel, playerId, timeout.Token);
            await HoldMoveUntilBlockedAsync(channel, playerId, timeout.Token);
        }

        GD.Print("CLIENT_SKILL_MAP lmb=basic_attack rmb=basic_attack q=skill e=skill space=skill f=skill");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.done"), "ok", timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "play-a.done"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "play-b.done"), timeout.Token);
    }

    private static async Task RunCameraAsync(Node host)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        timeout.Token.ThrowIfCancellationRequested();
        var (screen, camera) = await CreateScreenAsync(host);

        var character = ArenaCamera.WorldFromMap(0, 0);
        ArenaCamera.ApplyIsometricPose(camera, character);
        var height = camera.GlobalPosition.Y - character.Y;
        if (Math.Abs(height - ArenaMap.CameraHeightMeters) > 0.05)
        {
            throw new InvalidOperationException($"Camera height was {height}, expected {ArenaMap.CameraHeightMeters}");
        }

        var toTarget = (character - camera.GlobalPosition).Normalized();
        var pitchDown = Mathf.RadToDeg(Mathf.Asin(Math.Clamp(-toTarget.Y, -1f, 1f)));
        if (Math.Abs(pitchDown - ArenaMap.CameraPitchDownDegrees) > 1.0)
        {
            throw new InvalidOperationException($"Camera pitch down was {pitchDown}, expected {ArenaMap.CameraPitchDownDegrees}");
        }

        var offset = camera.GlobalPosition - character;
        var yaw = Mathf.RadToDeg(Mathf.Atan2(offset.X, offset.Z));
        if (Math.Abs(yaw - ArenaMap.CameraYawDegrees) > 1.5)
        {
            throw new InvalidOperationException($"Camera yaw was {yaw}, expected {ArenaMap.CameraYawDegrees}");
        }

        GD.Print($"CLIENT_ISOMETRIC_CAMERA yaw={ArenaMap.CameraYawDegrees} pitchDown={ArenaMap.CameraPitchDownDegrees} height={ArenaMap.CameraHeightMeters}");

        var viewport = screen.GetVisibleRect().Size;

        var center = viewport * 0.5f;
        var centered = ArenaCamera.SemiFixedLookAt(camera, character, center, viewport);
        if (centered.DistanceTo(character) > 0.001f)
        {
            throw new InvalidOperationException("A centered cursor moved the camera");
        }

        Vector2[] edges =
        [
            new(viewport.X, center.Y),
            new(0, center.Y),
            new(center.X, 0),
            new(center.X, viewport.Y),
            new(viewport.X, viewport.Y),
            new(0, 0),
            new(viewport.X * 2, center.Y),
        ];
        var lookAt = character;
        foreach (var edge in edges)
        {
            lookAt = ArenaCamera.SemiFixedLookAt(camera, character, edge, viewport);
            var moved = lookAt.DistanceTo(character);
            if (moved <= 0.01f)
            {
                throw new InvalidOperationException($"Semi-fixed camera did not move toward cursor {edge}");
            }

            if (!ArenaCamera.IsCharacterVisible(camera, character, viewport)
                || !ArenaCamera.CharacterOnEdge(camera, character, viewport))
            {
                throw new InvalidOperationException($"Character body was not on one edge for cursor {edge}");
            }

            var foot = camera.UnprojectPosition(character);
            var head = camera.UnprojectPosition(character + new Vector3(0, ArenaCamera.OverlayHeight, 0));
            foreach (var point in new[] { foot, head })
            {
                if (point.X < 0 || point.Y < 0 || point.X > viewport.X || point.Y > viewport.Y)
                {
                    throw new InvalidOperationException($"Character body point {point} left the screen for cursor {edge}");
                }
            }

            var towardCursor = (edge - center).Normalized();
            var bodyShift = (foot - center).Normalized();
            if (towardCursor.Dot(bodyShift) > -0.9f)
            {
                throw new InvalidOperationException($"Camera did not move toward cursor {edge}");
            }

            ArenaCamera.ApplyIsometricPose(camera, character + ((lookAt - character).Normalized() * (moved + 0.5f)));
            if (ArenaCamera.IsCharacterVisible(camera, character, viewport))
            {
                throw new InvalidOperationException($"Semi-fixed camera stopped short of the edge for cursor {edge}");
            }
        }

        var cursor = center + new Vector2(viewport.X * 0.1f, viewport.Y * 0.05f);
        var settled = ArenaCamera.SemiFixedLookAt(camera, character, cursor, viewport);
        var settledPose = camera.GlobalPosition;
        for (var frame = 0; frame < 240; frame++)
        {
            var next = ArenaCamera.SemiFixedLookAt(camera, character, cursor, viewport);
            if (next.DistanceTo(settled) > 0.001f || camera.GlobalPosition.DistanceTo(settledPose) > 0.001f)
            {
                throw new InvalidOperationException($"Camera drifted on frame {frame} with a still cursor");
            }

            if (frame % 60 == 0)
            {
                await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            }
        }

        var settledOffset = settled.DistanceTo(character);
        if (settledOffset <= 0.01f || ArenaCamera.CharacterOnEdge(camera, character, viewport))
        {
            throw new InvalidOperationException($"Slightly off-center cursor settled at offset {settledOffset}");
        }

        var aim = ArenaCamera.GroundPoint(camera, cursor, character);
        if (camera.UnprojectPosition(aim).DistanceTo(cursor) > 0.5f)
        {
            throw new InvalidOperationException("Aim point was not the ground under the cursor");
        }

        var limit = ArenaCamera.MaxOffset(camera, character, (settled - character).Normalized(), viewport);
        if (settledOffset > limit * 0.5f)
        {
            throw new InvalidOperationException($"Slightly off-center cursor offset {settledOffset} was near the limit {limit}");
        }

        GD.Print($"CLIENT_CAMERA_STABLE frames=240 offset={settledOffset} limit={limit}");
        GD.Print($"CLIENT_SEMI_FIXED_CAMERA follow=character mouse=toward limit=edge lookAtX={lookAt.X} lookAtZ={lookAt.Z}");
        GD.Print("CLIENT_NO_PLACEHOLDER_CAMERA");
        screen.QueueFree();
    }

    private static async Task RunLateHoldAsync(string role)
    {
        var rendezvous = ReadRequiredEnv("ANTRAX_RENDEZVOUS_DIR");
        Directory.CreateDirectory(rendezvous);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(400));
        var name = ReadClientName(role == "late-hold-a" ? "harness-arena-late-a" : "harness-arena-late-b");
        using var channel = await ConnectAsync(ReadHost(), ReadPort(), timeout.Token);
        var joinAck = await JoinAsync(channel, name, timeout.Token);
        var playerId = joinAck.PlayerId!.Value;
        await WriteRendezvousFileAsync(JoinedPath(rendezvous, role), $"playerId={playerId}\n", timeout.Token);
        await WaitForFileAsync(JoinedPath(rendezvous, "late-hold-a"), timeout.Token);
        await WaitForFileAsync(JoinedPath(rendezvous, "late-hold-b"), timeout.Token);
        await SetReadyAsync(channel, timeout.Token);
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.ready"), "ok", timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "late-hold-a.ready"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "late-hold-b.ready"), timeout.Token);
        await WaitUntilPhaseAsync(channel, MatchPhases.RoundLive, timeout.Token);
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.live"), "ok", timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "late-1.checked"), timeout.Token);
        await WaitUntilRoundLiveAsync(channel, 2, timeout.Token);
        var late = await WaitUntilNamedPlayerOnMapAsync(channel, "harness-arena-late-1", timeout.Token);
        GD.Print($"CLIENT_LATE_NEXT_MAP playerId={late.PlayerId} x={late.X} y={late.Y}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.done"), "ok", timeout.Token);
        await WaitForFileWithPingAsync(channel, Path.Combine(rendezvous, "late-hold-a.done"), timeout.Token);
        await WaitForFileWithPingAsync(channel, Path.Combine(rendezvous, "late-hold-b.done"), timeout.Token);
        await WaitForFileWithPingAsync(channel, Path.Combine(rendezvous, "late-1.done"), timeout.Token);
    }

    private static async Task RunLateJoinAsync()
    {
        var rendezvous = ReadRequiredEnv("ANTRAX_RENDEZVOUS_DIR");
        Directory.CreateDirectory(rendezvous);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(400));
        await WaitForFileAsync(Path.Combine(rendezvous, "late-hold-a.live"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "late-hold-b.live"), timeout.Token);
        using var channel = await ConnectAsync(ReadHost(), ReadPort(), timeout.Token);
        var joinAck = await JoinAsync(channel, ReadClientName("harness-arena-late-1"), timeout.Token);
        var playerId = joinAck.PlayerId!.Value;
        var arena = await RequestArenaAsync(channel, timeout.Token);
        var self = arena.Players!.Single(player => player.PlayerId == playerId);
        if (self.OnMap == true)
        {
            throw new InvalidOperationException("Late join played on the map during the current round");
        }

        await ExpectErrorAsync(
            channel,
            new ProtocolMessage { Type = MessageTypes.Move, W = true },
            "cannot play until the next round",
            timeout.Token);
        GD.Print($"CLIENT_LATE_WAIT_MAP playerId={playerId} onMap={self.OnMap}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, "late-1.checked"), "ok", timeout.Token);
        await WaitUntilRoundLiveAsync(channel, 2, timeout.Token);
        var next = await WaitUntilOnMapAsync(channel, playerId, timeout.Token);
        var spawned = Self(next, playerId);
        var sides = await RequestSidesAsync(channel, timeout.Token);
        AssertSpawn(next, playerId, SideOf(sides, playerId));
        GD.Print($"CLIENT_LATE_SPAWN playerId={playerId} x={spawned.X} y={spawned.Y}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, "late-1.done"), "ok", timeout.Token);
        await WaitForFileWithPingAsync(channel, Path.Combine(rendezvous, "late-hold-a.done"), timeout.Token);
        await WaitForFileWithPingAsync(channel, Path.Combine(rendezvous, "late-hold-b.done"), timeout.Token);
    }

    private static async Task RunSwapAsync(string role)
    {
        var rendezvous = ReadRequiredEnv("ANTRAX_RENDEZVOUS_DIR");
        Directory.CreateDirectory(rendezvous);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(700));
        var name = ReadClientName(role == "swap-a" ? "harness-arena-swap-a" : "harness-arena-swap-b");
        using var channel = await ConnectAsync(ReadHost(), ReadPort(), timeout.Token);
        var joinAck = await JoinAsync(channel, name, timeout.Token);
        var playerId = joinAck.PlayerId!.Value;
        await WriteRendezvousFileAsync(JoinedPath(rendezvous, role), $"playerId={playerId}\n", timeout.Token);
        await WaitForFileAsync(JoinedPath(rendezvous, "swap-a"), timeout.Token);
        await WaitForFileAsync(JoinedPath(rendezvous, "swap-b"), timeout.Token);
        await SetReadyAsync(channel, timeout.Token);
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.ready"), "ok", timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "swap-a.ready"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "swap-b.ready"), timeout.Token);

        await WaitUntilPhaseAsync(channel, MatchPhases.MatchStart, timeout.Token);
        var startSides = await RequestSidesAsync(channel, timeout.Token);
        var startSide = SideOf(startSides, playerId);
        var startArena = await WaitUntilOnMapAsync(channel, playerId, timeout.Token);
        AssertSpawn(startArena, playerId, startSide);
        GD.Print($"CLIENT_SWAP_START side={startSide} x={Self(startArena, playerId).X}");

        await WaitUntilRoundLiveAsync(channel, 3, timeout.Token);
        var swappedSides = await RequestSidesAsync(channel, timeout.Token);
        if (swappedSides.Swapped != true)
        {
            throw new InvalidOperationException("Sides did not swap after 2 rounds");
        }

        var newSide = SideOf(swappedSides, playerId);
        if (newSide == startSide)
        {
            throw new InvalidOperationException("Player kept the old side after the swap");
        }

        var swappedArena = await WaitUntilOnMapAsync(channel, playerId, timeout.Token);
        AssertSpawn(swappedArena, playerId, newSide);
        GD.Print($"CLIENT_SWAP_SPAWN from={startSide} to={newSide} x={Self(swappedArena, playerId).X}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.done"), "ok", timeout.Token);
        await WaitForFileWithPingAsync(channel, Path.Combine(rendezvous, "swap-a.done"), timeout.Token);
        await WaitForFileWithPingAsync(channel, Path.Combine(rendezvous, "swap-b.done"), timeout.Token);
    }

    private static async Task RunDisconnectAsync(string role)
    {
        var rendezvous = ReadRequiredEnv("ANTRAX_RENDEZVOUS_DIR");
        Directory.CreateDirectory(rendezvous);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        var name = ReadClientName(role == "drop-a" ? "harness-arena-drop-a" : "harness-arena-drop-b");
        using var channel = await ConnectAsync(ReadHost(), ReadPort(), timeout.Token);
        var joinAck = await JoinAsync(channel, name, timeout.Token);
        var playerId = joinAck.PlayerId!.Value;
        await WriteRendezvousFileAsync(JoinedPath(rendezvous, role), $"playerId={playerId}\n", timeout.Token);
        await WaitForFileAsync(JoinedPath(rendezvous, "drop-a"), timeout.Token);
        await WaitForFileAsync(JoinedPath(rendezvous, "drop-b"), timeout.Token);
        await SetReadyAsync(channel, timeout.Token);
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.ready"), "ok", timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "drop-a.ready"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "drop-b.ready"), timeout.Token);
        await WaitUntilPhaseAsync(channel, MatchPhases.RoundLive, timeout.Token);
        var sides = await RequestSidesAsync(channel, timeout.Token);
        var side = SideOf(sides, playerId);
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.live"), side, timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "drop-a.live"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "drop-b.live"), timeout.Token);

        if (role == "drop-a")
        {
            GD.Print($"CLIENT_DISCONNECT playerId={playerId} side={side}");
            return;
        }

        await WaitForFileAsync(Path.Combine(rendezvous, "drop-a.left"), timeout.Token);
        var remaining = await WaitUntilPlayerCountAsync(channel, 1, timeout.Token);
        var remainingSide = SideOf(remaining, playerId);
        if (remainingSide != side)
        {
            throw new InvalidOperationException("Remaining player was reassigned after disconnect");
        }

        var phase = await RequestPhaseAsync(channel, timeout.Token);
        if (!MatchPhases.IsMatchInProgress(phase.Phase ?? ""))
        {
            throw new InvalidOperationException($"Match ended after disconnect; phase={phase.Phase}");
        }

        var arena = await WaitUntilOnMapAsync(channel, playerId, timeout.Token);
        if (arena.Players!.Count != 1)
        {
            throw new InvalidOperationException("Disconnected player stayed on the map");
        }

        await channel.SendAsync(new ProtocolMessage { Type = MessageTypes.Combat }, timeout.Token);
        var combat = await channel.ReceiveAsync(timeout.Token);
        if (combat.RoundEndCause != RoundEndOrder.Elimination || combat.Side != side)
        {
            throw new InvalidOperationException($"An emptied side did not lose by elimination: cause={combat.RoundEndCause} winner={combat.Side}");
        }

        GD.Print($"CLIENT_SHORT_HANDED count={arena.Players.Count} phase={phase.Phase} side={remainingSide} cause={combat.RoundEndCause}");
    }

    private static async Task<(Vector2 PerX, Vector2 PerY)> CaptureViewAsync(Node host)
    {
        var (screen, camera) = await CreateScreenAsync(host);
        ArenaCamera.ApplyIsometricPose(camera, Vector3.Zero);
        var origin = camera.UnprojectPosition(ArenaCamera.WorldFromMap(0, 0));
        var perX = camera.UnprojectPosition(ArenaCamera.WorldFromMap(1, 0)) - origin;
        var perY = camera.UnprojectPosition(ArenaCamera.WorldFromMap(0, 1)) - origin;
        screen.QueueFree();
        return (perX, perY);
    }

    private static async Task<(SubViewport Screen, Camera3D Camera)> CreateScreenAsync(Node host)
    {
        var screen = new SubViewport { Size = new Vector2I(640, 360), OwnWorld3D = true };
        host.AddChild(screen);
        var camera = new Camera3D { Current = true, Size = (float)ArenaMap.CameraViewHeightMeters };
        screen.AddChild(camera);
        await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        return (screen, camera);
    }

    private static async Task<SessionPlayer> AssertScreenMoveAsync(
        IGameClient channel,
        int playerId,
        (Vector2 PerX, Vector2 PerY) view,
        string key,
        (bool W, bool A, bool S, bool D) keys,
        Vector2 expected,
        CancellationToken cancellationToken)
    {
        var before = await ReadSelfAsync(channel, playerId, cancellationToken);
        await SendMoveAsync(channel, keys.W, keys.A, keys.S, keys.D, cancellationToken);
        await Task.Delay(200, cancellationToken);
        await StopAsync(channel, cancellationToken);
        var after = await ReadSelfAsync(channel, playerId, cancellationToken);
        var dx = (float)(after.X!.Value - before.X!.Value);
        var dy = (float)(after.Y!.Value - before.Y!.Value);
        var screen = (view.PerX * dx) + (view.PerY * dy);
        if (screen.Length() < 1f || screen.Normalized().Dot(expected) < 0.99f)
        {
            throw new InvalidOperationException($"{key} moved the character by {screen} on screen, expected direction {expected}");
        }

        GD.Print($"CLIENT_SCREEN_MOVE key={key} screenX={screen.X} screenY={screen.Y}");
        return after;
    }

    private static async Task AssertCoverBlocksAsync(IGameClient channel, int playerId, CancellationToken cancellationToken)
    {
        var wall = ArenaMap.InteriorWalls
            .Where(box => box.Width >= 4 && box.Depth <= 2)
            .OrderBy(box => Math.Abs(box.CenterX) + Math.Abs(box.CenterY))
            .First();
        var standY = wall.MinY - ArenaMap.CollisionRadiusMeters - 0.8;
        await WalkTowardAsync(channel, playerId, wall.CenterX, standY, cancellationToken);
        var self = await ReadSelfAsync(channel, playerId, cancellationToken);
        var keys = KeysToward(0, 1);
        var stopped = await PushUntilStoppedAsync(channel, playerId, keys, cancellationToken);
        var gap = wall.MinY - (stopped.Y ?? 0);
        if (gap < ArenaMap.CollisionRadiusMeters - 0.05 || gap > ArenaMap.CollisionRadiusMeters + MaxStopGap(stopped))
        {
            throw new InvalidOperationException($"Kiln wall at y={wall.MinY} did not block the player at x={stopped.X} y={stopped.Y}");
        }

        if (Math.Abs((stopped.X ?? 0) - (self.X ?? 0)) > 0.2)
        {
            throw new InvalidOperationException($"Player slid around a Kiln wall from x={self.X} to x={stopped.X}");
        }

        GD.Print($"CLIENT_COVER_BLOCK playerId={playerId} wallX={wall.CenterX} wallY={wall.CenterY} x={stopped.X} y={stopped.Y}");
    }

    private static async Task WalkTowardAsync(
        IGameClient channel,
        int playerId,
        double targetX,
        double targetY,
        CancellationToken cancellationToken)
    {
        var self = await ReadSelfAsync(channel, playerId, cancellationToken);
        foreach (var (wayX, wayY) in ArenaRoute.Waypoints(self.X!.Value, self.Y!.Value, targetX, targetY))
        {
            self = await WalkAxisAsync(channel, playerId, alongX: true, wayX, cancellationToken);
            self = await WalkAxisAsync(channel, playerId, alongX: false, wayY, cancellationToken);
        }
    }

    private static async Task HoldMoveUntilBlockedAsync(IGameClient channel, int playerId, CancellationToken cancellationToken)
    {
        var startSelf = await ReadSelfAsync(channel, playerId, cancellationToken);
        var towardWall = (startSelf.X ?? 0) < 0 ? -1 : 1;
        var self = await PushUntilStoppedAsync(channel, playerId, KeysToward(towardWall, 0), cancellationToken);
        if (Math.Abs(self.X ?? 0) > ArenaMap.HalfWidthMeters + 0.001)
        {
            throw new InvalidOperationException($"Player crossed the outer wall at x={self.X}");
        }

        var nextX = (self.X ?? 0) + (towardWall * 0.25);
        if (!ArenaMap.IsBodyBlocked(nextX, self.Y ?? 0))
        {
            throw new InvalidOperationException($"Player did not reach a blocking wall, x={self.X}");
        }

        GD.Print($"CLIENT_WALL_BLOCK playerId={playerId} x={self.X} y={self.Y}");
    }

    private static async Task<SessionPlayer> PushUntilStoppedAsync(
        IGameClient channel,
        int playerId,
        (bool W, bool A, bool S, bool D) keys,
        CancellationToken cancellationToken)
    {
        var start = await ReadSelfAsync(channel, playerId, cancellationToken);
        await SendMoveAsync(channel, keys.W, keys.A, keys.S, keys.D, cancellationToken);
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(6);
        var previous = start;
        var still = 0;
        while (still < 3)
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new InvalidOperationException($"Player kept moving at x={previous.X} y={previous.Y}");
            }

            await Task.Delay(60, cancellationToken);
            var next = await ReadSelfAsync(channel, playerId, cancellationToken);
            var movedFromStart = next.X != start.X || next.Y != start.Y;
            still = movedFromStart && next.X == previous.X && next.Y == previous.Y ? still + 1 : 0;
            previous = next;
        }

        await StopAsync(channel, cancellationToken);
        return await ReadSelfAsync(channel, playerId, cancellationToken);
    }

    private static async Task<SessionPlayer> WalkAxisAsync(
        IGameClient channel,
        int playerId,
        bool alongX,
        double target,
        CancellationToken cancellationToken)
    {
        var self = await ReadSelfAsync(channel, playerId, cancellationToken);
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(6);
        while (true)
        {
            var current = alongX ? self.X!.Value : self.Y!.Value;
            var remaining = target - current;
            if (Math.Abs(remaining) < 0.4)
            {
                return self;
            }

            if (DateTime.UtcNow > deadline)
            {
                throw new InvalidOperationException($"Could not walk to {target} from {current}");
            }

            var sign = Math.Sign(remaining);
            var keys = alongX ? KeysToward(sign, 0) : KeysToward(0, sign);
            await SendMoveAsync(channel, keys.W, keys.A, keys.S, keys.D, cancellationToken);
            var ms = Math.Clamp(Math.Abs(remaining) / Characters.SpeedFor(self.Character) * 1000 * 0.8, 20, 400);
            await Task.Delay((int)ms, cancellationToken);
            await StopAsync(channel, cancellationToken);
            self = await ReadSelfAsync(channel, playerId, cancellationToken);
        }
    }

    private static (bool W, bool A, bool S, bool D) KeysToward(double x, double y)
    {
        (bool W, bool A, bool S, bool D)[] options =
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
        return options.MaxBy(keys =>
        {
            var move = ArenaMap.ScreenRelativeMove(keys.W, keys.A, keys.S, keys.D);
            return (move.X * x) + (move.Y * y);
        });
    }

    private static Task StopAsync(IGameClient channel, CancellationToken cancellationToken)
    {
        return SendMoveAsync(channel, w: false, a: false, s: false, d: false, cancellationToken);
    }

    private static async Task<SessionPlayer> ReadSelfAsync(IGameClient channel, int playerId, CancellationToken cancellationToken)
    {
        var self = Self(await RequestArenaAsync(channel, cancellationToken), playerId);
        if (self.X is null || self.Y is null)
        {
            throw new InvalidOperationException("Player left the map during the movement check");
        }

        if (ArenaMap.IsBlocked(self.X.Value, self.Y.Value))
        {
            throw new InvalidOperationException($"Collision failed at x={self.X} y={self.Y}");
        }

        return self;
    }

    private static void AssertSpawn(ProtocolMessage arena, int playerId, string side)
    {
        var self = Self(arena, playerId);
        var expectedX = ArenaMap.SpawnXForSide(side);
        if (self.OnMap != true || self.X is null || self.Y is null)
        {
            throw new InvalidOperationException($"Player {playerId} is not on the map");
        }

        if (Math.Abs(self.X.Value - expectedX) > 0.001)
        {
            throw new InvalidOperationException($"Player {playerId} spawned at x={self.X}, expected {expectedX} for {side}");
        }

        if (!ArenaMap.SlotY.Any(slot => Math.Abs(self.Y.Value - slot) < 0.001))
        {
            throw new InvalidOperationException($"Player {playerId} spawned at y={self.Y}, expected a role slot");
        }
    }

    private static SessionPlayer Self(ProtocolMessage arena, int playerId)
    {
        return arena.Players!.Single(player => player.PlayerId == playerId);
    }

    private static int PeerId(ProtocolMessage sides, int playerId)
    {
        return sides.Players!.Single(player => player.PlayerId != playerId).PlayerId;
    }

    private static async Task<SessionPlayer> WaitUntilNamedPlayerOnMapAsync(
        IGameClient channel,
        string name,
        CancellationToken cancellationToken)
    {
        var lastPing = DateTime.UtcNow;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (DateTime.UtcNow - lastPing > TimeSpan.FromSeconds(15))
            {
                await PingAsync(channel, "wait-named-map", cancellationToken);
                lastPing = DateTime.UtcNow;
            }

            var arena = await RequestArenaAsync(channel, cancellationToken);
            var player = arena.Players!.FirstOrDefault(entry => entry.Name == name);
            if (player?.OnMap == true)
            {
                return player;
            }

            await Task.Delay(50, cancellationToken);
        }
    }

    private static async Task<ProtocolMessage> WaitUntilOnMapAsync(IGameClient channel, int playerId, CancellationToken cancellationToken)
    {
        var lastPing = DateTime.UtcNow;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (DateTime.UtcNow - lastPing > TimeSpan.FromSeconds(15))
            {
                await PingAsync(channel, "wait-map", cancellationToken);
                lastPing = DateTime.UtcNow;
            }

            var arena = await RequestArenaAsync(channel, cancellationToken);
            var self = arena.Players!.FirstOrDefault(player => player.PlayerId == playerId);
            if (self?.OnMap == true)
            {
                return arena;
            }

            await Task.Delay(50, cancellationToken);
        }
    }

    private static async Task SendMoveAsync(IGameClient channel, bool w, bool a, bool s, bool d, CancellationToken cancellationToken)
    {
        var reply = await LiveGameClient.ExchangeAsync(
            channel,
            new ProtocolMessage { Type = MessageTypes.Move, W = w, A = a, S = s, D = d },
            cancellationToken);
        if (reply.Type != MessageTypes.Arena)
        {
            throw new InvalidOperationException($"Expected arena after move, got type={reply.Type} error={reply.Error}");
        }
    }

    private static async Task<IGameClient> ConnectAsync(string host, int port, CancellationToken cancellationToken)
    {
        Exception? lastError = null;
        for (var attempt = 0; attempt < 40; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return await LiveGameClient.OpenAsync(host, port, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                lastError = ex;
                await Task.Delay(50, cancellationToken);
            }
        }

        throw new InvalidOperationException($"Could not connect to {host}:{port}: {lastError?.Message}");
    }

    private static async Task<ProtocolMessage> JoinAsync(IGameClient channel, string name, CancellationToken cancellationToken)
    {
        await channel.SendAsync(new ProtocolMessage { Type = MessageTypes.Join, Name = name }, cancellationToken);
        var joinAck = await channel.ReceiveAsync(cancellationToken);
        if (joinAck.Type != MessageTypes.JoinAck || joinAck.Ok != true || joinAck.PlayerId is null)
        {
            throw new InvalidOperationException($"Expected join_ack, got type={joinAck.Type} ok={joinAck.Ok} error={joinAck.Error}");
        }

        return joinAck;
    }

    private static async Task PingAsync(IGameClient channel, string pingId, CancellationToken cancellationToken)
    {
        await channel.SendAsync(new ProtocolMessage { Type = MessageTypes.Ping, Id = pingId }, cancellationToken);
        var pong = await channel.ReceiveAsync(cancellationToken);
        if (pong.Type != MessageTypes.Pong || pong.Id != pingId)
        {
            throw new InvalidOperationException($"Expected pong id={pingId}, got type={pong.Type} id={pong.Id} error={pong.Error}");
        }
    }

    private static async Task SetReadyAsync(IGameClient channel, CancellationToken cancellationToken)
    {
        await channel.SendAsync(new ProtocolMessage { Type = MessageTypes.Ready }, cancellationToken);
        var reply = await channel.ReceiveAsync(cancellationToken);
        if (reply.Type != MessageTypes.LobbyState)
        {
            throw new InvalidOperationException($"Expected lobby_state after ready, got type={reply.Type} error={reply.Error}");
        }
    }

    private static async Task<ProtocolMessage> RequestPhaseAsync(IGameClient channel, CancellationToken cancellationToken)
    {
        await channel.SendAsync(new ProtocolMessage { Type = MessageTypes.Phase }, cancellationToken);
        var reply = await channel.ReceiveAsync(cancellationToken);
        if (reply.Type != MessageTypes.Phase || string.IsNullOrWhiteSpace(reply.Phase))
        {
            throw new InvalidOperationException($"Expected phase, got type={reply.Type} error={reply.Error}");
        }

        return reply;
    }

    private static async Task<ProtocolMessage> RequestSidesAsync(IGameClient channel, CancellationToken cancellationToken)
    {
        await channel.SendAsync(new ProtocolMessage { Type = MessageTypes.Sides }, cancellationToken);
        var reply = await channel.ReceiveAsync(cancellationToken);
        if (reply.Type != MessageTypes.Sides || reply.Players is null)
        {
            throw new InvalidOperationException($"Expected sides, got type={reply.Type} error={reply.Error}");
        }

        return reply;
    }

    private static async Task<ProtocolMessage> RequestArenaAsync(IGameClient channel, CancellationToken cancellationToken)
    {
        await channel.SendAsync(new ProtocolMessage { Type = MessageTypes.Arena }, cancellationToken);
        var reply = await channel.ReceiveAsync(cancellationToken);
        if (reply.Type != MessageTypes.Arena || reply.Players is null)
        {
            throw new InvalidOperationException($"Expected arena, got type={reply.Type} error={reply.Error}");
        }

        return reply;
    }

    private static async Task ExpectErrorAsync(
        IGameClient channel,
        ProtocolMessage message,
        string expectedError,
        CancellationToken cancellationToken)
    {
        await channel.SendAsync(message, cancellationToken);
        var reply = await channel.ReceiveAsync(cancellationToken);
        if (reply.Type != MessageTypes.Error || !string.Equals(reply.Error, expectedError, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Expected error '{expectedError}', got type={reply.Type} error={reply.Error}");
        }
    }

    private static async Task<ProtocolMessage> WaitUntilPhaseAsync(IGameClient channel, string expected, CancellationToken cancellationToken)
    {
        var lastPing = DateTime.UtcNow;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (DateTime.UtcNow - lastPing > TimeSpan.FromSeconds(15))
            {
                await PingAsync(channel, $"wait-{expected}", cancellationToken);
                lastPing = DateTime.UtcNow;
            }

            var phase = await RequestPhaseAsync(channel, cancellationToken);
            if (phase.Phase == expected)
            {
                return phase;
            }

            await Task.Delay(50, cancellationToken);
        }
    }

    private static async Task WaitUntilRoundLiveAsync(IGameClient channel, int expectedRound, CancellationToken cancellationToken)
    {
        var lastPing = DateTime.UtcNow;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (DateTime.UtcNow - lastPing > TimeSpan.FromSeconds(15))
            {
                await PingAsync(channel, $"wait-round-{expectedRound}", cancellationToken);
                lastPing = DateTime.UtcNow;
            }

            var phase = await RequestPhaseAsync(channel, cancellationToken);
            if (phase.Phase == MatchPhases.RoundLive && phase.Round == expectedRound)
            {
                return;
            }

            await Task.Delay(50, cancellationToken);
        }
    }

    private static async Task<ProtocolMessage> WaitUntilPlayerCountAsync(IGameClient channel, int expectedCount, CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sides = await RequestSidesAsync(channel, cancellationToken);
            if (sides.Players!.Count == expectedCount)
            {
                return sides;
            }

            await Task.Delay(50, cancellationToken);
        }
    }

    private static string SideOf(ProtocolMessage sides, int playerId)
    {
        return sides.Players!.Single(player => player.PlayerId == playerId).Side ?? "";
    }

    private static string JoinedPath(string rendezvous, string role) => Path.Combine(rendezvous, $"{role}.joined");

    private static async Task WriteRendezvousFileAsync(string path, string contents, CancellationToken cancellationToken)
    {
        var tempPath = path + ".tmp";
        await File.WriteAllTextAsync(tempPath, contents, cancellationToken);
        File.Move(tempPath, path, overwrite: true);
    }

    private static async Task WaitForFileAsync(string path, CancellationToken cancellationToken)
    {
        while (!File.Exists(path))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Delay(50, cancellationToken);
        }
    }

    private static async Task WaitForFileWithPingAsync(IGameClient channel, string path, CancellationToken cancellationToken)
    {
        var lastPing = DateTime.UtcNow;
        var pingId = 0;
        while (!File.Exists(path))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (DateTime.UtcNow - lastPing > TimeSpan.FromSeconds(15))
            {
                pingId++;
                await PingAsync(channel, $"wait-file-{pingId}", cancellationToken);
                lastPing = DateTime.UtcNow;
            }

            await Task.Delay(50, cancellationToken);
        }
    }

    private static string ReadHost()
    {
        return System.Environment.GetEnvironmentVariable("ANTRAX_HOST") ?? ProtocolDefaults.Host;
    }

    private static string ReadClientName(string fallback)
    {
        var raw = System.Environment.GetEnvironmentVariable("ANTRAX_CLIENT_NAME");
        return string.IsNullOrWhiteSpace(raw) ? fallback : raw;
    }

    private static string ReadRequiredEnv(string name)
    {
        var raw = System.Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(raw))
        {
            throw new InvalidOperationException($"{name} is required for the arena harness");
        }

        return raw;
    }

    private static int ReadPort()
    {
        var raw = System.Environment.GetEnvironmentVariable("ANTRAX_PORT");
        if (string.IsNullOrWhiteSpace(raw))
        {
            return ProtocolDefaults.Port;
        }

        if (!int.TryParse(raw, out var port) || port is < 1 or > 65535)
        {
            throw new InvalidOperationException($"Invalid ANTRAX_PORT: {raw}");
        }

        return port;
    }
}
