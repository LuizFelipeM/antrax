using System.Globalization;
using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

internal static class HarnessLobbyClient
{
    public static async Task RunAsync()
    {
        var role = ReadRequiredEnv("ANTRAX_HARNESS_ROLE");
        switch (role)
        {
            case "start-a":
            case "start-b":
                await RunEvenStartAsync(role);
                break;
            case "odd-1":
            case "odd-2":
            case "odd-3":
                await RunOddStayAsync(role, playerCount: 3);
                break;
            case "odd5-1":
            case "odd5-2":
            case "odd5-3":
            case "odd5-4":
            case "odd5-5":
                await RunOddStayAsync(role, playerCount: 5);
                break;
            case "quad-1":
            case "quad-2":
            case "quad-3":
            case "quad-4":
                await RunGroupStartAsync(role, playerCount: 4);
                break;
            case "hex-1":
            case "hex-2":
            case "hex-3":
            case "hex-4":
            case "hex-5":
            case "hex-6":
                await RunGroupStartAsync(role, playerCount: 6);
                break;
            case "cap-7":
                await RunSeventhJoinAsync();
                break;
            case "cap-1":
            case "cap-2":
            case "cap-3":
            case "cap-4":
            case "cap-5":
            case "cap-6":
                await RunFullLobbyHoldAsync(role);
                break;
            case "drop-a":
            case "drop-b":
                await RunDisconnectAsync(role);
                break;
            case "hold-a":
            case "hold-b":
                await RunLateHoldAsync(role);
                break;
            case "late-1":
            case "late-2":
            case "late-3":
            case "late-4":
                await RunLateJoinAsync(role);
                break;
            case "late-7":
                await RunLateSeventhJoinAsync();
                break;
            case "dropstart-a":
            case "dropstart-b":
                await RunStartedDisconnectAsync(role);
                break;
            default:
                throw new InvalidOperationException($"Unknown lobby harness role '{role}'");
        }
    }

    private static async Task RunEvenStartAsync(string role)
    {
        var rendezvous = ReadRequiredEnv("ANTRAX_RENDEZVOUS_DIR");
        Directory.CreateDirectory(rendezvous);
        var host = ReadHost();
        var port = ReadPort();
        var name = ReadClientName(role == "start-a" ? "harness-lobby-a" : "harness-lobby-b");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));

        GD.Print($"CLIENT_CONNECT host={host} port={port} role={role} name={name}");
        using var channel = await ConnectAsync(host, port, timeout.Token);
        var joinAck = await JoinAsync(channel, name, timeout.Token);
        var playerId = joinAck.PlayerId!.Value;
        GD.Print($"CLIENT_JOIN_ACK playerId={playerId} name={name}");
        await WriteRendezvousFileAsync(JoinedPath(rendezvous, role), $"playerId={playerId}\nname={name}\n", timeout.Token);
        await WaitForFileAsync(JoinedPath(rendezvous, "start-a"), timeout.Token);
        await WaitForFileAsync(JoinedPath(rendezvous, "start-b"), timeout.Token);

        var before = await RequestLobbyAsync(channel, timeout.Token);
        AssertLobbyCount(before, 2);
        AssertPhase(before, LobbyPhases.Lobby);
        AssertUnassigned(before);
        AssertNoBots(before, expectedHumans: 2);
        GD.Print($"CLIENT_LOBBY_STATE phase={before.Phase} count={before.Players!.Count} assigned=false");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.seen"), "ok", timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "start-a.seen"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "start-b.seen"), timeout.Token);

        if (role == "start-a")
        {
            await ExpectErrorAsync(
                channel,
                new ProtocolMessage { Type = MessageTypes.Ready, Side = LobbySides.Conquer },
                "client cannot choose side",
                timeout.Token);
            GD.Print("CLIENT_SIDE_REJECTED role=start-a");

            var afterReady = await SetReadyAsync(channel, ready: true, timeout.Token);
            AssertPhase(afterReady, LobbyPhases.Lobby);
            AssertUnassigned(afterReady);
            AssertReady(afterReady, playerId, expected: true);
            GD.Print($"CLIENT_READY playerId={playerId}");
            await WriteRendezvousFileAsync(Path.Combine(rendezvous, "start-a.ready"), "ok", timeout.Token);

            await WaitForFileAsync(Path.Combine(rendezvous, "start-b.saw-ready"), timeout.Token);
            var afterClear = await SetReadyAsync(channel, ready: false, timeout.Token);
            AssertPhase(afterClear, LobbyPhases.Lobby);
            AssertUnassigned(afterClear);
            AssertReady(afterClear, playerId, expected: false);
            GD.Print($"CLIENT_UNREADY playerId={playerId}");
            await WriteRendezvousFileAsync(Path.Combine(rendezvous, "start-a.cleared"), "ok", timeout.Token);

            await WaitForFileAsync(Path.Combine(rendezvous, "start-b.saw-clear"), timeout.Token);
            var readyAgain = await SetReadyAsync(channel, ready: true, timeout.Token);
            AssertPhase(readyAgain, LobbyPhases.Lobby);
            GD.Print($"CLIENT_READY_AGAIN playerId={playerId}");
            await WriteRendezvousFileAsync(Path.Combine(rendezvous, "start-a.ready-again"), "ok", timeout.Token);

            await WaitForFileAsync(Path.Combine(rendezvous, "start-b.ready"), timeout.Token);
            var started = await WaitUntilStartedAsync(channel, expectedCount: 2, timeout.Token);
            AssertEvenAssignment(started, expectedCount: 2);
            GD.Print($"CLIENT_MATCH_START count={started.Players!.Count} playerId={playerId} side={SideOf(started, playerId)}");
            await WriteRendezvousFileAsync(
                Path.Combine(rendezvous, "start-a.started"),
                FormatAssignment(started),
                timeout.Token);
            return;
        }

        await WaitForFileAsync(Path.Combine(rendezvous, "start-a.ready"), timeout.Token);
        var sawReady = await RequestLobbyAsync(channel, timeout.Token);
        AssertPhase(sawReady, LobbyPhases.Lobby);
        AssertUnassigned(sawReady);
        var peerId = ReadJoinedFile(JoinedPath(rendezvous, "start-a")).PlayerId;
        AssertReady(sawReady, peerId, expected: true);
        AssertReady(sawReady, playerId, expected: false);
        GD.Print("CLIENT_SAW_PEER_READY role=start-b");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, "start-b.saw-ready"), "ok", timeout.Token);

        await WaitForFileAsync(Path.Combine(rendezvous, "start-a.cleared"), timeout.Token);
        var sawClear = await RequestLobbyAsync(channel, timeout.Token);
        AssertPhase(sawClear, LobbyPhases.Lobby);
        AssertUnassigned(sawClear);
        AssertReady(sawClear, peerId, expected: false);
        GD.Print("CLIENT_SAW_PEER_CLEAR role=start-b");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, "start-b.saw-clear"), "ok", timeout.Token);

        await WaitForFileAsync(Path.Combine(rendezvous, "start-a.ready-again"), timeout.Token);
        var selfReady = await SetReadyAsync(channel, ready: true, timeout.Token);
        GD.Print($"CLIENT_READY playerId={playerId} phase={selfReady.Phase}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, "start-b.ready"), "ok", timeout.Token);

        var startedB = await WaitUntilStartedAsync(channel, expectedCount: 2, timeout.Token);
        AssertEvenAssignment(startedB, expectedCount: 2);
        GD.Print($"CLIENT_MATCH_START count={startedB.Players!.Count} playerId={playerId} side={SideOf(startedB, playerId)}");
        await WriteRendezvousFileAsync(
            Path.Combine(rendezvous, "start-b.started"),
            FormatAssignment(startedB),
            timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "start-a.started"), timeout.Token);
    }

    private static async Task RunOddStayAsync(string role, int playerCount)
    {
        var rendezvous = ReadRequiredEnv("ANTRAX_RENDEZVOUS_DIR");
        Directory.CreateDirectory(rendezvous);
        var host = ReadHost();
        var port = ReadPort();
        var prefix = playerCount == 5 ? "odd5" : "odd";
        var slot = role[(prefix.Length + 1)..];
        var name = ReadClientName($"harness-lobby-{prefix}-{slot}");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));

        GD.Print($"CLIENT_CONNECT host={host} port={port} role={role} name={name}");
        using var channel = await ConnectAsync(host, port, timeout.Token);
        var joinAck = await JoinAsync(channel, name, timeout.Token);
        var playerId = joinAck.PlayerId!.Value;
        GD.Print($"CLIENT_JOIN_ACK playerId={playerId} name={name}");
        await WriteRendezvousFileAsync(JoinedPath(rendezvous, role), $"playerId={playerId}\nname={name}\n", timeout.Token);
        await WaitForRoleFilesAsync(rendezvous, prefix, playerCount, "joined", timeout.Token);

        var lobbyReady = await SetReadyAsync(channel, ready: true, timeout.Token);
        AssertLobbyCount(lobbyReady, playerCount);
        GD.Print($"CLIENT_READY playerId={playerId}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.ready"), "ok", timeout.Token);
        await WaitForRoleFilesAsync(rendezvous, prefix, playerCount, "ready", timeout.Token);

        var stayed = await RequestLobbyAsync(channel, timeout.Token);
        AssertLobbyCount(stayed, playerCount);
        AssertPhase(stayed, LobbyPhases.Lobby);
        AssertUnassigned(stayed);
        AssertAllReady(stayed);
        AssertNoBots(stayed, expectedHumans: playerCount);
        GD.Print($"CLIENT_ODD_STAY count={stayed.Players!.Count} phase={stayed.Phase}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.stayed"), "ok", timeout.Token);
        await WaitForRoleFilesAsync(rendezvous, prefix, playerCount, "stayed", timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "release"), timeout.Token);

        await PingAsync(channel, $"harness-{prefix}-{slot}", timeout.Token);
        GD.Print($"CLIENT_PONG id=harness-{prefix}-{slot} playerId={playerId}");
    }

    private static async Task RunGroupStartAsync(string role, int playerCount)
    {
        var rendezvous = ReadRequiredEnv("ANTRAX_RENDEZVOUS_DIR");
        Directory.CreateDirectory(rendezvous);
        var host = ReadHost();
        var port = ReadPort();
        var prefix = playerCount == 4 ? "quad" : "hex";
        var slot = role[(prefix.Length + 1)..];
        var name = ReadClientName($"harness-lobby-{prefix}-{slot}");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));

        GD.Print($"CLIENT_CONNECT host={host} port={port} role={role} name={name}");
        using var channel = await ConnectAsync(host, port, timeout.Token);
        var joinAck = await JoinAsync(channel, name, timeout.Token);
        var playerId = joinAck.PlayerId!.Value;
        GD.Print($"CLIENT_JOIN_ACK playerId={playerId} name={name}");
        await WriteRendezvousFileAsync(JoinedPath(rendezvous, role), $"playerId={playerId}\nname={name}\n", timeout.Token);
        await WaitForRoleFilesAsync(rendezvous, prefix, playerCount, "joined", timeout.Token);

        var before = await RequestLobbyAsync(channel, timeout.Token);
        AssertLobbyCount(before, playerCount);
        AssertPhase(before, LobbyPhases.Lobby);
        AssertUnassigned(before);
        AssertNoBots(before, expectedHumans: playerCount);
        GD.Print($"CLIENT_LOBBY_STATE phase={before.Phase} count={before.Players!.Count} assigned=false");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.seen"), "ok", timeout.Token);
        await WaitForRoleFilesAsync(rendezvous, prefix, playerCount, "seen", timeout.Token);

        var afterReady = await SetReadyAsync(channel, ready: true, timeout.Token);
        GD.Print($"CLIENT_READY playerId={playerId} phase={afterReady.Phase}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.ready"), "ok", timeout.Token);
        await WaitForRoleFilesAsync(rendezvous, prefix, playerCount, "ready", timeout.Token);

        var started = await WaitUntilStartedAsync(channel, playerCount, timeout.Token);
        AssertEvenAssignment(started, playerCount);
        GD.Print($"CLIENT_MATCH_START count={started.Players!.Count} playerId={playerId} side={SideOf(started, playerId)}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.started"), "ok", timeout.Token);
        await WaitForRoleFilesAsync(rendezvous, prefix, playerCount, "started", timeout.Token);
    }

    private static async Task RunLateHoldAsync(string role)
    {
        var rendezvous = ReadRequiredEnv("ANTRAX_RENDEZVOUS_DIR");
        Directory.CreateDirectory(rendezvous);
        var host = ReadHost();
        var port = ReadPort();
        var name = ReadClientName(role == "hold-a" ? "harness-lobby-hold-a" : "harness-lobby-hold-b");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));

        GD.Print($"CLIENT_CONNECT host={host} port={port} role={role} name={name}");
        using var channel = await ConnectAsync(host, port, timeout.Token);
        var joinAck = await JoinAsync(channel, name, timeout.Token);
        var playerId = joinAck.PlayerId!.Value;
        GD.Print($"CLIENT_JOIN_ACK playerId={playerId} name={name}");
        await WriteRendezvousFileAsync(JoinedPath(rendezvous, role), $"playerId={playerId}\nname={name}\n", timeout.Token);
        await WaitForFileAsync(JoinedPath(rendezvous, "hold-a"), timeout.Token);
        await WaitForFileAsync(JoinedPath(rendezvous, "hold-b"), timeout.Token);

        var before = await RequestLobbyAsync(channel, timeout.Token);
        AssertLobbyCount(before, 2);
        AssertPhase(before, LobbyPhases.Lobby);
        AssertUnassigned(before);
        await SetReadyAsync(channel, ready: true, timeout.Token);
        GD.Print($"CLIENT_READY playerId={playerId}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.ready"), "ok", timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "hold-a.ready"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "hold-b.ready"), timeout.Token);

        var started = await WaitUntilStartedAsync(channel, expectedCount: 2, timeout.Token);
        AssertEvenAssignment(started, expectedCount: 2);
        GD.Print($"CLIENT_MATCH_START count={started.Players!.Count} playerId={playerId} side={SideOf(started, playerId)}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.started"), "ok", timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "hold-a.started"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "hold-b.started"), timeout.Token);

        await WaitForFileAsync(Path.Combine(rendezvous, "late-1.assigned"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "late-2.assigned"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "late-3.assigned"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "late-4.assigned"), timeout.Token);
        var filled = await RequestLobbyAsync(channel, timeout.Token);
        AssertLobbyCount(filled, ProtocolDefaults.FullRosterSize);
        AssertPhase(filled, LobbyPhases.Started);
        AssertEveryPlayerHasSide(filled);
        AssertEvenAssignment(filled, ProtocolDefaults.FullRosterSize);
        if (SideOf(filled, playerId) != SideOf(started, playerId))
        {
            throw new InvalidOperationException($"Hold player {playerId} was reassigned after late joins");
        }

        var filledCounts = CountSides(filled);
        GD.Print($"CLIENT_LATE_HOLD count={filled.Players!.Count} phase={filled.Phase} conquer={filledCounts.Conquer} protect={filledCounts.Protect}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.filled"), "ok", timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "late-7.refused"), timeout.Token);

        var afterRefuse = await RequestLobbyAsync(channel, timeout.Token);
        AssertLobbyCount(afterRefuse, ProtocolDefaults.FullRosterSize);
        AssertPhase(afterRefuse, LobbyPhases.Started);
        AssertEveryPlayerHasSide(afterRefuse);
        AssertEvenAssignment(afterRefuse, ProtocolDefaults.FullRosterSize);
        if (SideOf(afterRefuse, playerId) != SideOf(started, playerId))
        {
            throw new InvalidOperationException($"Hold player {playerId} was reassigned after the seventh join");
        }

        GD.Print($"CLIENT_LATE_FULL_HELD count={afterRefuse.Players!.Count}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.confirmed"), "ok", timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "release"), timeout.Token);
        await PingAsync(channel, $"harness-{role}", timeout.Token);
        GD.Print($"CLIENT_PONG id=harness-{role} playerId={playerId}");
    }

    private static async Task RunLateJoinAsync(string role)
    {
        var rendezvous = ReadRequiredEnv("ANTRAX_RENDEZVOUS_DIR");
        Directory.CreateDirectory(rendezvous);
        var host = ReadHost();
        var port = ReadPort();
        var slot = role["late-".Length..];
        var name = ReadClientName($"harness-lobby-late-{slot}");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));

        await WaitForFileAsync(Path.Combine(rendezvous, "hold-a.started"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "hold-b.started"), timeout.Token);
        var slotNumber = int.Parse(slot, CultureInfo.InvariantCulture);
        if (slotNumber > 1)
        {
            await WaitForFileAsync(Path.Combine(rendezvous, $"late-{slotNumber - 1}.assigned"), timeout.Token);
        }

        GD.Print($"CLIENT_CONNECT host={host} port={port} role={role} name={name}");
        using var channel = await ConnectAsync(host, port, timeout.Token);
        var joinAck = await JoinAsync(channel, name, timeout.Token);
        var playerId = joinAck.PlayerId!.Value;
        GD.Print($"CLIENT_JOIN_ACK playerId={playerId} name={name}");

        var lobby = await RequestLobbyAsync(channel, timeout.Token);
        AssertPhase(lobby, LobbyPhases.Started);
        AssertEveryPlayerHasSide(lobby);
        var side = SideOf(lobby, playerId);
        if (side != LobbySides.Conquer && side != LobbySides.Protect)
        {
            throw new InvalidOperationException($"Late join player {playerId} has invalid side '{side}'");
        }

        AssertLateJoinBalance(lobby, playerId, side);
        var counts = CountSides(lobby);
        GD.Print($"CLIENT_LATE_JOIN playerId={playerId} side={side} count={lobby.Players!.Count} conquer={counts.Conquer} protect={counts.Protect} phase={lobby.Phase}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.assigned"), $"playerId={playerId}\nside={side}\n", timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "late-7.refused"), timeout.Token);

        var afterRefuse = await RequestLobbyAsync(channel, timeout.Token);
        AssertLobbyCount(afterRefuse, ProtocolDefaults.FullRosterSize);
        AssertPhase(afterRefuse, LobbyPhases.Started);
        AssertEveryPlayerHasSide(afterRefuse);
        AssertEvenAssignment(afterRefuse, ProtocolDefaults.FullRosterSize);
        if (SideOf(afterRefuse, playerId) != side)
        {
            throw new InvalidOperationException($"Late join player {playerId} changed side after assignment");
        }

        GD.Print($"CLIENT_LATE_JOIN_HELD playerId={playerId} side={side}");
        await WaitForFileAsync(Path.Combine(rendezvous, "release"), timeout.Token);
        await PingAsync(channel, $"harness-{role}", timeout.Token);
        GD.Print($"CLIENT_PONG id=harness-{role} playerId={playerId}");
    }

    private static async Task RunLateSeventhJoinAsync()
    {
        var rendezvous = ReadRequiredEnv("ANTRAX_RENDEZVOUS_DIR");
        Directory.CreateDirectory(rendezvous);
        var host = ReadHost();
        var port = ReadPort();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));

        await WaitForFileAsync(Path.Combine(rendezvous, "hold-a.filled"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "hold-b.filled"), timeout.Token);

        var name = ReadClientName("harness-lobby-late-7");
        GD.Print($"CLIENT_CONNECT host={host} port={port} role=late-7 name={name}");
        using var channel = await ConnectAsync(host, port, timeout.Token);
        await channel.SendAsync(
            new ProtocolMessage
            {
                Type = MessageTypes.Join,
                Name = name,
            },
            timeout.Token);
        var reply = await channel.ReceiveAsync(timeout.Token);
        if (reply.Type != MessageTypes.Error || string.IsNullOrWhiteSpace(reply.Error) || !reply.Error.Contains("full", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Expected seventh join refusal after match start, got type={reply.Type} ok={reply.Ok} error={reply.Error}");
        }

        GD.Print($"CLIENT_JOIN_REFUSED error={reply.Error}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, "late-7.refused"), reply.Error, timeout.Token);
    }

    private static async Task RunStartedDisconnectAsync(string role)
    {
        var rendezvous = ReadRequiredEnv("ANTRAX_RENDEZVOUS_DIR");
        Directory.CreateDirectory(rendezvous);
        var host = ReadHost();
        var port = ReadPort();
        var name = ReadClientName(role == "dropstart-a" ? "harness-lobby-dropstart-a" : "harness-lobby-dropstart-b");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));

        GD.Print($"CLIENT_CONNECT host={host} port={port} role={role} name={name}");
        using var channel = await ConnectAsync(host, port, timeout.Token);
        var joinAck = await JoinAsync(channel, name, timeout.Token);
        var playerId = joinAck.PlayerId!.Value;
        GD.Print($"CLIENT_JOIN_ACK playerId={playerId} name={name}");
        await WriteRendezvousFileAsync(JoinedPath(rendezvous, role), $"playerId={playerId}\nname={name}\n", timeout.Token);
        await WaitForFileAsync(JoinedPath(rendezvous, "dropstart-a"), timeout.Token);
        await WaitForFileAsync(JoinedPath(rendezvous, "dropstart-b"), timeout.Token);

        await SetReadyAsync(channel, ready: true, timeout.Token);
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.ready"), "ok", timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "dropstart-a.ready"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "dropstart-b.ready"), timeout.Token);

        var started = await WaitUntilStartedAsync(channel, expectedCount: 2, timeout.Token);
        AssertEvenAssignment(started, expectedCount: 2);
        var side = SideOf(started, playerId);
        GD.Print($"CLIENT_MATCH_START count={started.Players!.Count} playerId={playerId} side={side}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.started"), $"playerId={playerId}\nside={side}\n", timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "dropstart-a.started"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "dropstart-b.started"), timeout.Token);

        if (role == "dropstart-a")
        {
            GD.Print($"CLIENT_DISCONNECT role=dropstart-a playerId={playerId} side={side}");
            return;
        }

        await WaitForFileAsync(Path.Combine(rendezvous, "dropstart-a.left"), timeout.Token);
        var goneId = ReadJoinedFile(JoinedPath(rendezvous, "dropstart-a")).PlayerId;
        var remaining = await WaitUntilLobbyPlayersAsync(channel, playerId, goneId, expectedCount: 1, timeout.Token);
        AssertPhase(remaining, LobbyPhases.Started);
        AssertEveryPlayerHasSide(remaining);
        if (SideOf(remaining, playerId) != side)
        {
            throw new InvalidOperationException($"Remaining player {playerId} was reassigned after a started disconnect");
        }

        GD.Print($"CLIENT_STARTED_LEAVE count={remaining.Players!.Count} phase={remaining.Phase} playerId={playerId} side={side}");
        await PingAsync(channel, "harness-dropstart-b", timeout.Token);
        GD.Print($"CLIENT_PONG id=harness-dropstart-b playerId={playerId}");
    }

    private static async Task RunFullLobbyHoldAsync(string role)
    {
        var rendezvous = ReadRequiredEnv("ANTRAX_RENDEZVOUS_DIR");
        Directory.CreateDirectory(rendezvous);
        var host = ReadHost();
        var port = ReadPort();
        var slot = role["cap-".Length..];
        var name = ReadClientName($"harness-lobby-cap-{slot}");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));

        GD.Print($"CLIENT_CONNECT host={host} port={port} role={role} name={name}");
        using var channel = await ConnectAsync(host, port, timeout.Token);
        var joinAck = await JoinAsync(channel, name, timeout.Token);
        var playerId = joinAck.PlayerId!.Value;
        GD.Print($"CLIENT_JOIN_ACK playerId={playerId} name={name}");
        await WriteRendezvousFileAsync(JoinedPath(rendezvous, role), $"playerId={playerId}\nname={name}\n", timeout.Token);

        for (var i = 1; i <= ProtocolDefaults.FullRosterSize; i++)
        {
            await WaitForFileAsync(JoinedPath(rendezvous, $"cap-{i.ToString(CultureInfo.InvariantCulture)}"), timeout.Token);
        }

        var lobby = await RequestLobbyAsync(channel, timeout.Token);
        AssertLobbyCount(lobby, ProtocolDefaults.FullRosterSize);
        AssertPhase(lobby, LobbyPhases.Lobby);
        AssertUnassigned(lobby);
        AssertNoBots(lobby, expectedHumans: ProtocolDefaults.FullRosterSize);
        GD.Print($"CLIENT_LOBBY_STATE phase={lobby.Phase} count={lobby.Players!.Count} assigned=false");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.held"), "ok", timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "cap-7.refused"), timeout.Token);

        var afterRefuse = await RequestLobbyAsync(channel, timeout.Token);
        AssertLobbyCount(afterRefuse, ProtocolDefaults.FullRosterSize);
        AssertPhase(afterRefuse, LobbyPhases.Lobby);
        GD.Print($"CLIENT_FULL_LOBBY_HELD count={afterRefuse.Players!.Count}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.confirmed"), "ok", timeout.Token);
        for (var i = 1; i <= ProtocolDefaults.FullRosterSize; i++)
        {
            await WaitForFileAsync(
                Path.Combine(rendezvous, $"cap-{i.ToString(CultureInfo.InvariantCulture)}.confirmed"),
                timeout.Token);
        }

        await WaitForFileAsync(Path.Combine(rendezvous, "release"), timeout.Token);
        await PingAsync(channel, $"harness-cap-{slot}", timeout.Token);
        GD.Print($"CLIENT_PONG id=harness-cap-{slot} playerId={playerId}");
    }

    private static async Task RunSeventhJoinAsync()
    {
        var rendezvous = ReadRequiredEnv("ANTRAX_RENDEZVOUS_DIR");
        Directory.CreateDirectory(rendezvous);
        var host = ReadHost();
        var port = ReadPort();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));

        for (var i = 1; i <= ProtocolDefaults.FullRosterSize; i++)
        {
            await WaitForFileAsync(
                Path.Combine(rendezvous, $"cap-{i.ToString(CultureInfo.InvariantCulture)}.held"),
                timeout.Token);
        }

        var name = ReadClientName("harness-lobby-cap-7");
        GD.Print($"CLIENT_CONNECT host={host} port={port} role=cap-7 name={name}");
        using var channel = await ConnectAsync(host, port, timeout.Token);
        await channel.SendAsync(
            new ProtocolMessage
            {
                Type = MessageTypes.Join,
                Name = name,
            },
            timeout.Token);
        var reply = await channel.ReceiveAsync(timeout.Token);
        if (reply.Type != MessageTypes.Error || string.IsNullOrWhiteSpace(reply.Error) || !reply.Error.Contains("full", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Expected seventh join refusal, got type={reply.Type} ok={reply.Ok} error={reply.Error}");
        }

        GD.Print($"CLIENT_JOIN_REFUSED error={reply.Error}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, "cap-7.refused"), reply.Error, timeout.Token);
    }

    private static async Task RunDisconnectAsync(string role)
    {
        var rendezvous = ReadRequiredEnv("ANTRAX_RENDEZVOUS_DIR");
        Directory.CreateDirectory(rendezvous);
        var host = ReadHost();
        var port = ReadPort();
        var name = ReadClientName(role == "drop-a" ? "harness-lobby-drop-a" : "harness-lobby-drop-b");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));

        GD.Print($"CLIENT_CONNECT host={host} port={port} role={role} name={name}");
        using var channel = await ConnectAsync(host, port, timeout.Token);
        var joinAck = await JoinAsync(channel, name, timeout.Token);
        var playerId = joinAck.PlayerId!.Value;
        GD.Print($"CLIENT_JOIN_ACK playerId={playerId} name={name}");
        await WriteRendezvousFileAsync(JoinedPath(rendezvous, role), $"playerId={playerId}\nname={name}\n", timeout.Token);
        await WaitForFileAsync(JoinedPath(rendezvous, "drop-a"), timeout.Token);
        await WaitForFileAsync(JoinedPath(rendezvous, "drop-b"), timeout.Token);

        var both = await RequestLobbyAsync(channel, timeout.Token);
        AssertLobbyCount(both, 2);
        AssertPhase(both, LobbyPhases.Lobby);
        GD.Print($"CLIENT_LOBBY_STATE phase={both.Phase} count={both.Players!.Count}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.seen"), "ok", timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "drop-a.seen"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "drop-b.seen"), timeout.Token);

        if (role == "drop-a")
        {
            GD.Print("CLIENT_DISCONNECT role=drop-a");
            return;
        }

        await WaitForFileAsync(Path.Combine(rendezvous, "drop-a.left"), timeout.Token);
        var goneId = ReadJoinedFile(JoinedPath(rendezvous, "drop-a")).PlayerId;
        var remaining = await WaitUntilLobbyPlayersAsync(channel, playerId, goneId, expectedCount: 1, timeout.Token);
        AssertPhase(remaining, LobbyPhases.Lobby);
        AssertUnassigned(remaining);
        GD.Print($"CLIENT_LOBBY_AFTER_LEAVE count={remaining.Players!.Count} playerId={playerId}");

        await PingAsync(channel, "harness-drop-b", timeout.Token);
        GD.Print($"CLIENT_PONG id=harness-drop-b playerId={playerId}");

        var afterReady = await SetReadyAsync(channel, ready: true, timeout.Token);
        AssertLobbyCount(afterReady, 1);
        AssertPhase(afterReady, LobbyPhases.Lobby);
        GD.Print($"CLIENT_SINGLE_STAY count={afterReady.Players!.Count} phase={afterReady.Phase}");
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
        await channel.SendAsync(
            new ProtocolMessage
            {
                Type = MessageTypes.Join,
                Name = name,
            },
            cancellationToken);

        var joinAck = await channel.ReceiveAsync(cancellationToken);
        if (joinAck.Type != MessageTypes.JoinAck || joinAck.Ok != true || joinAck.PlayerId is null)
        {
            throw new InvalidOperationException($"Expected join_ack, got type={joinAck.Type} ok={joinAck.Ok} error={joinAck.Error}");
        }

        return joinAck;
    }

    private static async Task PingAsync(IGameClient channel, string pingId, CancellationToken cancellationToken)
    {
        await channel.SendAsync(
            new ProtocolMessage
            {
                Type = MessageTypes.Ping,
                Id = pingId,
            },
            cancellationToken);

        var pong = await channel.ReceiveAsync(cancellationToken);
        if (pong.Type != MessageTypes.Pong || pong.Id != pingId)
        {
            throw new InvalidOperationException($"Expected pong id={pingId}, got type={pong.Type} id={pong.Id} error={pong.Error}");
        }
    }

    private static async Task<ProtocolMessage> SetReadyAsync(IGameClient channel, bool ready, CancellationToken cancellationToken)
    {
        await channel.SendAsync(
            new ProtocolMessage
            {
                Type = ready ? MessageTypes.Ready : MessageTypes.Unready,
            },
            cancellationToken);

        var reply = await channel.ReceiveAsync(cancellationToken);
        if (reply.Type != MessageTypes.LobbyState || reply.Players is null || string.IsNullOrWhiteSpace(reply.Phase))
        {
            throw new InvalidOperationException($"Expected lobby_state after ready change, got type={reply.Type} error={reply.Error}");
        }

        return reply;
    }

    private static async Task<ProtocolMessage> RequestLobbyAsync(IGameClient channel, CancellationToken cancellationToken)
    {
        await channel.SendAsync(
            new ProtocolMessage
            {
                Type = MessageTypes.Lobby,
            },
            cancellationToken);

        var reply = await channel.ReceiveAsync(cancellationToken);
        if (reply.Type != MessageTypes.LobbyState || reply.Players is null || string.IsNullOrWhiteSpace(reply.Phase))
        {
            throw new InvalidOperationException($"Expected lobby_state, got type={reply.Type} error={reply.Error}");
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
            throw new InvalidOperationException(
                $"Expected error '{expectedError}', got type={reply.Type} error={reply.Error}");
        }
    }

    private static async Task<ProtocolMessage> WaitUntilStartedAsync(
        IGameClient channel,
        int expectedCount,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var lobby = await RequestLobbyAsync(channel, cancellationToken);
            if (lobby.Phase == LobbyPhases.Started && lobby.Players!.Count == expectedCount)
            {
                return lobby;
            }

            await Task.Delay(50, cancellationToken);
        }
    }

    private static async Task<ProtocolMessage> WaitUntilLobbyPlayersAsync(
        IGameClient channel,
        int selfId,
        int goneId,
        int expectedCount,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var lobby = await RequestLobbyAsync(channel, cancellationToken);
            var ids = lobby.Players!.Select(player => player.PlayerId).ToHashSet();
            if (ids.Contains(selfId) && !ids.Contains(goneId) && ids.Count == expectedCount)
            {
                return lobby;
            }

            await Task.Delay(50, cancellationToken);
        }
    }

    private static void AssertLobbyCount(ProtocolMessage lobby, int expected)
    {
        if (lobby.Players is null || lobby.Players.Count != expected)
        {
            throw new InvalidOperationException($"Expected {expected} lobby players, got {lobby.Players?.Count ?? 0}");
        }
    }

    private static void AssertPhase(ProtocolMessage lobby, string expected)
    {
        if (!string.Equals(lobby.Phase, expected, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Expected lobby phase '{expected}', got '{lobby.Phase}'");
        }
    }

    private static void AssertUnassigned(ProtocolMessage lobby)
    {
        foreach (var player in lobby.Players!)
        {
            if (!string.IsNullOrWhiteSpace(player.Side))
            {
                throw new InvalidOperationException(
                    $"Player {player.PlayerId} already has side '{player.Side}' before match start");
            }
        }
    }

    private static void AssertReady(ProtocolMessage lobby, int playerId, bool expected)
    {
        var player = lobby.Players!.Single(entry => entry.PlayerId == playerId);
        if (player.Ready != expected)
        {
            throw new InvalidOperationException(
                $"Expected player {playerId} ready={expected}, got ready={player.Ready}");
        }
    }

    private static void AssertAllReady(ProtocolMessage lobby)
    {
        foreach (var player in lobby.Players!)
        {
            if (player.Ready != true)
            {
                throw new InvalidOperationException($"Expected every lobby player ready, player {player.PlayerId} ready={player.Ready}");
            }
        }
    }

    private static void AssertEvenAssignment(ProtocolMessage lobby, int expectedCount)
    {
        AssertLobbyCount(lobby, expectedCount);
        AssertPhase(lobby, LobbyPhases.Started);
        var conquer = 0;
        var protect = 0;
        foreach (var player in lobby.Players!)
        {
            if (player.Side == LobbySides.Conquer)
            {
                conquer++;
            }
            else if (player.Side == LobbySides.Protect)
            {
                protect++;
            }
            else
            {
                throw new InvalidOperationException($"Player {player.PlayerId} has invalid side '{player.Side}'");
            }
        }

        if (conquer != protect || conquer + protect != expectedCount || conquer > ProtocolDefaults.MaxSlotsPerSide)
        {
            throw new InvalidOperationException(
                $"Expected even sides, got conquer={conquer} protect={protect} count={expectedCount}");
        }
    }

    private static void AssertEveryPlayerHasSide(ProtocolMessage lobby)
    {
        foreach (var player in lobby.Players!)
        {
            if (player.Side != LobbySides.Conquer && player.Side != LobbySides.Protect)
            {
                throw new InvalidOperationException($"Player {player.PlayerId} has no assigned side after match start");
            }
        }
    }

    private static (int Conquer, int Protect) CountSides(ProtocolMessage lobby)
    {
        var conquer = 0;
        var protect = 0;
        foreach (var player in lobby.Players!)
        {
            if (player.Side == LobbySides.Conquer)
            {
                conquer++;
            }
            else if (player.Side == LobbySides.Protect)
            {
                protect++;
            }
        }

        return (conquer, protect);
    }

    private static void AssertLateJoinBalance(ProtocolMessage lobby, int playerId, string side)
    {
        var counts = CountSides(lobby);
        if (Math.Abs(counts.Conquer - counts.Protect) > 1)
        {
            throw new InvalidOperationException(
                $"Late join left sides conquer={counts.Conquer} protect={counts.Protect}; expected a difference of at most one");
        }

        var priorConquer = counts.Conquer - (side == LobbySides.Conquer ? 1 : 0);
        var priorProtect = counts.Protect - (side == LobbySides.Protect ? 1 : 0);
        if (priorConquer < priorProtect && side != LobbySides.Conquer)
        {
            throw new InvalidOperationException(
                $"Late join player {playerId} joined {side} while conquer was smaller ({priorConquer}v{priorProtect})");
        }

        if (priorProtect < priorConquer && side != LobbySides.Protect)
        {
            throw new InvalidOperationException(
                $"Late join player {playerId} joined {side} while protect was smaller ({priorConquer}v{priorProtect})");
        }
    }

    private static void AssertNoBots(ProtocolMessage lobby, int expectedHumans)
    {
        AssertLobbyCount(lobby, expectedHumans);
        if (lobby.Players!.Any(player => player.Name is not null && player.Name.Contains("bot", StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("Lobby listed a bot player");
        }
    }

    private static string SideOf(ProtocolMessage lobby, int playerId)
    {
        return lobby.Players!.Single(player => player.PlayerId == playerId).Side ?? "";
    }

    private static string FormatAssignment(ProtocolMessage lobby)
    {
        return string.Join(
            "\n",
            lobby.Players!.Select(player => $"playerId={player.PlayerId} side={player.Side}"));
    }

    private static string JoinedPath(string rendezvous, string role) => Path.Combine(rendezvous, $"{role}.joined");

    private static (int PlayerId, string Name) ReadJoinedFile(string path)
    {
        var lines = File.ReadAllLines(path);
        int? playerId = null;
        string? name = null;
        foreach (var line in lines)
        {
            if (line.StartsWith("playerId=", StringComparison.Ordinal))
            {
                playerId = int.Parse(line["playerId=".Length..], CultureInfo.InvariantCulture);
            }
            else if (line.StartsWith("name=", StringComparison.Ordinal))
            {
                name = line["name=".Length..];
            }
        }

        if (playerId is null || name is null)
        {
            throw new InvalidOperationException($"Invalid join rendezvous file: {path}");
        }

        return (playerId.Value, name);
    }

    private static async Task WriteRendezvousFileAsync(string path, string contents, CancellationToken cancellationToken)
    {
        var tempPath = path + ".tmp";
        await File.WriteAllTextAsync(tempPath, contents, cancellationToken);
        File.Move(tempPath, path, overwrite: true);
    }

    private static async Task WaitForRoleFilesAsync(
        string rendezvous,
        string prefix,
        int playerCount,
        string marker,
        CancellationToken cancellationToken)
    {
        for (var slot = 1; slot <= playerCount; slot++)
        {
            var role = $"{prefix}-{slot.ToString(CultureInfo.InvariantCulture)}";
            var path = marker == "joined"
                ? JoinedPath(rendezvous, role)
                : Path.Combine(rendezvous, $"{role}.{marker}");
            await WaitForFileAsync(path, cancellationToken);
        }
    }

    private static async Task WaitForFileAsync(string path, CancellationToken cancellationToken)
    {
        while (!File.Exists(path))
        {
            cancellationToken.ThrowIfCancellationRequested();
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
            throw new InvalidOperationException($"{name} is required for the lobby harness");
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
