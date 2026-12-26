using System.Net;
using System.Net.Sockets;
using Antrax.Protocol;
using Antrax.Server;

var host = Environment.GetEnvironmentVariable("ANTRAX_HOST") ?? ProtocolDefaults.Host;
var port = ReadPort();
var bindAddress = IPAddress.Parse(host == "localhost" ? "127.0.0.1" : host);

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, args) =>
{
    args.Cancel = true;
    cts.Cancel();
};

var listener = new TcpListener(bindAddress, port);
listener.Start();
Console.WriteLine($"SERVER_READY host={bindAddress} port={port}");
Console.Out.Flush();

var nextPlayerId = 0;
var session = new GameSession();
try
{
    while (!cts.IsCancellationRequested)
    {
        TcpClient client;
        try
        {
            client = await listener.AcceptTcpClientAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            break;
        }

        var playerId = Interlocked.Increment(ref nextPlayerId);
        _ = Task.Run(() => HandleClientAsync(client, playerId, session, cts.Token), cts.Token);
    }
}
finally
{
    listener.Stop();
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

static async Task HandleClientAsync(TcpClient client, int playerId, GameSession session, CancellationToken cancellationToken)
{
    client.NoDelay = true;
    var remote = client.Client.RemoteEndPoint?.ToString() ?? "unknown";
    Console.WriteLine($"CLIENT_CONNECTED playerId={playerId} remote={remote}");
    Console.Out.Flush();

    using var channel = new LineChannel(client);
    var joined = false;

    try
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var message = await channel.ReceiveAsync(cancellationToken).ConfigureAwait(false);
            switch (message.Type)
            {
                case MessageTypes.Join:
                    if (TryRejectClientLobbyControl(message, out var joinControlError))
                    {
                        await SendErrorAsync(channel, joinControlError, cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    var name = message.Name ?? "";
                    if (!session.TryJoin(playerId, name))
                    {
                        await SendErrorAsync(channel, "lobby is full", cancellationToken).ConfigureAwait(false);
                        Console.WriteLine($"JOIN_REFUSED playerId={playerId} reason=full count={session.Count}");
                        Console.Out.Flush();
                        break;
                    }

                    joined = true;
                    await channel.SendAsync(
                        new ProtocolMessage
                        {
                            Type = MessageTypes.JoinAck,
                            Ok = true,
                            PlayerId = playerId,
                            Name = message.Name,
                        },
                        cancellationToken).ConfigureAwait(false);
                    Console.WriteLine($"JOIN_ACK playerId={playerId} name={name} count={session.Count}");
                    var afterJoin = session.LobbySnapshot();
                    if (afterJoin.Phase == LobbyPhases.Started)
                    {
                        var latePlayer = afterJoin.Players.Single(player => player.PlayerId == playerId);
                        var conquer = afterJoin.Players.Count(player => player.Side == LobbySides.Conquer);
                        var protect = afterJoin.Players.Count(player => player.Side == LobbySides.Protect);
                        Console.WriteLine(
                            $"LATE_JOIN playerId={playerId} side={latePlayer.Side} count={afterJoin.Players.Count} conquer={conquer} protect={protect}");
                    }

                    Console.Out.Flush();
                    break;

                case MessageTypes.Ping:
                    if (!joined)
                    {
                        await SendJoinRequiredAsync(channel, "ping", cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    if (TryRejectClientLobbyControl(message, out var pingControlError))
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

                    if (TryRejectClientLobbyControl(message, out var sessionControlError))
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

                    if (TryRejectClientLobbyControl(message, out var readyControlError))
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

                    if (TryRejectClientLobbyControl(message, out var lobbyControlError))
                    {
                        await SendErrorAsync(channel, lobbyControlError, cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    var lobby = session.LobbySnapshot();
                    await SendLobbyStateAsync(channel, lobby, cancellationToken).ConfigureAwait(false);
                    Console.WriteLine($"LOBBY_STATE playerId={playerId} phase={lobby.Phase} count={lobby.Players.Count}");
                    Console.Out.Flush();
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
            var startedOnLeave = session.Remove(playerId);
            Console.WriteLine($"SESSION_LEAVE playerId={playerId} count={session.Count}");
            if (startedOnLeave)
            {
                LogMatchStart(session.LobbySnapshot());
            }

            Console.Out.Flush();
        }
    }
}

static bool TryRejectClientLobbyControl(ProtocolMessage message, out string error)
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

    error = "";
    return false;
}

static Task SendLobbyStateAsync(LineChannel channel, LobbySnapshot lobby, CancellationToken cancellationToken)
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

static Task SendJoinRequiredAsync(LineChannel channel, string action, CancellationToken cancellationToken)
{
    return SendErrorAsync(channel, $"join required before {action}", cancellationToken);
}

static Task SendErrorAsync(LineChannel channel, string error, CancellationToken cancellationToken)
{
    return channel.SendAsync(
        new ProtocolMessage
        {
            Type = MessageTypes.Error,
            Error = error,
        },
        cancellationToken);
}
