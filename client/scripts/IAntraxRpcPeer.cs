namespace Antrax.Client;

/// <summary>
/// Spec call surface the Godot node uses until a bound <c>AntraxRpcPeer</c> is present.
/// Implementations send Antrax packets. They do not use Godot MultiplayerAPI.
/// The facade does not encode payloads. A peer that owns the codec fills the bytes.
/// </summary>
public interface IAntraxRpcPeer
{
    int UniqueId { get; }

    bool IsServer { get; }

    int GetRemoteSenderId();

    event Action<AntraxRpcCall>? CallReceived;

    void Join(string name, string? joinCode);

    void Ping(string probeId);

    void Session();

    void Ready();

    void Unready();

    void Lobby();

    void Phase();

    void Timer();

    void Sides();

    void Score();

    void Move(bool w, bool a, bool s, bool d);

    void Aim(float aimX, float aimY);

    void Arena();

    void Character(string character);

    void Attack(float? aimX, float? aimY);

    void Skill(string slot);

    void Combat();

    void Bomb();

    void BombThrow();

    void BombPlant(bool held);

    void BombDefuse(bool held);

    void Rpc(string method, AntraxRpcDelivery delivery);

    void RpcId(int peerId, string method, AntraxRpcDelivery delivery);
}
