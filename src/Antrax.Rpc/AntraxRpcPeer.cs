namespace Antrax.Rpc;

public readonly struct RpcCall
{
    public int SenderPeerId { get; init; }

    public RpcMethodId Method { get; init; }

    public RpcDelivery Delivery { get; init; }

    public ReadOnlyMemory<byte> Payload { get; init; }
}

/// <summary>
/// Godot-like remote-call API. Clients talk to the server. The server does not relay client-to-client calls.
/// </summary>
public sealed class AntraxRpcPeer
{
    public const int ServerPeerId = 1;

    private readonly object _gate = new();
    private readonly Dictionary<(int Direction, RpcChannel Channel), uint> _sendSequence = new();
    private readonly Dictionary<(int Direction, RpcChannel Channel), uint> _recvSequence = new();
    private int _remoteSenderId;

    public AntraxRpcPeer(int uniqueId, bool isServer)
    {
        UniqueId = uniqueId;
        IsServer = isServer;
    }

    public int UniqueId { get; }

    public bool IsServer { get; }

    public event Action<RpcCall>? CallReceived;

    public int GetRemoteSenderId() => _remoteSenderId;

    public byte[] Rpc(RpcMethodId method, RpcDelivery delivery, ReadOnlySpan<byte> payload)
    {
        var remote = IsServer ? throw new InvalidOperationException("server must target a peer") : ServerPeerId;
        return RpcId(remote, method, delivery, payload);
    }

    public byte[] RpcId(int peerId, RpcMethodId method, RpcDelivery delivery, ReadOnlySpan<byte> payload)
    {
        _ = peerId;
        var push = false;
        var (expectedDelivery, channel) = RpcDeliveryMap.ForMethod(method, push);
        if (method is RpcMethodId.ArenaState or RpcMethodId.BombState)
        {
            // Snapshot pushes set channel from the caller. Query replies stay on control.
            if (delivery == RpcDelivery.UnreliableOrdered)
            {
                channel = RpcChannel.Snapshot;
                expectedDelivery = RpcDelivery.UnreliableOrdered;
            }
        }

        if (delivery != expectedDelivery && method is not (RpcMethodId.ArenaState or RpcMethodId.BombState))
        {
            delivery = expectedDelivery;
        }

        var sequence = NextSend(channel);
        return RpcCodec.EncodeRpc(delivery, channel, method, sequence, payload);
    }

    public byte[] EncodeCall(RpcMethodId method, ReadOnlySpan<byte> payload, bool push)
    {
        var (delivery, channel) = RpcDeliveryMap.ForMethod(method, push);
        var sequence = NextSend(channel);
        return RpcCodec.EncodeRpc(delivery, channel, method, sequence, payload);
    }

    public bool TryAccept(int senderPeerId, ReadOnlySpan<byte> frame, out RpcCall call)
    {
        call = default;
        if (!RpcCodec.TryReadPrefix(frame, out var kind, out var version, out var body)
            || version != RpcProtocol.Version
            || kind != RpcPacketKind.Rpc)
        {
            return false;
        }

        RpcCallFrame decoded;
        try
        {
            decoded = RpcCodec.DecodeRpc(body);
        }
        catch (InvalidDataException)
        {
            return false;
        }

        var (expectedDelivery, expectedChannel) = RpcDeliveryMap.ForMethod(decoded.Method, push: decoded.Channel == RpcChannel.Snapshot);
        if (decoded.Delivery != expectedDelivery || decoded.Channel != expectedChannel)
        {
            if (!(decoded.Method is RpcMethodId.ArenaState or RpcMethodId.BombState or RpcMethodId.CombatState
                && decoded.Channel == RpcChannel.Control
                && decoded.Delivery == RpcDelivery.Reliable))
            {
                return false;
            }
        }

        if (!AcceptSequence(decoded.Channel, decoded.Delivery, decoded.Sequence))
        {
            return false;
        }

        _remoteSenderId = senderPeerId;
        call = new RpcCall
        {
            SenderPeerId = senderPeerId,
            Method = decoded.Method,
            Delivery = decoded.Delivery,
            Payload = decoded.Payload,
        };
        CallReceived?.Invoke(call);
        return true;
    }

    private uint NextSend(RpcChannel channel)
    {
        lock (_gate)
        {
            var key = (1, channel);
            _sendSequence.TryGetValue(key, out var current);
            current++;
            _sendSequence[key] = current;
            return current;
        }
    }

    private bool AcceptSequence(RpcChannel channel, RpcDelivery delivery, uint sequence)
    {
        lock (_gate)
        {
            var key = (2, channel);
            _recvSequence.TryGetValue(key, out var latest);
            if (delivery == RpcDelivery.Reliable)
            {
                if (sequence == latest)
                {
                    return false;
                }

                if (latest != 0 && sequence != latest + 1)
                {
                    return false;
                }

                _recvSequence[key] = sequence;
                return true;
            }

            if (delivery == RpcDelivery.UnreliableOrdered)
            {
                if (sequence <= latest)
                {
                    return false;
                }

                _recvSequence[key] = sequence;
                return true;
            }

            return true;
        }
    }
}
