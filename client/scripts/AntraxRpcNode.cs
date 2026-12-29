using Godot;

namespace Antrax.Client;

/// <summary>
/// Godot node facade for Antrax UDP RPC. Scripts call named methods, pick
/// reliable, unreliable, or unreliable-ordered delivery, and read
/// <see cref="GetRemoteSenderId"/>. Packets stay Antrax bytes on
/// <see cref="IAntraxRpcPeer"/>. This node does not assign
/// Multiplayer.MultiplayerPeer and is not on the live UDP lobby or arena path.
/// Godot <c>Node.Rpc</c> is left unused so game traffic cannot fall through
/// to SceneMultiplayer.
/// </summary>
public partial class AntraxRpcNode : Node
{
    private readonly AntraxRpcFacade _facade = new();

    public const int ServerPeerId = AntraxRpcFacade.ServerPeerId;

    public int UniqueId => _facade.UniqueId;

    public bool IsServer => _facade.IsServer;

    public static bool CallLocal => AntraxRpcFacade.CallLocal;

    [Signal]
    public delegate void CallReceivedEventHandler(int senderPeerId, string method, int delivery);

    public override void _Ready()
    {
        _facade.CallReceived += OnCallReceived;
    }

    public override void _ExitTree()
    {
        _facade.CallReceived -= OnCallReceived;
        _facade.Unbind();
    }

    public void Bind(IAntraxRpcPeer peer)
    {
        _facade.Bind(peer);
    }

    public void Unbind()
    {
        _facade.Unbind();
    }

    public int GetRemoteSenderId()
    {
        return _facade.GetRemoteSenderId();
    }

    public void Join(string name, string joinCode = "")
    {
        _facade.Join(name, joinCode);
    }

    public void Ping(string probeId) => _facade.Ping(probeId);

    public void Session() => _facade.Session();

    public void ReadyUp() => _facade.Ready();

    public void Unready() => _facade.Unready();

    public void Lobby() => _facade.Lobby();

    public void Phase() => _facade.Phase();

    public void Timer() => _facade.Timer();

    public void Sides() => _facade.Sides();

    public void Score() => _facade.Score();

    public void Move(bool w, bool a, bool s, bool d) => _facade.Move(w, a, s, d);

    public void Aim(float aimX, float aimY) => _facade.Aim(aimX, aimY);

    public void Arena() => _facade.Arena();

    public void Character(string character) => _facade.Character(character);

    public void Attack() => _facade.Attack();

    public void Attack(float aimX, float aimY) => _facade.Attack(aimX, aimY);

    public void Skill(string slot) => _facade.Skill(slot);

    public void Combat() => _facade.Combat();

    public void Bomb() => _facade.Bomb();

    public void BombThrow() => _facade.BombThrow();

    public void BombPlant(bool held) => _facade.BombPlant(held);

    public void BombDefuse(bool held) => _facade.BombDefuse(held);

    public void CallRemote(string method) => _facade.Rpc(method);

    public void CallRemote(string method, AntraxRpcDelivery delivery) => _facade.Rpc(method, delivery);

    public void CallRemoteId(int peerId, string method) => _facade.RpcId(peerId, method);

    public void CallRemoteId(int peerId, string method, AntraxRpcDelivery delivery) =>
        _facade.RpcId(peerId, method, delivery);

    public static AntraxRpcDelivery DeliveryFor(string method) => AntraxRpcFacade.DeliveryFor(method);

    private void OnCallReceived(AntraxRpcCall call)
    {
        EmitSignal(SignalName.CallReceived, call.SenderPeerId, call.Method, (int)call.Delivery);
    }
}
