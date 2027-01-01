using System.Collections.Concurrent;
using System.Net;
using System.Threading.Channels;
using Antrax.Protocol;
using LiteNetLib;

namespace Antrax.Rpc;

/// <summary>
/// UDP RPC adapter for <see cref="IGameClient"/>. The fingerprint is pinned before Join.
/// </summary>
public sealed class UdpGameClient : IGameClient
{
    private readonly ConcurrentQueue<ProtocolMessage> _errors = new();
    private readonly string? _fingerprint;
    private readonly ushort _version;
    private string _connectHost = "";
    private int _connectPort;
    private Channel<ProtocolMessage> _replies = Channel.CreateUnbounded<ProtocolMessage>();
    private readonly object _requestGate = new();
    private EventBasedNetListener? _events;
    private NetManager? _manager;
    private RpcClientHandshake? _handshake;
    private UdpMessageChannel? _channel;
    private CancellationTokenSource? _pumpCts;
    private Task? _pump;
    private Task? _poll;
    private TaskCompletionSource<ProtocolMessage>? _pending;
    private string[] _pendingTypes = [];
    private Exception? _fault;
    private bool _disposed;
    private int _playerId;
    private readonly TaskCompletionSource<bool> _connected = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public UdpGameClient(string? fingerprint = null, ushort version = RpcProtocol.Version)
    {
        _fingerprint = string.IsNullOrWhiteSpace(fingerprint) ? null : RpcFingerprint.Normalize(fingerprint);
        _version = version;
    }

    public string ServerFingerprint { get; private set; } = "";

    public string ServerBuildId { get; private set; } = "";

    public string RemoteEndPoint => _channel?.RemoteEndPoint ?? "";

    public int PlayerId => _playerId;

    public bool IsConnected => _channel is not null && _fault is null && !_disposed;

    public SnapshotBuffer Snapshots { get; } = new();

    public bool QueueReplies { get; set; } = true;

    public int UniqueId => _channel?.UniqueId ?? 0;

    public static async Task<IGameClient> OpenAsync(string host, int port, string? fingerprint, CancellationToken cancellationToken)
    {
        return await UdpMessageTransport.ConnectAsync(host, port, fingerprint, cancellationToken).ConfigureAwait(false);
    }

    public async Task ConnectAsync(string host, int port, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!RpcSeal.IsSupported)
        {
            throw new InvalidOperationException("AES-GCM is required for UDP RPC");
        }

        CloseChannel();
        _replies = Channel.CreateUnbounded<ProtocolMessage>();
        _fault = null;
        _handshake = new RpcClientHandshake();
        ServerFingerprint = "";
        ServerBuildId = "";
        _connectHost = host;
        _connectPort = port;
        _events = new EventBasedNetListener();
        _manager = new NetManager(_events)
        {
            IPv6Enabled = false,
            ChannelsCount = 3,
            AutoRecycle = true,
        };
        if (!_manager.Start())
        {
            throw new IOException("UDP client start failed");
        }

        var helloSent = false;
        var cookieHelloSent = false;
        NetPeer? peer = null;
        _events.PeerConnectedEvent += connected =>
        {
            peer = connected;
            connected.Send(_handshake.BuildInitialHello(_version), 0, DeliveryMethod.ReliableOrdered);
            helloSent = true;
        };
        _events.NetworkReceiveEvent += (fromPeer, reader, _, _) =>
        {
            var packet = reader.GetRemainingBytes();
            try
            {
                HandleHandshakeOrGame(fromPeer, packet, ref cookieHelloSent);
            }
            catch (Exception ex)
            {
                _connected.TrySetException(ex);
            }
        };
        _events.PeerDisconnectedEvent += (_, _) =>
        {
            _connected.TrySetException(new IOException("Connection closed before a protocol message arrived."));
            _channel?.MarkClosed();
        };

        _poll = Task.Run(
            () =>
            {
                while (_manager is { IsRunning: true } && !_disposed)
                {
                    _manager.PollEvents();
                    Thread.Sleep(10);
                }
            },
            CancellationToken.None);

        var address = ResolveIpv4(host);
        _manager.Connect(new IPEndPoint(address, port), "");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        await _connected.Task.WaitAsync(timeout.Token).ConfigureAwait(false);
        _ = helloSent;
        _ = peer;
        _pumpCts = new CancellationTokenSource();
        _pump = Task.Run(() => PumpAsync(_pumpCts.Token), CancellationToken.None);
    }

    public async Task<JoinResult> JoinAsync(string name, string? joinCode, CancellationToken cancellationToken, string? reconnectToken = null)
    {
        try
        {
            var join = new ProtocolMessage { Type = MessageTypes.Join, Name = name };
            if (!string.IsNullOrWhiteSpace(joinCode))
            {
                join.JoinCode = joinCode;
            }

            if (!string.IsNullOrWhiteSpace(reconnectToken))
            {
                join.ReconnectToken = reconnectToken;
            }

            var reply = await RequestAsync(join, cancellationToken).ConfigureAwait(false);
            if (reply.Type == MessageTypes.Error)
            {
                return JoinResult.Refused(reply.Error);
            }

            if (reply.Type != MessageTypes.JoinAck || reply.Ok != true || reply.PlayerId is null)
            {
                return JoinResult.Refused(reply.Error ?? reply.Type);
            }

            _playerId = reply.PlayerId.Value;
            return JoinResult.Accepted(_playerId, reply.ReconnectToken);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException or InvalidDataException)
        {
            if (ex is InvalidDataException data && data.Message == RpcAuthReasons.FingerprintMismatch)
            {
                return JoinResult.Refused(RpcAuthReasons.FingerprintMismatch);
            }

            return JoinResult.Lost();
        }
    }

    public async Task<ProtocolMessage> RequestAsync(ProtocolMessage message, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfFaulted();
        if (_channel is null)
        {
            throw new IOException("Connection closed before a protocol message arrived.");
        }

        if (TryLocalRefuse(message, out var local))
        {
            return local;
        }

        if (message.Type is MessageTypes.Move or MessageTypes.Aim)
        {
            await _channel.SendAsync(message, GameDelivery.ForOutbound(message.Type), cancellationToken).ConfigureAwait(false);
            return new ProtocolMessage { Type = message.Type };
        }

        var waiter = new TaskCompletionSource<ProtocolMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_requestGate)
        {
            if (_pending is not null)
            {
                throw new InvalidOperationException("A request is already waiting for a reply.");
            }

            _pending = waiter;
            _pendingTypes = ExpectedReplies(message.Type);
        }

        try
        {
            await _channel.SendAsync(message, GameDelivery.ForOutbound(message.Type), cancellationToken).ConfigureAwait(false);
            using var registration = cancellationToken.Register(() => waiter.TrySetCanceled(cancellationToken));
            return await waiter.Task.ConfigureAwait(false);
        }
        finally
        {
            lock (_requestGate)
            {
                if (ReferenceEquals(_pending, waiter))
                {
                    _pending = null;
                    _pendingTypes = [];
                }
            }
        }
    }

    public async Task SendIntentAsync(ProtocolMessage message, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfFaulted();
        if (_channel is null)
        {
            throw new IOException("Connection closed before a protocol message arrived.");
        }

        if (TryLocalRefuse(message, out var local))
        {
            _errors.Enqueue(local);
            if (QueueReplies)
            {
                _replies.Writer.TryWrite(local);
            }

            return;
        }

        await _channel.SendAsync(message, GameDelivery.ForOutbound(message.Type), cancellationToken).ConfigureAwait(false);
    }

    public Task SendAsync(ProtocolMessage message, CancellationToken cancellationToken)
    {
        return SendIntentAsync(message, cancellationToken);
    }

    public async Task<ProtocolMessage> ReceiveAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfFaulted();
        try
        {
            return await _replies.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ChannelClosedException ex)
        {
            throw new IOException("Connection closed before a protocol message arrived.", ex);
        }
    }

    public bool TryDequeueError(out ProtocolMessage refusal)
    {
        return _errors.TryDequeue(out refusal!);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CloseChannel();
    }

    private void HandleHandshakeOrGame(NetPeer peer, byte[] packet, ref bool cookieHelloSent)
    {
        if (_channel is not null)
        {
            _channel.ReceivePacket(packet);
            return;
        }

        if (!RpcCodec.TryReadPrefix(packet, out var kind, out var version, out var body))
        {
            return;
        }

        if (kind == RpcPacketKind.AuthRefuse)
        {
            throw new InvalidDataException(RpcRefuse.Decode(body));
        }

        if (version != RpcProtocol.Version && kind != RpcPacketKind.AuthRefuse)
        {
            throw new InvalidDataException(RpcAuthReasons.UnsupportedProtocolVersion);
        }

        if (kind == RpcPacketKind.Cookie)
        {
            var reader = new ByteReader(body);
            var nonce = reader.ReadBytes(RpcProtocol.NonceSize);
            if (!nonce.SequenceEqual(_handshake!.ClientNonce))
            {
                throw new InvalidDataException(RpcAuthReasons.AuthFailed);
            }

            var cookie = reader.ReadBytes(RpcProtocol.CookieSize);
            peer.Send(_handshake.BuildCookieHello(_version, cookie), 0, DeliveryMethod.ReliableOrdered);
            cookieHelloSent = true;
            return;
        }

        if (kind == RpcPacketKind.ServerHello)
        {
            var pinFromSavedStore = RpcFingerprintPin.PinComesFromSavedStore(_connectHost, _connectPort, _fingerprint);
            _handshake!.AcceptServerHello(body, _fingerprint, pinFromSavedStore, _connectHost, _connectPort);
            ServerFingerprint = _handshake.ServerFingerprint;
            ServerBuildId = _handshake.ServerBuildId;
            peer.Send(_handshake.BuildAuthFinish(), 0, DeliveryMethod.ReliableOrdered);
            return;
        }

        if (kind == RpcPacketKind.AuthOk)
        {
            var peerId = _handshake!.ReadAuthOk(packet);
            ServerFingerprint = _handshake.ServerFingerprint;
            ServerBuildId = _handshake.ServerBuildId;
            _channel = new UdpMessageChannel(peer, peerId, server: false, _handshake.Keys);
            _connected.TrySetResult(true);
        }
    }

    private async Task PumpAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested && _channel is not null)
            {
                var message = await _channel.ReceiveAsync(cancellationToken).ConfigureAwait(false);
                Dispatch(message);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _fault = ex;
            FailPending(ex);
        }
    }

    private void Dispatch(ProtocolMessage message)
    {
        // SnapshotBuffer may rewrite a same-tick combat reply to arena for interpolation.
        // Match the query reply from the type that arrived on the wire.
        var replyType = message.Type;
        var pushed = MessageTypes.IsPushedSnapshot(message);
        if (message.Type is MessageTypes.Arena or MessageTypes.Combat or MessageTypes.Bomb)
        {
            Snapshots.Ingest(message, DateTime.UtcNow);
        }

        TaskCompletionSource<ProtocolMessage>? waiter = null;
        lock (_requestGate)
        {
            if (_pending is not null && MatchesPending(replyType, pushed, message))
            {
                waiter = _pending;
                _pending = null;
                _pendingTypes = [];
            }
        }

        if (waiter is not null)
        {
            message.Type = replyType;
            waiter.TrySetResult(message);
            return;
        }

        if (pushed)
        {
            return;
        }

        if (QueueReplies)
        {
            _replies.Writer.TryWrite(message);
        }

        if (message.Type == MessageTypes.Error)
        {
            _errors.Enqueue(message);
        }
    }

    private bool MatchesPending(string replyType, bool pushed, ProtocolMessage message)
    {
        if (pushed)
        {
            return false;
        }

        if (replyType == MessageTypes.Error || message.Type == MessageTypes.Error)
        {
            return true;
        }

        return _pendingTypes.Contains(replyType);
    }

    private void FailPending(Exception error)
    {
        TaskCompletionSource<ProtocolMessage>? waiter;
        lock (_requestGate)
        {
            waiter = _pending;
            _pending = null;
            _pendingTypes = [];
        }

        waiter?.TrySetException(error);
    }

    private void ThrowIfFaulted()
    {
        if (_fault is not null)
        {
            throw new IOException("Connection closed before a protocol message arrived.", _fault);
        }
    }

    private void CloseChannel()
    {
        try
        {
            _pumpCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        _channel?.Dispose();
        _channel = null;
        _handshake?.Dispose();
        _handshake = null;
        ServerFingerprint = "";
        ServerBuildId = "";
        _manager?.Stop();
        _manager = null;
        _replies.Writer.TryComplete();
        try
        {
            _pump?.Wait(TimeSpan.FromSeconds(1));
            _poll?.Wait(TimeSpan.FromSeconds(1));
        }
        catch (AggregateException)
        {
        }

        _pumpCts?.Dispose();
        _pumpCts = null;
        _pump = null;
        FailPending(new IOException("Connection closed before a protocol message arrived."));
        Snapshots.Clear();
        _playerId = 0;
    }

    internal static bool TryLocalRefuse(ProtocolMessage message, out ProtocolMessage refusal)
    {
        refusal = new ProtocolMessage { Type = MessageTypes.Error };
        if (message.JoinCode is not null && message.Type != MessageTypes.Join)
        {
            refusal.Error = "joinCode is only allowed on join";
            return true;
        }

        if (message.ReconnectToken is not null && message.Type != MessageTypes.Join)
        {
            refusal.Error = "reconnectToken is only allowed on join";
            return true;
        }

        if (message.PlayerId is not null)
        {
            refusal.Error = "client cannot choose playerId";
            return true;
        }

        if (message.X is not null || message.Y is not null)
        {
            refusal.Error = "client cannot set position";
            return true;
        }

        if (message.Health is not null || message.Projectiles is not null || message.BombState is not null)
        {
            refusal.Error = message.BombState is not null ? "client cannot set bomb state" : "client cannot set combat state";
            return true;
        }

        if (message.CyberCredits is not null
            || message.SaveCredits is not null
            || message.Catalog is not null
            || message.StorePlayers is not null
            || message.CanBuy is not null)
        {
            refusal.Error = "client cannot set store state";
            return true;
        }

        return false;
    }

    internal static string[] ExpectedReplies(string requestType)
    {
        return requestType switch
        {
            MessageTypes.Join => [MessageTypes.JoinAck],
            MessageTypes.Ping => [MessageTypes.Pong],
            MessageTypes.Session => [MessageTypes.SessionState],
            MessageTypes.Ready or MessageTypes.Unready or MessageTypes.Lobby => [MessageTypes.LobbyState],
            MessageTypes.Phase => [MessageTypes.Phase],
            MessageTypes.Timer => [MessageTypes.Timer],
            MessageTypes.Sides => [MessageTypes.Sides],
            MessageTypes.Score => [MessageTypes.Score],
            MessageTypes.Arena => [MessageTypes.Arena],
            MessageTypes.Character or MessageTypes.Attack or MessageTypes.Skill or MessageTypes.Combat => [MessageTypes.Combat],
            MessageTypes.Bomb or MessageTypes.BombThrow or MessageTypes.BombPlant or MessageTypes.BombDefuse => [MessageTypes.Bomb],
            MessageTypes.CyberCredits => [MessageTypes.CyberCredits],
            MessageTypes.Purchases => [MessageTypes.Purchases],
            MessageTypes.Items => [MessageTypes.Items],
            _ => [],
        };
    }

    private static IPAddress ResolveIpv4(string host)
    {
        if (host is "localhost")
        {
            return IPAddress.Loopback;
        }

        if (IPAddress.TryParse(host, out var parsed))
        {
            if (parsed.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            {
                throw new InvalidOperationException("UDP RPC is IPv4 only");
            }

            return parsed;
        }

        var addresses = Dns.GetHostAddresses(host);
        return addresses.First(address => address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork);
    }
}
