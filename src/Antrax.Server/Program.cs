using System.Net;
using Antrax.Protocol;
using Antrax.Rpc;
using Antrax.Server;

var host = Environment.GetEnvironmentVariable("ANTRAX_HOST") ?? ProtocolDefaults.Host;
var port = ReadPort();
var bindAddress = IPAddress.Parse(host == "localhost" ? "127.0.0.1" : host);
var joinCode = ReadJoinCode(bindAddress);

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, args) =>
{
    args.Cancel = true;
    cts.Cancel();
};

var clock = ServerClock.FromEnvironment();
if (clock.IsScaled)
{
    Console.WriteLine($"HARNESS_CLOCK phaseScale={clock.PhaseScale} idleScale={clock.IdleScale}");
}

using var identity = RpcServerIdentity.Create();
Console.WriteLine($"SERVER_FINGERPRINT {identity.FingerprintHex}");
var listener = UdpMessageTransport.Listen(bindAddress, port, identity);
Console.WriteLine($"SERVER_READY host={bindAddress} port={port}");
Console.Out.Flush();

var playerIds = new PlayerIds();
var session = new GameSession(clock);
var joinedClients = new JoinedClients();
_ = Task.Run(() => RunPhaseClockAsync(session, cts.Token), cts.Token);
_ = Task.Run(() => RunArenaClockAsync(session, joinedClients, cts.Token), cts.Token);
try
{
    while (!cts.IsCancellationRequested)
    {
        IMessageChannel channel;
        try
        {
            channel = await listener.AcceptAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            break;
        }

        _ = Task.Run(() => HandleClientAsync(channel, session, joinedClients, joinCode, playerIds, cts.Token), cts.Token);
    }
}
catch (OperationCanceledException)
{
}
finally
{
    listener.StopListening();
    listener.Dispose();
    Console.WriteLine("SERVER_STOPPED");
}

static int ReadPort()
{
    var raw = Environment.GetEnvironmentVariable("ANTRAX_PORT");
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

static string? ReadJoinCode(IPAddress bindAddress)
{
    var raw = Environment.GetEnvironmentVariable("ANTRAX_JOIN_CODE");
    var trimmed = raw?.Trim();
    if (string.IsNullOrEmpty(trimmed))
    {
        if (!IPAddress.IsLoopback(bindAddress))
        {
            Console.Error.WriteLine("ANTRAX_JOIN_CODE is required when the server is bound beyond loopback");
            Environment.Exit(1);
        }

        return null;
    }

    if (trimmed.Length < 8)
    {
        Console.Error.WriteLine("ANTRAX_JOIN_CODE must be at least 8 characters");
        Environment.Exit(1);
    }

    return trimmed;
}

static async Task RunPhaseClockAsync(GameSession session, CancellationToken cancellationToken)
{
    var lastPhase = "";
    var lastRound = -1;
    try
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var now = session.Clock.PhaseNow();
            session.Advance(now);
            var snapshot = session.PhaseSnapshot();
            if (snapshot.Phase != lastPhase || snapshot.Round != lastRound)
            {
                var score = session.ScoreSnapshot();
                Console.WriteLine(
                    $"PHASE phase={snapshot.Phase} round={snapshot.Round} canFight={snapshot.CanFight} conquerScore={score.ConquerScore} protectScore={score.ProtectScore} winner={snapshot.LastRoundWinner ?? "-"} cause={snapshot.LastRoundEndCause ?? "-"}");
                if (snapshot.Phase == MatchPhases.MatchEnd)
                {
                    Console.WriteLine($"MATCH_END conquerScore={score.ConquerScore} protectScore={score.ProtectScore}");
                }

                if (snapshot.Phase == MatchPhases.Lobby && lastPhase == MatchPhases.ReturnToLobby)
                {
                    Console.WriteLine("RETURN_LOBBY");
                }

                if (snapshot.LastRoundEndCause == RoundEndOrder.Timer && snapshot.Phase == MatchPhases.RoundEnd)
                {
                    Console.WriteLine($"ROUND_END winner={snapshot.LastRoundWinner} cause=timer");
                }

                lastPhase = snapshot.Phase;
                lastRound = snapshot.Round;
                Console.Out.Flush();
            }

            await Task.Delay(100, cancellationToken).ConfigureAwait(false);
        }
    }
    catch (OperationCanceledException)
    {
        // Server is shutting down.
    }
}

static async Task RunArenaClockAsync(GameSession session, JoinedClients joinedClients, CancellationToken cancellationToken)
{
    try
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            session.TickArena(DateTime.UtcNow);
            await joinedClients.PushMatchSnapshotsAsync(session, cancellationToken).ConfigureAwait(false);
            await Task.Delay(20, cancellationToken).ConfigureAwait(false);
        }
    }
    catch (OperationCanceledException)
    {
        // Server is shutting down.
    }
}

static async Task HandleClientAsync(
    IMessageChannel channel,
    GameSession session,
    JoinedClients joinedClients,
    string? joinCode,
    PlayerIds playerIds,
    CancellationToken cancellationToken)
{
    var playerId = 0;
    var remote = channel.RemoteEndPoint;
    Console.WriteLine($"CLIENT_CONNECTED playerId={playerId} remote={remote}");
    Console.Out.Flush();

    using var owned = channel;
    var joined = false;
    var lastActivity = DateTime.UtcNow;

    try
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var idleLeft = session.Clock.IdleTimeout(ProtocolDefaults.IdleTimeoutSeconds) - (DateTime.UtcNow - lastActivity);
            if (idleLeft <= TimeSpan.Zero)
            {
                Console.WriteLine($"IDLE_TIMEOUT playerId={playerId}");
                Console.Out.Flush();
                break;
            }

            ProtocolMessage message;
            using (var idleCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                idleCts.CancelAfter(idleLeft);
                try
                {
                    message = await channel.ReceiveAsync(idleCts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    Console.WriteLine($"IDLE_TIMEOUT playerId={playerId}");
                    Console.Out.Flush();
                    break;
                }
            }

            lastActivity = DateTime.UtcNow;

            if (message.JoinCode is not null && message.Type != MessageTypes.Join)
            {
                await SendErrorAsync(channel, "joinCode is only allowed on join", cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (message.ReconnectToken is not null && message.Type != MessageTypes.Join)
            {
                await SendErrorAsync(channel, "reconnectToken is only allowed on join", cancellationToken).ConfigureAwait(false);
                continue;
            }

            switch (message.Type)
            {
                case MessageTypes.Join:
                    if (TryRejectClientControl(message, out var joinControlError))
                    {
                        await SendErrorAsync(channel, joinControlError, cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    if (joinCode is not null && !JoinCodeMatches(joinCode, message.JoinCode))
                    {
                        await SendErrorAsync(channel, "invalid join code", cancellationToken).ConfigureAwait(false);
                        await channel.FlushAsync(cancellationToken).ConfigureAwait(false);
                        Console.WriteLine($"JOIN_REFUSED playerId={playerId} reason=join-code count={session.Count}");
                        Console.Out.Flush();
                        return;
                    }

                    var name = message.Name ?? "";
                    var joinAttempt = JoinAttempt.AlreadyJoined;
                    var candidateId = 0;
                    var reconnected = playerIds.TryReconnect(session, message.ReconnectToken, out candidateId, out joinAttempt);
                    if (reconnected && joinAttempt == JoinAttempt.AlreadyJoined)
                    {
                        await SendErrorAsync(channel, "already connected", cancellationToken).ConfigureAwait(false);
                        Console.WriteLine($"JOIN_REFUSED playerId={playerId} reason=connected count={session.Count}");
                        Console.Out.Flush();
                        break;
                    }

                    if (!reconnected)
                    {
                        playerIds.TryJoin(session, name, out candidateId, out joinAttempt);
                    }

                    if (joinAttempt == JoinAttempt.Full)
                    {
                        await SendErrorAsync(channel, "lobby is full", cancellationToken).ConfigureAwait(false);
                        Console.WriteLine($"JOIN_REFUSED playerId={playerId} reason=full count={session.Count}");
                        Console.Out.Flush();
                        break;
                    }

                    if (joinAttempt == JoinAttempt.NameTaken)
                    {
                        await SendErrorAsync(channel, "name already in use", cancellationToken).ConfigureAwait(false);
                        Console.WriteLine($"JOIN_REFUSED playerId={playerId} reason=name count={session.Count}");
                        Console.Out.Flush();
                        break;
                    }

                    playerId = candidateId;
                    joined = true;
                    joinedClients.Add(playerId, channel);
                    var ackName = session.Snapshot().Single(player => player.PlayerId == playerId).Name;
                    await channel.SendAsync(
                        new ProtocolMessage
                        {
                            Type = MessageTypes.JoinAck,
                            Ok = true,
                            PlayerId = playerId,
                            Name = ackName,
                            ReconnectToken = session.TokenOf(playerId),
                        },
                        cancellationToken).ConfigureAwait(false);
                    Console.WriteLine($"JOIN_ACK playerId={playerId} name={ackName} count={session.Count}");
                    var afterJoin = session.LobbySnapshot();
                    if (afterJoin.Phase == LobbyPhases.Started)
                    {
                        var latePlayer = afterJoin.Players.Single(player => player.PlayerId == playerId);
                        var conquer = afterJoin.Players.Count(player => player.Side == LobbySides.Conquer);
                        var protect = afterJoin.Players.Count(player => player.Side == LobbySides.Protect);
                        if (reconnected)
                        {
                            Console.WriteLine(
                                $"RECONNECT playerId={playerId} side={latePlayer.Side} count={afterJoin.Players.Count} canPlay={latePlayer.CanPlay}");
                        }
                        else
                        {
                            Console.WriteLine(
                                $"LATE_JOIN playerId={playerId} side={latePlayer.Side} count={afterJoin.Players.Count} conquer={conquer} protect={protect} canPlay={latePlayer.CanPlay}");
                        }
                    }

                    Console.Out.Flush();
                    break;

                case MessageTypes.Ping:
                    if (!joined)
                    {
                        await SendJoinRequiredAsync(channel, "ping", cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    if (TryRejectClientControl(message, out var pingControlError))
                    {
                        await SendErrorAsync(channel, pingControlError, cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    await channel.SendAsync(
                        new ProtocolMessage
                        {
                            Type = MessageTypes.Pong,
                            Id = message.Id,
                            PlayerId = playerId,
                        },
                        cancellationToken).ConfigureAwait(false);
                    Console.WriteLine($"PONG playerId={playerId} id={message.Id}");
                    Console.Out.Flush();
                    break;

                case MessageTypes.Session:
                    if (!joined)
                    {
                        await SendJoinRequiredAsync(channel, "session", cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    if (message.Players is not null)
                    {
                        await SendErrorAsync(channel, "client cannot set session membership", cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    if (TryRejectClientControl(message, out var sessionControlError))
                    {
                        await SendErrorAsync(channel, sessionControlError, cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    var players = session.Snapshot();
                    await channel.SendAsync(
                        new ProtocolMessage
                        {
                            Type = MessageTypes.SessionState,
                            Players = players,
                        },
                        cancellationToken).ConfigureAwait(false);
                    Console.WriteLine($"SESSION_STATE playerId={playerId} count={players.Count}");
                    Console.Out.Flush();
                    break;

                case MessageTypes.Ready:
                case MessageTypes.Unready:
                    if (!joined)
                    {
                        await SendJoinRequiredAsync(channel, message.Type, cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    if (message.Players is not null)
                    {
                        await SendErrorAsync(channel, "client cannot set session membership", cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    if (TryRejectClientControl(message, out var readyControlError))
                    {
                        await SendErrorAsync(channel, readyControlError, cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    var wantReady = message.Type == MessageTypes.Ready;
                    if (!session.TrySetReady(playerId, wantReady, out var readyError, out var started))
                    {
                        await SendErrorAsync(channel, readyError ?? "ready rejected", cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    var afterReady = session.LobbySnapshot();
                    await SendLobbyStateAsync(channel, afterReady, cancellationToken).ConfigureAwait(false);
                    Console.WriteLine(
                        $"LOBBY_READY playerId={playerId} ready={wantReady} phase={afterReady.Phase} count={afterReady.Players.Count}");
                    if (started)
                    {
                        LogMatchStart(afterReady);
                    }

                    Console.Out.Flush();
                    break;

                case MessageTypes.Lobby:
                    if (!joined)
                    {
                        await SendJoinRequiredAsync(channel, "lobby", cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    if (message.Players is not null)
                    {
                        await SendErrorAsync(channel, "client cannot set session membership", cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    if (TryRejectClientControl(message, out var lobbyControlError))
                    {
                        await SendErrorAsync(channel, lobbyControlError, cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    var lobby = session.LobbySnapshot();
                    await SendLobbyStateAsync(channel, lobby, cancellationToken).ConfigureAwait(false);
                    Console.WriteLine($"LOBBY_STATE playerId={playerId} phase={lobby.Phase} count={lobby.Players.Count}");
                    Console.Out.Flush();
                    break;

                case MessageTypes.Phase:
                    if (!await TryBeginJoinedQueryAsync(channel, joined, message, "phase", cancellationToken).ConfigureAwait(false))
                    {
                        break;
                    }

                    var phase = session.PhaseSnapshot();
                    await channel.SendAsync(
                        new ProtocolMessage
                        {
                            Type = MessageTypes.Phase,
                            Phase = phase.Phase,
                            CanFight = phase.CanFight,
                            Round = phase.Round,
                            Side = phase.LastRoundWinner,
                        },
                        cancellationToken).ConfigureAwait(false);
                    Console.WriteLine($"PHASE_STATE playerId={playerId} phase={phase.Phase} round={phase.Round} canFight={phase.CanFight}");
                    Console.Out.Flush();
                    break;

                case MessageTypes.Timer:
                    if (!await TryBeginJoinedQueryAsync(channel, joined, message, "timer", cancellationToken).ConfigureAwait(false))
                    {
                        break;
                    }

                    var remaining = session.RemainingSeconds(session.Clock.PhaseNow());
                    await channel.SendAsync(
                        new ProtocolMessage
                        {
                            Type = MessageTypes.Timer,
                            Timer = remaining,
                        },
                        cancellationToken).ConfigureAwait(false);
                    Console.WriteLine($"TIMER_STATE playerId={playerId} timer={remaining}");
                    Console.Out.Flush();
                    break;

                case MessageTypes.Sides:
                    if (!await TryBeginJoinedQueryAsync(channel, joined, message, "sides", cancellationToken).ConfigureAwait(false))
                    {
                        break;
                    }

                    var sides = session.SidesSnapshot();
                    await channel.SendAsync(
                        new ProtocolMessage
                        {
                            Type = MessageTypes.Sides,
                            Players = sides.Players,
                            Swapped = sides.Swapped,
                        },
                        cancellationToken).ConfigureAwait(false);
                    Console.WriteLine($"SIDES_STATE playerId={playerId} swapped={sides.Swapped} count={sides.Players.Count}");
                    Console.Out.Flush();
                    break;

                case MessageTypes.Score:
                    if (!await TryBeginJoinedQueryAsync(channel, joined, message, "score", cancellationToken).ConfigureAwait(false))
                    {
                        break;
                    }

                    var score = session.ScoreSnapshot();
                    await channel.SendAsync(
                        new ProtocolMessage
                        {
                            Type = MessageTypes.Score,
                            ConquerScore = score.ConquerScore,
                            ProtectScore = score.ProtectScore,
                        },
                        cancellationToken).ConfigureAwait(false);
                    Console.WriteLine($"SCORE_STATE playerId={playerId} conquerScore={score.ConquerScore} protectScore={score.ProtectScore}");
                    Console.Out.Flush();
                    break;

                case MessageTypes.Move:
                    if (!joined)
                    {
                        await SendJoinRequiredAsync(channel, "move", cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    if (TryRejectArenaMutation(message, allowMove: true, allowAim: false, out var moveReject))
                    {
                        await SendErrorAsync(channel, moveReject, cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    if (!session.TryMove(
                            playerId,
                            message.W == true,
                            message.A == true,
                            message.S == true,
                            message.D == true,
                            out var moveError))
                    {
                        await SendErrorAsync(channel, moveError, cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    Console.WriteLine($"MOVE playerId={playerId} w={message.W == true} a={message.A == true} s={message.S == true} d={message.D == true}");
                    Console.Out.Flush();
                    break;

                case MessageTypes.Aim:
                    if (!joined)
                    {
                        await SendJoinRequiredAsync(channel, "aim", cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    if (TryRejectArenaMutation(message, allowMove: false, allowAim: true, out var aimReject))
                    {
                        await SendErrorAsync(channel, aimReject, cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    if (message.AimX is null || message.AimY is null)
                    {
                        await SendErrorAsync(channel, "aim requires mouse aim", cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    if (!session.TryAim(playerId, message.AimX.Value, message.AimY.Value, out var aimError))
                    {
                        await SendErrorAsync(channel, aimError, cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    Console.WriteLine($"AIM playerId={playerId} aimX={message.AimX} aimY={message.AimY}");
                    Console.Out.Flush();
                    break;

                case MessageTypes.Arena:
                    if (!joined)
                    {
                        await SendJoinRequiredAsync(channel, "arena", cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    if (TryRejectArenaMutation(message, allowMove: false, allowAim: false, out var arenaReject))
                    {
                        await SendErrorAsync(channel, arenaReject, cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    await channel.SendAsync(SnapshotMessages.Arena(session, push: false), cancellationToken).ConfigureAwait(false);
                    var arena = session.ArenaSnapshot();
                    Console.WriteLine($"ARENA_STATE playerId={playerId} phase={arena.Phase} count={arena.Players.Count}");
                    Console.Out.Flush();
                    break;

                case MessageTypes.Character:
                case MessageTypes.Attack:
                case MessageTypes.Skill:
                case MessageTypes.Combat:
                    if (!joined)
                    {
                        await SendJoinRequiredAsync(channel, message.Type, cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    if (TryRejectArenaMutation(message, allowMove: false, allowAim: message.Type is MessageTypes.Attack or MessageTypes.Skill, out var combatReject))
                    {
                        await SendErrorAsync(channel, combatReject, cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    var accepted = message.Type switch
                    {
                        MessageTypes.Character => session.TryPickCharacter(playerId, message.Character, out combatReject),
                        MessageTypes.Attack => session.TryAttack(playerId, message.AimX, message.AimY, out combatReject),
                        MessageTypes.Skill => session.TrySkill(playerId, message.Slot, message.AimX, message.AimY, message.Held, out combatReject),
                        _ => true,
                    };
                    if (!accepted)
                    {
                        await SendErrorAsync(channel, combatReject, cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    await channel.SendAsync(SnapshotMessages.Combat(session, push: false), cancellationToken).ConfigureAwait(false);
                    if (message.Type != MessageTypes.Combat)
                    {
                        Console.WriteLine($"COMBAT_INTENT playerId={playerId} type={message.Type} character={message.Character ?? "-"} slot={message.Slot ?? "-"}");
                        Console.Out.Flush();
                    }

                    break;

                case MessageTypes.CyberCredits:
                case MessageTypes.Items:
                    if (!joined)
                    {
                        await SendJoinRequiredAsync(channel, message.Type, cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    if (TryRejectArenaMutation(message, allowMove: false, allowAim: false, out var storeQueryReject)
                        || TryRejectStoreMutation(message, purchase: false, out storeQueryReject))
                    {
                        await SendErrorAsync(channel, storeQueryReject, cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    var storeView = session.StoreSnapshot(playerId, itemsMessage: message.Type == MessageTypes.Items);
                    if (storeView.Type == MessageTypes.Error)
                    {
                        await SendErrorAsync(channel, storeView.Error ?? "join required before items", cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    storeView.Type = message.Type;
                    await channel.SendAsync(storeView, cancellationToken).ConfigureAwait(false);
                    break;

                case MessageTypes.Purchases:
                    if (!joined)
                    {
                        await SendJoinRequiredAsync(channel, "purchases", cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    if (TryRejectArenaMutation(message, allowMove: false, allowAim: false, out var purchaseReject)
                        || TryRejectStoreMutation(message, purchase: true, out purchaseReject))
                    {
                        await SendErrorAsync(channel, purchaseReject, cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    if (!session.TryPurchase(playerId, message.Purchase, message.Item, message.TargetId, out var purchaseError))
                    {
                        await SendErrorAsync(channel, purchaseError, cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    var afterPurchase = session.StoreSnapshot(playerId, itemsMessage: true);
                    afterPurchase.Type = MessageTypes.Purchases;
                    await channel.SendAsync(afterPurchase, cancellationToken).ConfigureAwait(false);
                    Console.WriteLine($"PURCHASE playerId={playerId} action={message.Purchase} item={message.Item} target={message.TargetId?.ToString() ?? "-"} credits={afterPurchase.CyberCredits}");
                    Console.Out.Flush();
                    break;

                case MessageTypes.Bomb:
                case MessageTypes.BombThrow:
                case MessageTypes.BombPlant:
                case MessageTypes.BombDefuse:
                    if (!joined)
                    {
                        await SendJoinRequiredAsync(channel, message.Type, cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    if (TryRejectArenaMutation(message, allowMove: false, allowAim: false, out var bombReject))
                    {
                        await SendErrorAsync(channel, bombReject, cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    var bombAccepted = message.Type switch
                    {
                        MessageTypes.BombThrow => session.TryThrowBomb(playerId, out bombReject),
                        MessageTypes.BombPlant => session.TryHoldBomb(playerId, BombActions.Plant, message.Held, out bombReject),
                        MessageTypes.BombDefuse => session.TryHoldBomb(playerId, BombActions.Defuse, message.Held, out bombReject),
                        _ => true,
                    };
                    if (!bombAccepted)
                    {
                        await SendErrorAsync(channel, bombReject, cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    var bomb = SnapshotMessages.Bomb(session, push: false);
                    await channel.SendAsync(bomb, cancellationToken).ConfigureAwait(false);
                    if (message.Type != MessageTypes.Bomb)
                    {
                        Console.WriteLine($"BOMB_INTENT playerId={playerId} type={message.Type} held={message.Held?.ToString() ?? "-"} state={bomb.BombState} action={bomb.BombAction}");
                        Console.Out.Flush();
                    }

                    break;

                default:
                    await SendErrorAsync(channel, $"unknown type '{message.Type}'", cancellationToken).ConfigureAwait(false);
                    break;
            }
        }
    }
    catch (OperationCanceledException)
    {
        // Server is shutting down.
    }
    catch (IOException)
    {
        Console.WriteLine($"CLIENT_DISCONNECTED playerId={playerId}");
        Console.Out.Flush();
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"CLIENT_ERROR playerId={playerId} error={ex.Message}");
    }
    finally
    {
        if (joined)
        {
            joinedClients.Remove(playerId);
            var startedOnLeave = session.Remove(playerId);
            if (session.IsReserved(playerId))
            {
                Console.WriteLine($"SESSION_HOLD playerId={playerId} count={session.Count}");
            }

            Console.WriteLine($"SESSION_LEAVE playerId={playerId} count={session.Count}");
            if (startedOnLeave)
            {
                LogMatchStart(session.LobbySnapshot());
            }

            Console.Out.Flush();
        }
    }
}

static async Task<bool> TryBeginJoinedQueryAsync(
    IMessageChannel channel,
    bool joined,
    ProtocolMessage message,
    string action,
    CancellationToken cancellationToken)
{
    if (!joined)
    {
        await SendJoinRequiredAsync(channel, action, cancellationToken).ConfigureAwait(false);
        return false;
    }

    if (message.Players is not null)
    {
        await SendErrorAsync(channel, "client cannot set session membership", cancellationToken).ConfigureAwait(false);
        return false;
    }

    if (TryRejectClientControl(message, out var error))
    {
        await SendErrorAsync(channel, error, cancellationToken).ConfigureAwait(false);
        return false;
    }

    return true;
}

static bool TryRejectClientControl(ProtocolMessage message, out string error)
{
    if (message.PlayerId is not null)
    {
        error = "client cannot choose playerId";
        return true;
    }

    if (message.Side is not null)
    {
        error = "client cannot choose side";
        return true;
    }

    if (message.Ready is not null)
    {
        error = "client cannot set ready state on this message";
        return true;
    }

    if (message.Phase is not null)
    {
        error = "client cannot set lobby phase";
        return true;
    }

    if (message.Timer is not null)
    {
        error = "client cannot set timer";
        return true;
    }

    if (message.ConquerScore is not null || message.ProtectScore is not null)
    {
        error = "client cannot set score";
        return true;
    }

    if (message.CanFight is not null)
    {
        error = "client cannot set fight permission";
        return true;
    }

    if (message.Round is not null)
    {
        error = "client cannot set round";
        return true;
    }

    if (message.Swapped is not null)
    {
        error = "client cannot set side swap";
        return true;
    }

    if (TryRejectArenaMutation(message, allowMove: false, allowAim: false, out error))
    {
        return true;
    }

    error = "";
    return false;
}

static bool TryRejectArenaMutation(ProtocolMessage message, bool allowMove, bool allowAim, out string error)
{
    if (message.PlayerId is not null)
    {
        error = "client cannot choose playerId";
        return true;
    }

    if (message.Side is not null)
    {
        error = "client cannot choose side";
        return true;
    }

    if (message.X is not null || message.Y is not null)
    {
        error = "client cannot set position";
        return true;
    }

    if (message.OnMap is not null)
    {
        error = "client cannot set who is on the map";
        return true;
    }

    if (message.Players is not null)
    {
        error = "client cannot set session membership";
        return true;
    }

    if (!allowMove && (message.W is not null || message.A is not null || message.S is not null || message.D is not null))
    {
        error = "client cannot send movement intent on this message";
        return true;
    }

    if (!allowAim && (message.AimX is not null || message.AimY is not null))
    {
        error = "client cannot set aim on this message";
        return true;
    }

    if (message.Health is not null
        || message.MaxHealth is not null
        || message.Alive is not null
        || message.Cooldown is not null
        || message.AttackCount is not null
        || message.Damage is not null
        || message.Projectiles is not null
        || message.RoundEndCause is not null)
    {
        error = "client cannot set combat state";
        return true;
    }

    if (message.BombState is not null
        || message.CarrierId is not null
        || message.SiteId is not null
        || message.BombAction is not null
        || message.ActorId is not null
        || message.ProgressMs is not null
        || message.SecureMs is not null)
    {
        error = "client cannot set bomb state";
        return true;
    }

    if (message.Held is not null && message.Type is not (MessageTypes.BombPlant or MessageTypes.BombDefuse or MessageTypes.Skill))
    {
        error = "client cannot send a hold on this message";
        return true;
    }

    if (message.Character is not null && message.Type != MessageTypes.Character)
    {
        error = "client cannot pick a character on this message";
        return true;
    }

    if (message.Slot is not null && message.Type != MessageTypes.Skill)
    {
        error = "client cannot send a skill slot on this message";
        return true;
    }

    if (TryRejectStoreMutation(message, purchase: message.Type == MessageTypes.Purchases, out error))
    {
        return true;
    }

    if (message.Phase is not null
        || message.Timer is not null
        || message.ConquerScore is not null
        || message.ProtectScore is not null
        || message.CanFight is not null
        || message.Round is not null
        || message.Swapped is not null
        || message.Ready is not null)
    {
        error = "client cannot set match state";
        return true;
    }

    error = "";
    return false;
}

static bool TryRejectStoreMutation(ProtocolMessage message, bool purchase, out string error)
{
    if (message.CyberCredits is not null
        || message.SaveCredits is not null
        || message.SaveBonus is not null
        || message.CanBuy is not null
        || message.ItemSlots is not null
        || message.Catalog is not null
        || message.StorePlayers is not null)
    {
        error = "client cannot set store state";
        return true;
    }

    if (!purchase && (message.Purchase is not null || message.Item is not null || message.TargetId is not null))
    {
        error = "client cannot send a purchase on this message";
        return true;
    }

    error = "";
    return false;
}

static Task SendLobbyStateAsync(IMessageChannel channel, LobbySnapshot lobby, CancellationToken cancellationToken)
{
    return channel.SendAsync(
        new ProtocolMessage
        {
            Type = MessageTypes.LobbyState,
            Phase = lobby.Phase,
            Players = lobby.Players,
        },
        cancellationToken);
}

static void LogMatchStart(LobbySnapshot lobby)
{
    var conquer = lobby.Players.Count(player => player.Side == LobbySides.Conquer);
    var protect = lobby.Players.Count(player => player.Side == LobbySides.Protect);
    Console.WriteLine($"MATCH_START count={lobby.Players.Count} conquer={conquer} protect={protect}");
}

static Task SendJoinRequiredAsync(IMessageChannel channel, string action, CancellationToken cancellationToken)
{
    return SendErrorAsync(channel, $"join required before {action}", cancellationToken);
}

static Task SendErrorAsync(IMessageChannel channel, string error, CancellationToken cancellationToken)
{
    return channel.SendAsync(
        new ProtocolMessage
        {
            Type = MessageTypes.Error,
            Error = error,
        },
        cancellationToken);
}

static bool JoinCodeMatches(string expected, string? offered)
{
    var trimmed = offered?.Trim() ?? "";
    var expectedBytes = System.Text.Encoding.UTF8.GetBytes(expected);
    var offeredBytes = System.Text.Encoding.UTF8.GetBytes(trimmed);
    var expectedHash = System.Security.Cryptography.SHA256.HashData(expectedBytes);
    var offeredHash = System.Security.Cryptography.SHA256.HashData(offeredBytes);
    return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(expectedHash, offeredHash);
}
