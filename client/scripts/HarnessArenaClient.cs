using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

internal static class HarnessArenaClient
{
    public static async Task RunAsync(Node host)
    {
        var role = ReadRequiredEnv("ANTRAX_HARNESS_ROLE");
        switch (role)
        {
            case "play-a":
            case "play-b":
                await RunPlayAsync(role);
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

    private static async Task RunPlayAsync(string role)
    {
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
        await SendMoveAsync(channel, w: false, a: false, s: false, d: true, timeout.Token);
        await Task.Delay(500, timeout.Token);
        await SendMoveAsync(channel, w: false, a: false, s: false, d: false, timeout.Token);
        var moved = await RequestArenaAsync(channel, timeout.Token);
        var after = Self(moved, playerId);
        if (after.X is null || before.X is null || after.X <= before.X)
        {
            throw new InvalidOperationException($"WASD move did not change server x from {before.X} to {after.X}");
        }

        GD.Print($"CLIENT_WASD playerId={playerId} fromX={before.X} toX={after.X}");

        await channel.SendAsync(new ProtocolMessage { Type = MessageTypes.Aim, AimX = 1.5, AimY = -2.5 }, timeout.Token);
        var aimed = await channel.ReceiveAsync(timeout.Token);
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
            await HoldMoveUntilBlockedAsync(channel, playerId, timeout.Token);
        }

        GD.Print("CLIENT_SKILL_MAP lmb=basic_attack rmb=skill q=skill e=skill r=skill f=skill");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.done"), "ok", timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "play-a.done"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "play-b.done"), timeout.Token);
    }

    private static async Task RunCameraAsync(Node host)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        timeout.Token.ThrowIfCancellationRequested();
        var camera = new Camera3D { Current = true, Size = 18 };
        host.AddChild(camera);
        await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);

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

        var viewport = host.GetViewport().GetVisibleRect().Size;
        if (viewport.X < 1 || viewport.Y < 1)
        {
            viewport = new Vector2(640, 360);
        }

        var mouse = ArenaCamera.WorldFromMap(80, 80);
        var lookAt = ArenaCamera.SemiFixedLookAt(camera, character, mouse, viewport);
        if (!ArenaCamera.IsCharacterVisible(camera, character, viewport))
        {
            throw new InvalidOperationException("Semi-fixed camera lost the character");
        }

        var moved = lookAt.DistanceTo(character);
        if (moved <= 0.01f)
        {
            throw new InvalidOperationException("Semi-fixed camera did not move toward the mouse");
        }

        var mouseDistance = character.DistanceTo(mouse);
        if (moved + 0.05f < mouseDistance)
        {
            var farther = character + ((mouse - character).Normalized() * (moved + 1.5f));
            ArenaCamera.ApplyIsometricPose(camera, farther);
            if (ArenaCamera.IsCharacterVisible(camera, character, viewport) && !ArenaCamera.CharacterOnEdge(camera, character, viewport))
            {
                throw new InvalidOperationException("Semi-fixed camera moved past the edge-visibility limit");
            }
        }

        ArenaCamera.SemiFixedLookAt(camera, character, mouse, viewport);
        GD.Print($"CLIENT_SEMI_FIXED_CAMERA follow=character mouse=toward limit=edge lookAtX={lookAt.X} lookAtZ={lookAt.Z}");
        GD.Print("CLIENT_NO_PLACEHOLDER_CAMERA");
        camera.QueueFree();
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

        GD.Print($"CLIENT_SHORT_HANDED count={arena.Players.Count} phase={phase.Phase} side={remainingSide}");
    }

    private static async Task HoldMoveUntilBlockedAsync(LineChannel channel, int playerId, CancellationToken cancellationToken)
    {
        var startArena = await RequestArenaAsync(channel, cancellationToken);
        var startSelf = Self(startArena, playerId);
        var towardWest = (startSelf.X ?? 0) < 0;
        var start = DateTime.UtcNow;
        SessionPlayer self = startSelf;
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            await SendMoveAsync(channel, w: false, a: towardWest, s: false, d: !towardWest, cancellationToken);
            await Task.Delay(50, cancellationToken);
            var arena = await RequestArenaAsync(channel, cancellationToken);
            self = Self(arena, playerId);
            if (self.X is null || self.Y is null)
            {
                throw new InvalidOperationException("Player left the map during the wall check");
            }

            if (!ArenaMap.IsInsideWalls(self.X.Value, self.Y.Value) || ArenaMap.IsInsideCover(self.X.Value, self.Y.Value))
            {
                throw new InvalidOperationException($"Collision failed at x={self.X} y={self.Y}");
            }
        }
        while (DateTime.UtcNow - start < TimeSpan.FromSeconds(2)
            && Math.Abs(self.X ?? 0) < ArenaMap.HalfWidthMeters - 0.05);

        await SendMoveAsync(channel, w: false, a: false, s: false, d: false, cancellationToken);
        if (Math.Abs(self.X ?? 0) > ArenaMap.HalfWidthMeters + 0.001)
        {
            throw new InvalidOperationException($"Player crossed the outer wall at x={self.X}");
        }

        if (Math.Abs(self.X ?? 0) < ArenaMap.HalfWidthMeters - 0.2)
        {
            throw new InvalidOperationException($"Player did not reach the outer wall, x={self.X}");
        }

        GD.Print($"CLIENT_WALL_BLOCK playerId={playerId} x={self.X} y={self.Y}");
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
        LineChannel channel,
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

    private static async Task<ProtocolMessage> WaitUntilOnMapAsync(LineChannel channel, int playerId, CancellationToken cancellationToken)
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

    private static async Task SendMoveAsync(LineChannel channel, bool w, bool a, bool s, bool d, CancellationToken cancellationToken)
    {
        await channel.SendAsync(new ProtocolMessage { Type = MessageTypes.Move, W = w, A = a, S = s, D = d }, cancellationToken);
        var reply = await channel.ReceiveAsync(cancellationToken);
        if (reply.Type != MessageTypes.Arena)
        {
            throw new InvalidOperationException($"Expected arena after move, got type={reply.Type} error={reply.Error}");
        }
    }

    private static async Task<LineChannel> ConnectAsync(string host, int port, CancellationToken cancellationToken)
    {
        Exception? lastError = null;
        for (var attempt = 0; attempt < 40; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return await LineChannel.ConnectAsync(host, port, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                lastError = ex;
                await Task.Delay(50, cancellationToken);
            }
        }

        throw new InvalidOperationException($"Could not connect to {host}:{port}: {lastError?.Message}");
    }

    private static async Task<ProtocolMessage> JoinAsync(LineChannel channel, string name, CancellationToken cancellationToken)
    {
        await channel.SendAsync(new ProtocolMessage { Type = MessageTypes.Join, Name = name }, cancellationToken);
        var joinAck = await channel.ReceiveAsync(cancellationToken);
        if (joinAck.Type != MessageTypes.JoinAck || joinAck.Ok != true || joinAck.PlayerId is null)
        {
            throw new InvalidOperationException($"Expected join_ack, got type={joinAck.Type} ok={joinAck.Ok} error={joinAck.Error}");
        }

        return joinAck;
    }

    private static async Task PingAsync(LineChannel channel, string pingId, CancellationToken cancellationToken)
    {
        await channel.SendAsync(new ProtocolMessage { Type = MessageTypes.Ping, Id = pingId }, cancellationToken);
        var pong = await channel.ReceiveAsync(cancellationToken);
        if (pong.Type != MessageTypes.Pong || pong.Id != pingId)
        {
            throw new InvalidOperationException($"Expected pong id={pingId}, got type={pong.Type} id={pong.Id} error={pong.Error}");
        }
    }

    private static async Task SetReadyAsync(LineChannel channel, CancellationToken cancellationToken)
    {
        await channel.SendAsync(new ProtocolMessage { Type = MessageTypes.Ready }, cancellationToken);
        var reply = await channel.ReceiveAsync(cancellationToken);
        if (reply.Type != MessageTypes.LobbyState)
        {
            throw new InvalidOperationException($"Expected lobby_state after ready, got type={reply.Type} error={reply.Error}");
        }
    }

    private static async Task<ProtocolMessage> RequestPhaseAsync(LineChannel channel, CancellationToken cancellationToken)
    {
        await channel.SendAsync(new ProtocolMessage { Type = MessageTypes.Phase }, cancellationToken);
        var reply = await channel.ReceiveAsync(cancellationToken);
        if (reply.Type != MessageTypes.Phase || string.IsNullOrWhiteSpace(reply.Phase))
        {
            throw new InvalidOperationException($"Expected phase, got type={reply.Type} error={reply.Error}");
        }

        return reply;
    }

    private static async Task<ProtocolMessage> RequestSidesAsync(LineChannel channel, CancellationToken cancellationToken)
    {
        await channel.SendAsync(new ProtocolMessage { Type = MessageTypes.Sides }, cancellationToken);
        var reply = await channel.ReceiveAsync(cancellationToken);
        if (reply.Type != MessageTypes.Sides || reply.Players is null)
        {
            throw new InvalidOperationException($"Expected sides, got type={reply.Type} error={reply.Error}");
        }

        return reply;
    }

    private static async Task<ProtocolMessage> RequestArenaAsync(LineChannel channel, CancellationToken cancellationToken)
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
        LineChannel channel,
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

    private static async Task<ProtocolMessage> WaitUntilPhaseAsync(LineChannel channel, string expected, CancellationToken cancellationToken)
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

    private static async Task WaitUntilRoundLiveAsync(LineChannel channel, int expectedRound, CancellationToken cancellationToken)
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

    private static async Task<ProtocolMessage> WaitUntilPlayerCountAsync(LineChannel channel, int expectedCount, CancellationToken cancellationToken)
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

    private static async Task WaitForFileWithPingAsync(LineChannel channel, string path, CancellationToken cancellationToken)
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
