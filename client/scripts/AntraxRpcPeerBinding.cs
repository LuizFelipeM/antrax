#if ANTRAX_RPC
using Antrax.Protocol;
using Antrax.Rpc;

namespace Antrax.Client;

/// <summary>
/// Adapts <see cref="AntraxRpcPeer"/> to the Godot node call surface.
/// Named calls encode payloads with <see cref="RpcCodec"/>, then call
/// <see cref="AntraxRpcPeer.Rpc"/> or <see cref="AntraxRpcPeer.RpcId"/>.
/// Inbound method ids map onto the current message names, including
/// <c>join_ack</c>. This type is compiled only when Antrax.Rpc is present.
/// The live lobby and arena path does not construct it.
/// </summary>
internal sealed class AntraxRpcPeerBinding : IAntraxRpcPeer
{
    private readonly AntraxRpcPeer _peer;

    public AntraxRpcPeerBinding(AntraxRpcPeer peer)
    {
        _peer = peer ?? throw new ArgumentNullException(nameof(peer));
        _peer.CallReceived += OnPeerCall;
    }

    public int UniqueId => _peer.UniqueId;

    public bool IsServer => _peer.IsServer;

    public byte[] LastFrame { get; private set; } = [];

    public event Action<AntraxRpcCall>? CallReceived;

    public int GetRemoteSenderId() => _peer.GetRemoteSenderId();

    public void Join(string name, string? joinCode) =>
        Send(new ProtocolMessage { Type = MessageTypes.Join, Name = name, JoinCode = joinCode }, AntraxRpcDelivery.Reliable, peerId: null);

    public void Ping(string probeId) =>
        Send(new ProtocolMessage { Type = MessageTypes.Ping, Id = probeId }, AntraxRpcDelivery.Reliable, peerId: null);

    public void Session() => SendEmpty(MessageTypes.Session, peerId: null);

    public void Ready() => SendEmpty(MessageTypes.Ready, peerId: null);

    public void Unready() => SendEmpty(MessageTypes.Unready, peerId: null);

    public void Lobby() => SendEmpty(MessageTypes.Lobby, peerId: null);

    public void Phase() => SendEmpty(MessageTypes.Phase, peerId: null);

    public void Timer() => SendEmpty(MessageTypes.Timer, peerId: null);

    public void Sides() => SendEmpty(MessageTypes.Sides, peerId: null);

    public void Score() => SendEmpty(MessageTypes.Score, peerId: null);

    public void Move(bool w, bool a, bool s, bool d) =>
        Send(
            new ProtocolMessage { Type = MessageTypes.Move, W = w, A = a, S = s, D = d },
            AntraxRpcDelivery.UnreliableOrdered,
            peerId: null);

    public void Aim(float aimX, float aimY) =>
        Send(
            new ProtocolMessage { Type = MessageTypes.Aim, AimX = (double)aimX, AimY = (double)aimY },
            AntraxRpcDelivery.UnreliableOrdered,
            peerId: null);

    public void Arena() => SendEmpty(MessageTypes.Arena, peerId: null);

    public void Character(string character) =>
        Send(new ProtocolMessage { Type = MessageTypes.Character, Character = character }, AntraxRpcDelivery.Reliable, peerId: null);

    public void Attack(float? aimX, float? aimY) =>
        Send(
            new ProtocolMessage { Type = MessageTypes.Attack, AimX = (double?)aimX, AimY = (double?)aimY },
            AntraxRpcDelivery.Reliable,
            peerId: null);

    public void Skill(string slot) =>
        Send(new ProtocolMessage { Type = MessageTypes.Skill, Slot = slot }, AntraxRpcDelivery.Reliable, peerId: null);

    public void Combat() => SendEmpty(MessageTypes.Combat, peerId: null);

    public void Bomb() => SendEmpty(MessageTypes.Bomb, peerId: null);

    public void BombThrow() => SendEmpty(MessageTypes.BombThrow, peerId: null);

    public void BombPlant(bool held) =>
        Send(new ProtocolMessage { Type = MessageTypes.BombPlant, Held = held }, AntraxRpcDelivery.Reliable, peerId: null);

    public void BombDefuse(bool held) =>
        Send(new ProtocolMessage { Type = MessageTypes.BombDefuse, Held = held }, AntraxRpcDelivery.Reliable, peerId: null);

    public void Rpc(string method, AntraxRpcDelivery delivery)
    {
        SendNamed(peerId: null, method, delivery, toDefaultRemote: true);
    }

    public void RpcId(int peerId, string method, AntraxRpcDelivery delivery)
    {
        SendNamed(peerId, method, delivery, toDefaultRemote: false);
    }

    private const int ServerPeerId = AntraxRpcMethods.ServerPeerId;

    private void SendNamed(int? peerId, string method, AntraxRpcDelivery delivery, bool toDefaultRemote)
    {
        if (!AntraxRpcMethods.IsClientMethod(method) && !(IsServer && AntraxRpcMethods.IsServerMethod(method)))
        {
            throw new InvalidOperationException($"unknown or refused method {method}");
        }

        if (!AntraxRpcMethods.TryPinnedDelivery(method, delivery, out var pinned, out var error))
        {
            throw new InvalidOperationException(error);
        }

        if (!toDefaultRemote && !IsServer && peerId != ServerPeerId)
        {
            throw new InvalidOperationException("clients send calls to the server");
        }

        if (AntraxRpcMethods.IsClientMethod(method) && !AntraxRpcMethods.HasEmptyPayload(method))
        {
            throw new InvalidOperationException($"{method} needs its named arguments");
        }

        var target = toDefaultRemote ? (IsServer ? peerId : null) : peerId;
        if (IsServer && target is null)
        {
            throw new InvalidOperationException("server must target a peer");
        }

        Send(MessageFor(method), pinned, IsServer || !toDefaultRemote ? target : null);
    }

    private void SendEmpty(string method, int? peerId)
    {
        Send(new ProtocolMessage { Type = method }, AntraxRpcMethods.DeliveryFor(method), peerId);
    }

    private ProtocolMessage MessageFor(string method)
    {
        if (IsServer && AntraxRpcMethods.IsServerMethod(method))
        {
            return method switch
            {
                MessageTypes.Phase or "phase_state" => new ProtocolMessage { Type = MessageTypes.Phase, CanFight = false, Round = 0 },
                MessageTypes.Timer or "timer_state" => new ProtocolMessage { Type = MessageTypes.Timer, Timer = 0 },
                MessageTypes.Sides or "sides_state" => new ProtocolMessage { Type = MessageTypes.Sides, Players = [], Swapped = false },
                MessageTypes.Score or "score_state" => new ProtocolMessage { Type = MessageTypes.Score, ConquerScore = 0, ProtectScore = 0 },
                MessageTypes.Arena => new ProtocolMessage { Type = method, Players = [] },
                MessageTypes.Combat => new ProtocolMessage { Type = method, Players = [] },
                MessageTypes.Bomb => new ProtocolMessage { Type = method, BombState = null },
                _ => new ProtocolMessage { Type = method },
            };
        }

        return new ProtocolMessage { Type = method };
    }

    private void Send(ProtocolMessage message, AntraxRpcDelivery delivery, int? peerId)
    {
        var payload = RpcCodec.EncodePayload(message, out var methodId, out _);
        var rpcDelivery = ToRpcDelivery(delivery);
        LastFrame = peerId is int id
            ? _peer.RpcId(id, methodId, rpcDelivery, payload)
            : _peer.Rpc(methodId, rpcDelivery, payload);
    }

    private void OnPeerCall(RpcCall call)
    {
        string method;
        try
        {
            method = RpcMethods.ToMessageType(call.Method);
        }
        catch (InvalidDataException)
        {
            return;
        }

        CallReceived?.Invoke(new AntraxRpcCall(
            call.SenderPeerId,
            method,
            FromRpcDelivery(call.Delivery),
            call.Payload));
    }

    private static RpcDelivery ToRpcDelivery(AntraxRpcDelivery delivery)
    {
        return delivery switch
        {
            AntraxRpcDelivery.Unreliable => RpcDelivery.Unreliable,
            AntraxRpcDelivery.UnreliableOrdered => RpcDelivery.UnreliableOrdered,
            _ => RpcDelivery.Reliable,
        };
    }

    private static AntraxRpcDelivery FromRpcDelivery(RpcDelivery delivery)
    {
        return delivery switch
        {
            RpcDelivery.Unreliable => AntraxRpcDelivery.Unreliable,
            RpcDelivery.UnreliableOrdered => AntraxRpcDelivery.UnreliableOrdered,
            _ => AntraxRpcDelivery.Reliable,
        };
    }
}
#endif
