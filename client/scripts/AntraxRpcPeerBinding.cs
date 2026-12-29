#if ANTRAX_RPC
using Antrax.Rpc;

namespace Antrax.Client;

/// <summary>
/// Adapts <see cref="AntraxRpcPeer"/> to the Godot node call surface.
/// Payload encoding stays inside Antrax.Rpc. This type is compiled only when
/// that project is referenced.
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

    public event Action<AntraxRpcCall>? CallReceived;

    public int GetRemoteSenderId() => _peer.GetRemoteSenderId();

    public void Join(string name, string? joinCode) => _peer.Join(name, joinCode);

    public void Ping(string probeId) => _peer.Ping(probeId);

    public void Session() => _peer.Session();

    public void Ready() => _peer.Ready();

    public void Unready() => _peer.Unready();

    public void Lobby() => _peer.Lobby();

    public void Phase() => _peer.Phase();

    public void Timer() => _peer.Timer();

    public void Sides() => _peer.Sides();

    public void Score() => _peer.Score();

    public void Move(bool w, bool a, bool s, bool d) => _peer.Move(w, a, s, d);

    public void Aim(float aimX, float aimY) => _peer.Aim(aimX, aimY);

    public void Arena() => _peer.Arena();

    public void Character(string character) => _peer.Character(character);

    public void Attack(float? aimX, float? aimY) => _peer.Attack(aimX, aimY);

    public void Skill(string slot) => _peer.Skill(slot);

    public void Combat() => _peer.Combat();

    public void Bomb() => _peer.Bomb();

    public void BombThrow() => _peer.BombThrow();

    public void BombPlant(bool held) => _peer.BombPlant(held);

    public void BombDefuse(bool held) => _peer.BombDefuse(held);

    public void Rpc(string method, AntraxRpcDelivery delivery)
    {
        SendNamed(ServerPeerId, method, delivery, toDefaultRemote: true);
    }

    public void RpcId(int peerId, string method, AntraxRpcDelivery delivery)
    {
        SendNamed(peerId, method, delivery, toDefaultRemote: false);
    }

    private const int ServerPeerId = AntraxRpcMethods.ServerPeerId;

    private void SendNamed(int peerId, string method, AntraxRpcDelivery delivery, bool toDefaultRemote)
    {
        if (!AntraxRpcMethods.TryPinnedDelivery(method, delivery, out _, out var error))
        {
            throw new InvalidOperationException(error);
        }

        if (!toDefaultRemote && !IsServer && peerId != ServerPeerId)
        {
            throw new InvalidOperationException("clients send calls to the server");
        }

        if (!toDefaultRemote && peerId != ServerPeerId && IsServer)
        {
            SendServerNamed(peerId, method);
            return;
        }

        switch (method)
        {
            case "session":
                Session();
                return;
            case "ready":
                Ready();
                return;
            case "unready":
                Unready();
                return;
            case "lobby":
                Lobby();
                return;
            case "phase":
                Phase();
                return;
            case "timer":
                Timer();
                return;
            case "sides":
                Sides();
                return;
            case "score":
                Score();
                return;
            case "arena":
                Arena();
                return;
            case "combat":
                Combat();
                return;
            case "bomb":
                Bomb();
                return;
            case "bomb_throw":
                BombThrow();
                return;
            default:
                throw new InvalidOperationException($"{method} needs its named arguments");
        }
    }

    private void SendServerNamed(int peerId, string method)
    {
        _ = peerId;
        throw new InvalidOperationException($"{method} needs AntraxRpcPeer.RpcId for peer {peerId}");
    }

    private void OnPeerCall(RpcCall call)
    {
        CallReceived?.Invoke(new AntraxRpcCall(
            call.SenderPeerId,
            MethodName(call.Method),
            (AntraxRpcDelivery)(byte)call.Delivery,
            call.Payload));
    }

    private static string MethodName(RpcMethodId method)
    {
        return method.ToString();
    }
}
#endif
