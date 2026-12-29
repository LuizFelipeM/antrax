using System.Collections.Concurrent;
using System.Net;
using System.Threading.Channels;
using Antrax.Protocol;
using LiteNetLib;
using LiteNetLib.Utils;

namespace Antrax.Rpc;

public static class UdpMessageTransport
{
    public static UdpMessageListener Listen(IPAddress bindAddress, int port, RpcServerIdentity identity)
    {
        return new UdpMessageListener(bindAddress, port, identity);
    }

    public static async Task<UdpGameClient> ConnectAsync(
        string host,
        int port,
        string? fingerprint,
        CancellationToken cancellationToken,
        ushort version = RpcProtocol.Version)
    {
        var client = new UdpGameClient(fingerprint, version);
        try
        {
            await client.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }
}

public sealed class UdpMessageListener : IMessageListener
{
    private readonly EventBasedNetListener _events = new();
    private readonly NetManager _manager;
    private readonly RpcServerIdentity _identity;
    private readonly byte[] _cookieSecret = RpcHandshakeCrypto.RandomBytes(32);
    private readonly ConcurrentDictionary<NetPeer, UdpPeerState> _peers = new();
    private readonly Channel<IMessageChannel> _accepted = Channel.CreateUnbounded<IMessageChannel>();
    private readonly CancellationTokenSource _pollCts = new();
    private readonly Task _poll;
    private int _nextPeerId = 1;
    private bool _disposed;

    public UdpMessageListener(IPAddress bindAddress, int port, RpcServerIdentity identity)
    {
        if (!RpcSeal.IsSupported)
        {
            throw new InvalidOperationException("AES-GCM is required for UDP RPC");
        }

        _identity = identity;
        _manager = new NetManager(_events)
        {
            IPv6Enabled = false,
            ChannelsCount = 3,
            AutoRecycle = true,
        };
        _events.ConnectionRequestEvent += request => request.Accept();
        _events.PeerConnectedEvent += OnPeerConnected;
        _events.PeerDisconnectedEvent += (peer, _) => OnPeerDisconnected(peer);
        _events.NetworkReceiveEvent += OnReceive;
        if (!_manager.Start(bindAddress, IPAddress.IPv6None, port))
        {
            throw new InvalidOperationException("UDP listen failed");
        }

        _poll = Task.Run(() => PollLoop(_pollCts.Token));
    }

    public async Task<IMessageChannel> AcceptAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return await _accepted.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
    }

    public void StopListening()
    {
        _manager.Stop();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _pollCts.Cancel();
        _manager.Stop();
        try
        {
            _poll.Wait(TimeSpan.FromSeconds(1));
        }
        catch (AggregateException)
        {
        }

        _pollCts.Dispose();
        foreach (var state in _peers.Values)
        {
            state.Channel?.Dispose();
            state.Handshake.Dispose();
        }
    }

    private void PollLoop(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                _manager.PollEvents();
                ExpirePending();
            }
            catch (Exception)
            {
                // Keep polling after a bad packet or a disconnect race.
            }

            Thread.Sleep(10);
        }
    }

    private void ExpirePending()
    {
        var now = DateTime.UtcNow;
        foreach (var pair in _peers.ToArray())
        {
            if (!pair.Value.Admitted
                && now - pair.Value.Handshake.StartedAt > TimeSpan.FromMilliseconds(RpcProtocol.AuthTimeoutMilliseconds))
            {
                Console.WriteLine($"HANDSHAKE_FAIL remote={pair.Key} reason=timeout");
                pair.Key.Disconnect();
            }
        }
    }

    private void OnPeerConnected(NetPeer peer)
    {
        if (_peers.Count >= RpcProtocol.MaxPendingAuth + 16)
        {
            peer.Disconnect();
            return;
        }

        _peers[peer] = new UdpPeerState(new RpcServerHandshake(_identity, _cookieSecret));
    }

    private void OnPeerDisconnected(NetPeer peer)
    {
        if (_peers.TryRemove(peer, out var state))
        {
            state.Channel?.MarkClosed();
            state.Handshake.Dispose();
        }
    }

    private void OnReceive(NetPeer peer, NetPacketReader reader, byte channel, DeliveryMethod deliveryMethod)
    {
        _ = channel;
        _ = deliveryMethod;
        if (!_peers.TryGetValue(peer, out var state))
        {
            return;
        }

        try
        {
            var bytes = reader.GetRemainingBytes();
            if (!state.Admitted)
            {
                HandleHandshake(peer, state, bytes);
                return;
            }

            state.Channel?.ReceivePacket(bytes);
        }
        catch (Exception)
        {
            Console.WriteLine($"HANDSHAKE_FAIL remote={peer} reason=truncated");
        }
    }

    private void HandleHandshake(NetPeer peer, UdpPeerState state, byte[] packet)
    {
        var remote = peer.ToString() ?? "unknown";
        if (!state.SawHello)
        {
            if (!RpcServerHandshake.TryReadHello(packet, out var version, out var nonce, out var cookie, out var ephemeral))
            {
                Console.WriteLine($"HANDSHAKE_FAIL remote={remote} reason=truncated");
                return;
            }

            if (version != RpcProtocol.Version)
            {
                peer.Send(RpcRefuse.Encode(RpcAuthReasons.UnsupportedProtocolVersion), 0, DeliveryMethod.ReliableOrdered);
                Console.WriteLine($"HANDSHAKE_FAIL remote={remote} reason=bad version");
                return;
            }

            if (cookie is null || ephemeral is null)
            {
                peer.Send(state.Handshake.BuildCookie(remote, packet, nonce), 0, DeliveryMethod.ReliableOrdered);
                state.FirstNonce = nonce;
                return;
            }

            if (state.FirstNonce is null || !state.Handshake.CookieOk(remote, nonce, cookie))
            {
                Console.WriteLine($"HANDSHAKE_FAIL remote={remote} reason=bad cookie");
                peer.Disconnect();
                return;
            }

            var pending = _peers.Values.Count(item => !item.Admitted);
            if (pending > RpcProtocol.MaxPendingAuth)
            {
                peer.Disconnect();
                return;
            }

            var serverHello = state.Handshake.BuildServerHello(packet, nonce, cookie, ephemeral);
            peer.Send(serverHello, 0, DeliveryMethod.ReliableOrdered);
            state.SawHello = true;
            return;
        }

        if (!state.Handshake.TryOpenAuthFinish(packet) || state.Handshake.Keys is null)
        {
            Console.WriteLine($"HANDSHAKE_FAIL remote={remote} reason=bad signature");
            peer.Disconnect();
            return;
        }

        var peerId = Interlocked.Increment(ref _nextPeerId);
        state.Admitted = true;
        state.Channel = new UdpMessageChannel(peer, peerId, server: true, state.Handshake.Keys);
        peer.Send(state.Handshake.BuildAuthOk(peerId), 0, DeliveryMethod.ReliableOrdered);
        _accepted.Writer.TryWrite(state.Channel);
    }

    private sealed class UdpPeerState
    {
        public UdpPeerState(RpcServerHandshake handshake)
        {
            Handshake = handshake;
        }

        public RpcServerHandshake Handshake { get; }

        public byte[]? FirstNonce { get; set; }

        public bool SawHello { get; set; }

        public bool Admitted { get; set; }

        public UdpMessageChannel? Channel { get; set; }
    }
}

internal sealed class UdpMessageChannel : IMessageChannel
{
    private readonly NetPeer _peer;
    private readonly bool _server;
    private readonly RpcSessionKeys _keys;
    private readonly AntraxRpcPeer _rpc;
    private readonly Channel<ProtocolMessage> _inbox = Channel.CreateUnbounded<ProtocolMessage>();
    private readonly object _gate = new();
    private ulong _sendNonce = 1;
    private readonly RpcNonceWindow _recvWindow = new();
    private bool _disposed;
    private bool _closed;

    public UdpMessageChannel(NetPeer peer, int uniqueId, bool server, RpcSessionKeys keys)
    {
        _peer = peer;
        _server = server;
        _keys = keys;
        UniqueId = uniqueId;
        RemoteEndPoint = peer.ToString() ?? "unknown";
        _rpc = new AntraxRpcPeer(uniqueId, server);
        _sendNonce = 2;
    }

    public int UniqueId { get; }

    public string RemoteEndPoint { get; }

    public AntraxRpcPeer Rpc => _rpc;


    public Task SendAsync(ProtocolMessage message, CancellationToken cancellationToken)
    {
        return SendAsync(message, GameDelivery.ForOutbound(message.Type), cancellationToken);
    }

    public Task SendAsync(ProtocolMessage message, MessageDelivery delivery, CancellationToken cancellationToken)
    {
        _ = delivery;
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        var payload = RpcCodec.EncodePayload(message, out var method, out var push);
        var frame = _rpc.EncodeCall(method, payload, push);
        SendSealed(frame, method, push);
        return Task.CompletedTask;
    }

    public async Task<ProtocolMessage> ReceiveAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        try
        {
            return await _inbox.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (ChannelClosedException ex)
        {
            throw new IOException("Connection closed before a protocol message arrived.", ex);
        }
    }

    public void ReceivePacket(byte[] packet)
    {
        if (_closed)
        {
            return;
        }

        try
        {
            if (!RpcCodec.TryReadPrefix(packet, out var kind, out var version, out _) || version != RpcProtocol.Version)
            {
                return;
            }

            if (kind == RpcPacketKind.Disconnect)
            {
                MarkClosed();
                return;
            }

            if (kind != RpcPacketKind.Rpc)
            {
                return;
            }

            var key = _server ? _keys.ClientToServer : _keys.ServerToClient;
            byte[] opened;
            lock (_gate)
            {
                var sealedBody = packet.AsSpan(RpcProtocol.PrefixSize);
                opened = RpcSeal.Decrypt(key, packet.AsSpan(0, RpcProtocol.PrefixSize), sealedBody);
                if (!_recvWindow.TryAccept(RpcSeal.ReadCounter(sealedBody)))
                {
                    return;
                }
            }

            var sender = _server ? UniqueId : AntraxRpcPeer.ServerPeerId;
            if (!_rpc.TryAccept(sender, opened, out var call))
            {
                return;
            }

            if (!_server && RpcMethods.IsClientMethod(call.Method) && call.Method != RpcMethodId.Join)
            {
                return;
            }

            if (_server && RpcMethods.IsServerMethod(call.Method))
            {
                var refusal = new ProtocolMessage { Type = MessageTypes.Error, Error = "client cannot set match state" };
                _inbox.Writer.TryWrite(refusal);
                return;
            }

            var message = RpcCodec.DecodePayload(call.Method, call.Payload.Span);
            _inbox.Writer.TryWrite(message);
        }
        catch (Exception)
        {
            // Drop packets that fail decrypt or decode. Do not log bytes.
        }
    }

    public async Task FlushAsync(CancellationToken cancellationToken)
    {
        var limit = DateTime.UtcNow + TimeSpan.FromMilliseconds(500);
        while (DateTime.UtcNow < limit)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_peer.GetPacketsCountInReliableQueue(true) == 0)
            {
                return;
            }

            await Task.Delay(10, cancellationToken).ConfigureAwait(false);
        }
    }

    public void MarkClosed()
    {
        _closed = true;
        _inbox.Writer.TryComplete();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            var frame = RpcCodec.EncodePrefix(RpcPacketKind.Disconnect, []);
            SendSealed(frame, RpcMethodId.Refusal, push: false);
            FlushAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
        catch (Exception)
        {
        }

        MarkClosed();
        _peer.Disconnect();
    }

    private void SendSealed(byte[] frame, RpcMethodId method, bool push)
    {
        byte[] packet;
        lock (_gate)
        {
            var key = _server ? _keys.ServerToClient : _keys.ClientToServer;
            var sealedBody = RpcSeal.Seal(key, _sendNonce, frame.AsSpan(0, RpcProtocol.PrefixSize), frame);
            _sendNonce++;
            packet = new byte[RpcProtocol.PrefixSize + sealedBody.Length];
            frame.AsSpan(0, RpcProtocol.PrefixSize).CopyTo(packet);
            sealedBody.CopyTo(packet, RpcProtocol.PrefixSize);
        }

        var (delivery, channel) = method == RpcMethodId.Refusal && frame.Length == RpcProtocol.PrefixSize
            ? (RpcDelivery.Reliable, RpcChannel.Control)
            : RpcDeliveryMap.ForMethod(method, push);
        if (RpcCodec.TryReadPrefix(frame, out var kind, out _, out var body) && kind == RpcPacketKind.Rpc)
        {
            var decoded = RpcCodec.DecodeRpc(body);
            delivery = decoded.Delivery;
            channel = decoded.Channel;
        }

        _peer.Send(packet, (byte)channel, ToLite(delivery));
    }

    private static DeliveryMethod ToLite(RpcDelivery delivery)
    {
        return delivery switch
        {
            RpcDelivery.Unreliable => DeliveryMethod.Unreliable,
            RpcDelivery.UnreliableOrdered => DeliveryMethod.Sequenced,
            _ => DeliveryMethod.ReliableOrdered,
        };
    }
}
