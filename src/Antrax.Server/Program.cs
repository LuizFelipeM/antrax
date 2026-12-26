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
                    if (message.PlayerId is not null)
                    {
                        await SendErrorAsync(channel, "client cannot choose playerId", cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    var name = message.Name ?? "";
                    joined = true;
                    session.AddOrUpdate(playerId, name);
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
                    Console.Out.Flush();
                    break;

                case MessageTypes.Ping:
                    if (!joined)
                    {
                        await SendJoinRequiredAsync(channel, "ping", cancellationToken).ConfigureAwait(false);
                        break;
                    }

                    if (message.PlayerId is not null)
                    {
                        await SendErrorAsync(channel, "client cannot choose playerId", cancellationToken).ConfigureAwait(false);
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

                    if (message.Players is not null || message.PlayerId is not null)
                    {
                        await SendErrorAsync(channel, "client cannot set session membership", cancellationToken).ConfigureAwait(false);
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
            session.Remove(playerId);
            Console.WriteLine($"SESSION_LEAVE playerId={playerId} count={session.Count}");
            Console.Out.Flush();
        }
    }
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
