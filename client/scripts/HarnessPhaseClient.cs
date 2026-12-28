using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

internal static class HarnessPhaseClient
{
    private static readonly int ClockScale = ReadScale("ANTRAX_HARNESS_CLOCK_SCALE");
    private static readonly int IdleScale = ReadScale("ANTRAX_HARNESS_IDLE_SCALE");
    private static readonly int PollMs = ClockScale > 1 ? 10 : 50;

    public static async Task RunAsync()
    {
        var role = ReadRequiredEnv("ANTRAX_HARNESS_ROLE");
        switch (role)
        {
            case "clock-a":
            case "clock-b":
                await RunClockAsync(role);
                break;
            case "late-1":
                await RunLateJoinAsync();
                break;
            case "name-a":
            case "name-b":
                await RunUniqueNameAsync(role);
                break;
            case "id-a":
                await RunIdReuseAsync();
                break;
            case "idle-a":
                await RunIdleAsync();
                break;
            case "drop-a":
            case "drop-b":
                await RunLiveDisconnectAsync(role);
                break;
            default:
                throw new InvalidOperationException($"Unknown phase harness role '{role}'");
        }
    }

    private static async Task RunClockAsync(string role)
    {
        var rendezvous = ReadRequiredEnv("ANTRAX_RENDEZVOUS_DIR");
        Directory.CreateDirectory(rendezvous);
        var host = ReadHost();
        var port = ReadPort();
        var name = ReadClientName(role == "clock-a" ? "harness-phase-a" : "harness-phase-b");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1800));

        GD.Print($"CLIENT_CONNECT host={host} port={port} role={role} name={name}");
        using var channel = await ConnectAsync(host, port, timeout.Token);
        var joinAck = await JoinAsync(channel, name, timeout.Token);
        var playerId = joinAck.PlayerId!.Value;
        GD.Print($"CLIENT_JOIN_ACK playerId={playerId} name={name}");
        await WriteRendezvousFileAsync(JoinedPath(rendezvous, role), $"playerId={playerId}\nname={name}\n", timeout.Token);
        await WaitForFileAsync(JoinedPath(rendezvous, "clock-a"), timeout.Token);
        await WaitForFileAsync(JoinedPath(rendezvous, "clock-b"), timeout.Token);

        if (role == "clock-a")
        {
            await ExpectErrorAsync(
                channel,
                new ProtocolMessage { Type = MessageTypes.Phase, Phase = MatchPhases.RoundLive },
                "client cannot set lobby phase",
                timeout.Token);
            await ExpectErrorAsync(
                channel,
                new ProtocolMessage { Type = MessageTypes.Timer, Timer = 1 },
                "client cannot set timer",
                timeout.Token);
            await ExpectErrorAsync(
                channel,
                new ProtocolMessage { Type = MessageTypes.Score, ConquerScore = 3 },
                "client cannot set score",
                timeout.Token);
            GD.Print("CLIENT_PHASE_CONTROL_REJECTED");
        }

        await SetReadyAsync(channel, ready: true, timeout.Token);
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.ready"), "ok", timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "clock-a.ready"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "clock-b.ready"), timeout.Token);

        var matchStart = await WaitUntilPhaseAsync(channel, MatchPhases.MatchStart, timeout.Token);
        AssertCanFight(matchStart, expected: false);
        var startTimer = await RequestTimerAsync(channel, timeout.Token);
        AssertTimerNear(startTimer, ProtocolDefaults.MatchStartSeconds);
        var startScore = await RequestScoreAsync(channel, timeout.Token);
        AssertScore(startScore, 0, 0);
        var startSides = await RequestSidesAsync(channel, timeout.Token);
        var startSide = SideOf(startSides, playerId);
        GD.Print($"CLIENT_MATCH_START phase={matchStart.Phase} timer={startTimer.Timer} side={startSide} canFight={matchStart.CanFight}");

        var readyDuringStart = await SetReadyAsync(channel, ready: false, timeout.Token);
        if (readyDuringStart.Players is null)
        {
            throw new InvalidOperationException("Ready change during match start did not return lobby state");
        }

        var readyAgain = await SetReadyAsync(channel, ready: true, timeout.Token);
        AssertReady(readyAgain, playerId, expected: true);
        GD.Print($"CLIENT_READY_DURING_MATCH_START playerId={playerId}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.match-start"), startSide, timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "clock-a.match-start"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "clock-b.match-start"), timeout.Token);

        var live = await WaitUntilPhaseAsync(channel, MatchPhases.RoundLive, timeout.Token);
        AssertCanFight(live, expected: true);
        var roundTimer = await RequestTimerAsync(channel, timeout.Token);
        AssertTimerNear(roundTimer, ProtocolDefaults.RoundSeconds);
        GD.Print($"CLIENT_ROUND_LIVE round={live.Round} timer={roundTimer.Timer} canFight={live.CanFight}");
        await ExpectErrorAsync(
            channel,
            new ProtocolMessage { Type = MessageTypes.Ready },
            "cannot change ready during a live round",
            timeout.Token);
        GD.Print("CLIENT_READY_REJECTED_LIVE");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.round-live"), "ok", timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "clock-a.round-live"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "clock-b.round-live"), timeout.Token);
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.late-open"), "ok", timeout.Token);

        if (role == "clock-a")
        {
            await WaitForFileAsync(Path.Combine(rendezvous, "late-1.joined"), timeout.Token);
            var lateSides = await RequestSidesAsync(channel, timeout.Token);
            var late = lateSides.Players!.Single(player => player.Name == "harness-phase-late-1");
            if (late.CanPlay != false)
            {
                throw new InvalidOperationException($"Late join player {late.PlayerId} canPlay={late.CanPlay}; expected false during the current round");
            }

            GD.Print($"CLIENT_LATE_WAIT playerId={late.PlayerId} canPlay={late.CanPlay} side={late.Side}");
        }

        var firstAward = await WaitUntilScoreTotalAsync(channel, 1, timeout.Token);
        if (firstAward.ProtectScore != 1 || firstAward.ConquerScore != 0)
        {
            throw new InvalidOperationException(
                $"Expected protect timer win on round 1, got conquer={firstAward.ConquerScore} protect={firstAward.ProtectScore}");
        }

        GD.Print($"CLIENT_TIMER_WIN round=1 conquerScore={firstAward.ConquerScore} protectScore={firstAward.ProtectScore}");
        var afterFirst = await WaitUntilPhaseAsync(channel, MatchPhases.Intermission, timeout.Token);
        AssertCanFight(afterFirst, expected: false);
        var intermissionTimer = await RequestTimerAsync(channel, timeout.Token);
        AssertTimerNear(intermissionTimer, ProtocolDefaults.IntermissionSeconds);
        var readyDuringIntermission = await SetReadyAsync(channel, ready: false, timeout.Token);
        AssertReady(readyDuringIntermission, playerId, expected: false);
        await SetReadyAsync(channel, ready: true, timeout.Token);
        GD.Print($"CLIENT_INTERMISSION timer={intermissionTimer.Timer} canFight={afterFirst.CanFight}");

        var round2 = await WaitUntilRoundLiveAsync(channel, expectedRound: 2, timeout.Token);
        var sidesRound2 = await RequestSidesAsync(channel, timeout.Token);
        if (role == "clock-a")
        {
            var late = sidesRound2.Players!.Single(player => player.Name == "harness-phase-late-1");
            if (late.CanPlay != true)
            {
                throw new InvalidOperationException($"Late join player {late.PlayerId} canPlay={late.CanPlay}; expected true on the next round");
            }

            GD.Print($"CLIENT_LATE_PLAY playerId={late.PlayerId} canPlay={late.CanPlay} round={round2.Round}");
        }

        var secondAward = await WaitUntilScoreTotalAsync(channel, 2, timeout.Token);
        GD.Print($"CLIENT_TIMER_WIN round=2 conquerScore={secondAward.ConquerScore} protectScore={secondAward.ProtectScore}");
        await WaitUntilPhaseAsync(channel, MatchPhases.Intermission, timeout.Token);

        var round3 = await WaitUntilRoundLiveAsync(channel, expectedRound: 3, timeout.Token);
        var swappedSides = await RequestSidesAsync(channel, timeout.Token);
        if (swappedSides.Swapped != true)
        {
            throw new InvalidOperationException("Sides did not swap after 2 rounds");
        }

        var swappedSide = SideOf(swappedSides, playerId);
        if (swappedSide == startSide)
        {
            throw new InvalidOperationException($"Player {playerId} kept side {startSide} after the swap");
        }

        GD.Print($"CLIENT_SIDE_SWAP round={round3.Round} from={startSide} to={swappedSide}");

        ProtocolMessage? winningScore = null;
        var sawMatchEnd = false;
        var lastPing = DateTime.UtcNow;
        while (true)
        {
            timeout.Token.ThrowIfCancellationRequested();
            if (DateTime.UtcNow - lastPing > TimeSpan.FromSeconds(15))
            {
                await PingAsync(channel, $"harness-{role}-keep", timeout.Token);
                lastPing = DateTime.UtcNow;
            }

            var phase = await RequestPhaseAsync(channel, timeout.Token);
            var score = await RequestScoreAsync(channel, timeout.Token);
            if ((score.ConquerScore ?? 0) >= ProtocolDefaults.WinsToTakeMatch
                || (score.ProtectScore ?? 0) >= ProtocolDefaults.WinsToTakeMatch)
            {
                winningScore = score;
                sawMatchEnd = true;
            }

            if (phase.Phase is MatchPhases.MatchEnd or MatchPhases.ReturnToLobby)
            {
                sawMatchEnd = true;
            }

            if (sawMatchEnd && phase.Phase == MatchPhases.Lobby)
            {
                break;
            }

            if (phase.Phase == MatchPhases.Lobby && !sawMatchEnd)
            {
                throw new InvalidOperationException("Match returned to lobby before a first-to-3 score or match-end phase was observed");
            }

            await Task.Delay(PollMs, timeout.Token);
        }

        if (winningScore is null)
        {
            throw new InvalidOperationException("Match ended without observing a first-to-3 score");
        }

        GD.Print($"CLIENT_MATCH_SCORE conquerScore={winningScore.ConquerScore} protectScore={winningScore.ProtectScore}");
        var lobby = await RequestPhaseAsync(channel, timeout.Token);
        var lobbyScore = await RequestScoreAsync(channel, timeout.Token);
        AssertScore(lobbyScore, 0, 0);
        var lobbySides = await RequestSidesAsync(channel, timeout.Token);
        var lobbyPlayers = lobbySides.Players ?? [];
        if (lobbyPlayers.Any(player => !string.IsNullOrWhiteSpace(player.Side)))
        {
            throw new InvalidOperationException("Sides stayed assigned after return to lobby");
        }

        GD.Print($"CLIENT_RETURN_LOBBY phase={lobby.Phase} count={lobbyPlayers.Count}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.done"), "ok", timeout.Token);
        await WaitForFileWithPingAsync(channel, Path.Combine(rendezvous, "clock-a.done"), timeout.Token);
        await WaitForFileWithPingAsync(channel, Path.Combine(rendezvous, "clock-b.done"), timeout.Token);
    }

    private static async Task RunLateJoinAsync()
    {
        var rendezvous = ReadRequiredEnv("ANTRAX_RENDEZVOUS_DIR");
        Directory.CreateDirectory(rendezvous);
        var host = ReadHost();
        var port = ReadPort();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1800));

        await WaitForFileAsync(Path.Combine(rendezvous, "clock-a.late-open"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "clock-b.late-open"), timeout.Token);

        var name = ReadClientName("harness-phase-late-1");
        GD.Print($"CLIENT_CONNECT host={host} port={port} role=late-1 name={name}");
        using var channel = await ConnectAsync(host, port, timeout.Token);
        var joinAck = await JoinAsync(channel, name, timeout.Token);
        var playerId = joinAck.PlayerId!.Value;
        GD.Print($"CLIENT_JOIN_ACK playerId={playerId} name={name}");

        var sides = await RequestSidesAsync(channel, timeout.Token);
        var self = sides.Players!.Single(player => player.PlayerId == playerId);
        if (self.Side != LobbySides.Conquer && self.Side != LobbySides.Protect)
        {
            throw new InvalidOperationException($"Late join player {playerId} has invalid side '{self.Side}'");
        }

        if (self.CanPlay != false)
        {
            throw new InvalidOperationException($"Late join player {playerId} canPlay={self.CanPlay}; expected false until the next round");
        }

        GD.Print($"CLIENT_LATE_JOIN playerId={playerId} side={self.Side} canPlay={self.CanPlay}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, "late-1.joined"), $"playerId={playerId}\n", timeout.Token);

        var nextLive = await WaitUntilRoundLiveAsync(channel, expectedRound: 2, timeout.Token);
        var later = await RequestSidesAsync(channel, timeout.Token);
        var playing = later.Players!.Single(player => player.PlayerId == playerId);
        if (playing.CanPlay != true)
        {
            throw new InvalidOperationException($"Late join player {playerId} canPlay={playing.CanPlay} on round {nextLive.Round}");
        }

        GD.Print($"CLIENT_LATE_NEXT_ROUND playerId={playerId} canPlay={playing.CanPlay} round={nextLive.Round}");
        await WaitForFileWithPingAsync(channel, Path.Combine(rendezvous, "clock-a.done"), timeout.Token);
        await WaitForFileWithPingAsync(channel, Path.Combine(rendezvous, "clock-b.done"), timeout.Token);
    }

    private static async Task RunUniqueNameAsync(string role)
    {
        var rendezvous = ReadRequiredEnv("ANTRAX_RENDEZVOUS_DIR");
        Directory.CreateDirectory(rendezvous);
        var host = ReadHost();
        var port = ReadPort();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var sharedName = "harness-phase-shared";

        if (role == "name-a")
        {
            GD.Print($"CLIENT_CONNECT host={host} port={port} role={role} name={sharedName}");
            using var channel = await ConnectAsync(host, port, timeout.Token);
            var joinAck = await JoinAsync(channel, sharedName, timeout.Token);
            GD.Print($"CLIENT_JOIN_ACK playerId={joinAck.PlayerId} name={sharedName}");
            await WriteRendezvousFileAsync(Path.Combine(rendezvous, "name-a.joined"), "ok", timeout.Token);
            await WaitForFileAsync(Path.Combine(rendezvous, "name-b.refused"), timeout.Token);
            await PingAsync(channel, "harness-name-a", timeout.Token);
            GD.Print("CLIENT_NAME_HELD");
            return;
        }

        await WaitForFileAsync(Path.Combine(rendezvous, "name-a.joined"), timeout.Token);
        GD.Print($"CLIENT_CONNECT host={host} port={port} role={role} name={sharedName}");
        using var refused = await ConnectAsync(host, port, timeout.Token);
        await refused.SendAsync(new ProtocolMessage { Type = MessageTypes.Join, Name = sharedName }, timeout.Token);
        var reply = await refused.ReceiveAsync(timeout.Token);
        if (reply.Type != MessageTypes.Error || reply.Error != "name already in use")
        {
            throw new InvalidOperationException($"Expected duplicate name refusal, got type={reply.Type} error={reply.Error}");
        }

        GD.Print($"CLIENT_NAME_REFUSED error={reply.Error}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, "name-b.refused"), reply.Error, timeout.Token);
    }

    private static async Task RunIdReuseAsync()
    {
        var host = ReadHost();
        var port = ReadPort();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        int firstId;
        {
            using var channel = await ConnectAsync(host, port, timeout.Token);
            var joinAck = await JoinAsync(channel, "harness-phase-id-1", timeout.Token);
            firstId = joinAck.PlayerId!.Value;
            GD.Print($"CLIENT_JOIN_ACK playerId={firstId} name=harness-phase-id-1");
        }

        await Task.Delay(200, timeout.Token);
        using var second = await ConnectAsync(host, port, timeout.Token);
        var secondAck = await JoinAsync(second, "harness-phase-id-2", timeout.Token);
        var secondId = secondAck.PlayerId!.Value;
        if (secondId == firstId)
        {
            throw new InvalidOperationException($"Player id {firstId} was reused after disconnect");
        }

        if (secondId <= firstId)
        {
            throw new InvalidOperationException($"Expected a new player id after {firstId}, got {secondId}");
        }

        GD.Print($"CLIENT_ID_NOT_REUSED first={firstId} second={secondId}");
    }

    private static async Task RunIdleAsync()
    {
        var host = ReadHost();
        var port = ReadPort();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(ProtocolDefaults.IdleTimeoutSeconds + 30));
        using var channel = await ConnectAsync(host, port, timeout.Token);
        var joinAck = await JoinAsync(channel, "harness-phase-idle", timeout.Token);
        GD.Print($"CLIENT_JOIN_ACK playerId={joinAck.PlayerId} name=harness-phase-idle");
        await Task.Delay(TimeSpan.FromSeconds((ProtocolDefaults.IdleTimeoutSeconds + 5.0) / IdleScale + (IdleScale > 1 ? 1 : 0)), timeout.Token);
        try
        {
            await PingAsync(channel, "harness-idle", timeout.Token);
            throw new InvalidOperationException("Idle client stayed connected after the 2-minute timeout");
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            if (ex.Message.Contains("stayed connected", StringComparison.Ordinal))
            {
                throw;
            }

            GD.Print($"CLIENT_IDLE_TIMEOUT playerId={joinAck.PlayerId}");
        }
    }

    private static async Task RunLiveDisconnectAsync(string role)
    {
        var rendezvous = ReadRequiredEnv("ANTRAX_RENDEZVOUS_DIR");
        Directory.CreateDirectory(rendezvous);
        var host = ReadHost();
        var port = ReadPort();
        var name = ReadClientName(role == "drop-a" ? "harness-phase-drop-a" : "harness-phase-drop-b");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));

        GD.Print($"CLIENT_CONNECT host={host} port={port} role={role} name={name}");
        using var channel = await ConnectAsync(host, port, timeout.Token);
        var joinAck = await JoinAsync(channel, name, timeout.Token);
        var playerId = joinAck.PlayerId!.Value;
        GD.Print($"CLIENT_JOIN_ACK playerId={playerId} name={name}");
        await WriteRendezvousFileAsync(JoinedPath(rendezvous, role), $"playerId={playerId}\nname={name}\n", timeout.Token);
        await WaitForFileAsync(JoinedPath(rendezvous, "drop-a"), timeout.Token);
        await WaitForFileAsync(JoinedPath(rendezvous, "drop-b"), timeout.Token);
        await SetReadyAsync(channel, ready: true, timeout.Token);
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.ready"), "ok", timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "drop-a.ready"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "drop-b.ready"), timeout.Token);

        await WaitUntilPhaseAsync(channel, MatchPhases.RoundLive, timeout.Token);
        var sides = await RequestSidesAsync(channel, timeout.Token);
        var side = SideOf(sides, playerId);
        GD.Print($"CLIENT_MATCH_START playerId={playerId} side={side}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.started"), side, timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "drop-a.started"), timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, "drop-b.started"), timeout.Token);

        if (role == "drop-a")
        {
            GD.Print($"CLIENT_DISCONNECT role=drop-a playerId={playerId} side={side}");
            return;
        }

        await WaitForFileAsync(Path.Combine(rendezvous, "drop-a.left"), timeout.Token);
        var remaining = await WaitUntilPlayerCountAsync(channel, expectedCount: 1, timeout.Token);
        var remainingSide = SideOf(remaining, playerId);
        if (remainingSide != side)
        {
            throw new InvalidOperationException($"Remaining player {playerId} was reassigned after disconnect");
        }

        var phase = await RequestPhaseAsync(channel, timeout.Token);
        if (!MatchPhases.IsMatchInProgress(phase.Phase ?? ""))
        {
            throw new InvalidOperationException($"Match ended after a post-start disconnect; phase={phase.Phase}");
        }

        await channel.SendAsync(new ProtocolMessage { Type = MessageTypes.Combat }, timeout.Token);
        var combat = await channel.ReceiveAsync(timeout.Token);
        if (combat.RoundEndCause != RoundEndOrder.Elimination || combat.Side != side)
        {
            throw new InvalidOperationException($"An emptied side did not lose by elimination: cause={combat.RoundEndCause} winner={combat.Side}");
        }

        GD.Print($"CLIENT_SHORT_HANDED count={remaining.Players!.Count} phase={phase.Phase} side={remainingSide} cause={combat.RoundEndCause}");
        await PingAsync(channel, "harness-drop-b", timeout.Token);
        GD.Print($"CLIENT_PONG id=harness-drop-b playerId={playerId}");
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

    private static async Task<ProtocolMessage> SetReadyAsync(LineChannel channel, bool ready, CancellationToken cancellationToken)
    {
        await channel.SendAsync(
            new ProtocolMessage { Type = ready ? MessageTypes.Ready : MessageTypes.Unready },
            cancellationToken);
        var reply = await channel.ReceiveAsync(cancellationToken);
        if (reply.Type != MessageTypes.LobbyState || reply.Players is null || string.IsNullOrWhiteSpace(reply.Phase))
        {
            throw new InvalidOperationException($"Expected lobby_state after ready change, got type={reply.Type} error={reply.Error}");
        }

        return reply;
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

    private static async Task<ProtocolMessage> RequestTimerAsync(LineChannel channel, CancellationToken cancellationToken)
    {
        await channel.SendAsync(new ProtocolMessage { Type = MessageTypes.Timer }, cancellationToken);
        var reply = await channel.ReceiveAsync(cancellationToken);
        if (reply.Type != MessageTypes.Timer || reply.Timer is null)
        {
            throw new InvalidOperationException($"Expected timer, got type={reply.Type} error={reply.Error}");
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

    private static async Task<ProtocolMessage> RequestScoreAsync(LineChannel channel, CancellationToken cancellationToken)
    {
        await channel.SendAsync(new ProtocolMessage { Type = MessageTypes.Score }, cancellationToken);
        var reply = await channel.ReceiveAsync(cancellationToken);
        if (reply.Type != MessageTypes.Score || reply.ConquerScore is null || reply.ProtectScore is null)
        {
            throw new InvalidOperationException($"Expected score, got type={reply.Type} error={reply.Error}");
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

    private static async Task<ProtocolMessage> WaitUntilPhaseAsync(
        LineChannel channel,
        string expected,
        CancellationToken cancellationToken)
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

            await Task.Delay(PollMs, cancellationToken);
        }
    }

    private static async Task<ProtocolMessage> WaitUntilRoundLiveAsync(
        LineChannel channel,
        int expectedRound,
        CancellationToken cancellationToken)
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
                return phase;
            }

            await Task.Delay(PollMs, cancellationToken);
        }
    }

    private static async Task<ProtocolMessage> WaitUntilScoreTotalAsync(
        LineChannel channel,
        int expectedTotal,
        CancellationToken cancellationToken)
    {
        var lastPing = DateTime.UtcNow;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (DateTime.UtcNow - lastPing > TimeSpan.FromSeconds(15))
            {
                await PingAsync(channel, $"wait-score-{expectedTotal}", cancellationToken);
                lastPing = DateTime.UtcNow;
            }

            var score = await RequestScoreAsync(channel, cancellationToken);
            var total = (score.ConquerScore ?? 0) + (score.ProtectScore ?? 0);
            if (total >= expectedTotal)
            {
                return score;
            }

            await Task.Delay(PollMs, cancellationToken);
        }
    }

    private static async Task<ProtocolMessage> WaitUntilPlayerCountAsync(
        LineChannel channel,
        int expectedCount,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sides = await RequestSidesAsync(channel, cancellationToken);
            if (sides.Players!.Count == expectedCount)
            {
                return sides;
            }

            await Task.Delay(PollMs, cancellationToken);
        }
    }

    private static void AssertCanFight(ProtocolMessage phase, bool expected)
    {
        if (phase.CanFight != expected)
        {
            throw new InvalidOperationException($"Expected canFight={expected} in phase {phase.Phase}, got {phase.CanFight}");
        }
    }

    private static void AssertTimerNear(ProtocolMessage timer, int expected)
    {
        var value = timer.Timer ?? -1;
        var slack = ClockScale > 1 ? Math.Max(2, (int)Math.Ceiling(ClockScale * 0.5)) : 2;
        if (value > expected || value < expected - slack)
        {
            throw new InvalidOperationException($"Expected timer near {expected}, got {value}");
        }
    }

    private static void AssertScore(ProtocolMessage score, int conquer, int protect)
    {
        if (score.ConquerScore != conquer || score.ProtectScore != protect)
        {
            throw new InvalidOperationException(
                $"Expected score conquer={conquer} protect={protect}, got conquer={score.ConquerScore} protect={score.ProtectScore}");
        }
    }

    private static void AssertReady(ProtocolMessage lobby, int playerId, bool expected)
    {
        var player = lobby.Players!.Single(entry => entry.PlayerId == playerId);
        if (player.Ready != expected)
        {
            throw new InvalidOperationException($"Expected player {playerId} ready={expected}, got ready={player.Ready}");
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
            await Task.Delay(PollMs, cancellationToken);
        }
    }

    private static async Task WaitForFileWithPingAsync(
        LineChannel channel,
        string path,
        CancellationToken cancellationToken)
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

            await Task.Delay(PollMs, cancellationToken);
        }
    }

    private static int ReadScale(string name)
    {
        var raw = System.Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return 1;
        }

        if (!int.TryParse(raw, out var scale) || scale < 1)
        {
            throw new InvalidOperationException($"Invalid {name}: {raw}");
        }

        return scale;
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
            throw new InvalidOperationException($"{name} is required for the phase harness");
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
