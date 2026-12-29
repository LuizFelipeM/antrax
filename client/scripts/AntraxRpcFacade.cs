namespace Antrax.Client;

/// <summary>
/// Godot-like named RPC calls on top of <see cref="IAntraxRpcPeer"/>.
/// CallLocal is always false. This type does not open sockets, does not touch
/// Godot MultiplayerAPI, and is unused by the live lobby and arena path.
/// </summary>
internal sealed class AntraxRpcFacade
{
    private IAntraxRpcPeer? _peer;

    public event Action<AntraxRpcCall>? CallReceived;

    public IAntraxRpcPeer? Peer => _peer;

    public int UniqueId => RequirePeer().UniqueId;

    public bool IsServer => RequirePeer().IsServer;

    public const int ServerPeerId = AntraxRpcMethods.ServerPeerId;

    public static bool CallLocal => false;

    public void Bind(IAntraxRpcPeer peer)
    {
        ArgumentNullException.ThrowIfNull(peer);
        Unbind();
        _peer = peer;
        _peer.CallReceived += OnCallReceived;
    }

    public void Unbind()
    {
        if (_peer is null)
        {
            return;
        }

        _peer.CallReceived -= OnCallReceived;
        _peer = null;
    }

    public int GetRemoteSenderId()
    {
        return RequirePeer().GetRemoteSenderId();
    }

    public void Join(string name, string? joinCode = null)
    {
        RequirePeer().Join(name, string.IsNullOrWhiteSpace(joinCode) ? null : joinCode);
    }

    public void Ping(string probeId)
    {
        RequirePeer().Ping(probeId);
    }

    public void Session() => RequirePeer().Session();

    public void Ready() => RequirePeer().Ready();

    public void Unready() => RequirePeer().Unready();

    public void Lobby() => RequirePeer().Lobby();

    public void Phase() => RequirePeer().Phase();

    public void Timer() => RequirePeer().Timer();

    public void Sides() => RequirePeer().Sides();

    public void Score() => RequirePeer().Score();

    public void Move(bool w, bool a, bool s, bool d) => RequirePeer().Move(w, a, s, d);

    public void Aim(float aimX, float aimY) => RequirePeer().Aim(aimX, aimY);

    public void Arena() => RequirePeer().Arena();

    public void Character(string character) => RequirePeer().Character(character);

    public void Attack(float? aimX = null, float? aimY = null) => RequirePeer().Attack(aimX, aimY);

    public void Skill(string slot) => RequirePeer().Skill(slot);

    public void Combat() => RequirePeer().Combat();

    public void Bomb() => RequirePeer().Bomb();

    public void BombThrow() => RequirePeer().BombThrow();

    public void BombPlant(bool held) => RequirePeer().BombPlant(held);

    public void BombDefuse(bool held) => RequirePeer().BombDefuse(held);

    public void Rpc(string method, AntraxRpcDelivery? delivery = null)
    {
        RpcId(ServerPeerId, method, delivery);
    }

    public void RpcId(int peerId, string method, AntraxRpcDelivery? delivery = null)
    {
        var peer = RequirePeer();
        ArgumentException.ThrowIfNullOrWhiteSpace(method);
        if (!AntraxRpcMethods.IsClientMethod(method) && !(peer.IsServer && AntraxRpcMethods.IsServerMethod(method)))
        {
            throw new InvalidOperationException($"unknown or refused method {method}");
        }

        if (!peer.IsServer && peerId != ServerPeerId)
        {
            throw new InvalidOperationException("clients send calls to the server");
        }

        if (!AntraxRpcMethods.HasEmptyPayload(method) && AntraxRpcMethods.IsClientMethod(method))
        {
            throw new InvalidOperationException($"{method} needs its named arguments");
        }

        if (!AntraxRpcMethods.TryPinnedDelivery(method, delivery, out var pinned, out var error))
        {
            throw new InvalidOperationException(error);
        }

        if (peerId == ServerPeerId && !peer.IsServer)
        {
            peer.Rpc(method, pinned);
            return;
        }

        peer.RpcId(peerId, method, pinned);
    }

    public static AntraxRpcDelivery DeliveryFor(string method) => AntraxRpcMethods.DeliveryFor(method);

    private IAntraxRpcPeer RequirePeer()
    {
        return _peer ?? throw new InvalidOperationException("rpc peer is not bound");
    }

    private void OnCallReceived(AntraxRpcCall call)
    {
        CallReceived?.Invoke(call);
    }
}
