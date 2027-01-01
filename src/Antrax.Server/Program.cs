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

RpcServerIdentity identity;
try
{
    identity = RpcServerIdentity.LoadOrCreate();
}
catch (InvalidDataException ex)
{
    Console.Error.WriteLine(ex.Message);
    Environment.Exit(1);
    return;
}

using (identity)
{
    Console.WriteLine($"SERVER_FINGERPRINT {identity.FingerprintHex}");
    Console.WriteLine($"SERVER_BUILD {RpcBuildId.Current}");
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
    var context = new ClientMessageContext
    {
        Channel = channel,
        Session = session,
        JoinedClients = joinedClients,
        PlayerIds = playerIds,
        CancellationToken = cancellationToken,
        JoinCode = joinCode,
    };
    var remote = channel.RemoteEndPoint;
    Console.WriteLine($"CLIENT_CONNECTED playerId={context.PlayerId} remote={remote}");
    Console.Out.Flush();

    using var owned = channel;
    var lastActivity = DateTime.UtcNow;

    try
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var idleLeft = session.Clock.IdleTimeout(ProtocolDefaults.IdleTimeoutSeconds) - (DateTime.UtcNow - lastActivity);
            if (idleLeft <= TimeSpan.Zero)
            {
                Console.WriteLine($"IDLE_TIMEOUT playerId={context.PlayerId}");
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
                    Console.WriteLine($"IDLE_TIMEOUT playerId={context.PlayerId}");
                    Console.Out.Flush();
                    break;
                }
            }

            lastActivity = DateTime.UtcNow;
            if (await ClientMessages.DispatchAsync(context, message).ConfigureAwait(false))
            {
                return;
            }
        }
    }
    catch (OperationCanceledException)
    {
        // Server is shutting down.
    }
    catch (IOException)
    {
        Console.WriteLine($"CLIENT_DISCONNECTED playerId={context.PlayerId}");
        Console.Out.Flush();
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"CLIENT_ERROR playerId={context.PlayerId} error={ex.Message}");
    }
    finally
    {
        if (context.Joined)
        {
            joinedClients.Remove(context.PlayerId);
            var startedOnLeave = session.Remove(context.PlayerId);
            if (session.IsReserved(context.PlayerId))
            {
                Console.WriteLine($"SESSION_HOLD playerId={context.PlayerId} count={session.Count}");
            }

            Console.WriteLine($"SESSION_LEAVE playerId={context.PlayerId} count={session.Count}");
            if (startedOnLeave)
            {
                ClientMessages.LogMatchStart(session.LobbySnapshot());
            }

            Console.Out.Flush();
        }
    }
}
