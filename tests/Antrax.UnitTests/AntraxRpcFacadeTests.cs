using System.Reflection;
using Antrax.Client;
using Antrax.Protocol;

namespace Antrax.UnitTests;

public sealed class AntraxRpcFacadeTests
{
    [Fact]
    public void NamedCallsUsePinnedDeliveryAndStayOffGodotMultiplayer()
    {
        var peer = new RecordingPeer();
        var facade = new AntraxRpcFacade();
        facade.Bind(peer);

        facade.Join("ada", "playtest-code");
        facade.Move(true, false, false, true);
        facade.Aim(1.5f, -2f);
        facade.Attack(0.25f, 0.5f);
        facade.Rpc(MessageTypes.Ready);

        Assert.Equal(AntraxRpcDelivery.Reliable, AntraxRpcFacade.DeliveryFor(MessageTypes.Join));
        Assert.Equal(AntraxRpcDelivery.UnreliableOrdered, AntraxRpcFacade.DeliveryFor(MessageTypes.Move));
        Assert.Equal(AntraxRpcDelivery.UnreliableOrdered, AntraxRpcFacade.DeliveryFor(MessageTypes.Aim));
        Assert.Equal(AntraxRpcDelivery.Reliable, AntraxRpcFacade.DeliveryFor(MessageTypes.Attack));
        Assert.False(AntraxRpcFacade.CallLocal);
        Assert.Equal(
            [
                "join:ada",
                "move:True,False,False,True",
                "aim:1.5,-2",
                "attack:0.25,0.5",
                "rpc:ready:Reliable",
            ],
            peer.Calls);
        Assert.Equal("playtest-code", peer.LastJoinCode);
        Assert.DoesNotContain("playtest-code", string.Join('\n', peer.Calls), StringComparison.Ordinal);
    }

    [Fact]
    public void MismatchedDeliveryUnknownMethodAndClientRelayAreRefused()
    {
        var peer = new RecordingPeer();
        var facade = new AntraxRpcFacade();
        facade.Bind(peer);

        var arguments = Assert.Throws<InvalidOperationException>(() => facade.Rpc(MessageTypes.Move));
        Assert.Equal("move needs its named arguments", arguments.Message);

        var delivery = Assert.Throws<InvalidOperationException>(() => facade.Rpc(MessageTypes.Ready, AntraxRpcDelivery.UnreliableOrdered));
        Assert.Equal("ready must use reliable", delivery.Message);

        var unknown = Assert.Throws<InvalidOperationException>(() => facade.Rpc("explode"));
        Assert.Equal("unknown or refused method explode", unknown.Message);

        var relay = Assert.Throws<InvalidOperationException>(() => facade.RpcId(3, MessageTypes.Ready));
        Assert.Equal("clients send calls to the server", relay.Message);

        Assert.Empty(peer.Calls);
    }

    [Fact]
    public void GetRemoteSenderIdReadsTheBoundPeerAndUnboundCallsFail()
    {
        var peer = new RecordingPeer { RemoteSenderId = AntraxRpcFacade.ServerPeerId };
        var facade = new AntraxRpcFacade();
        var missing = Assert.Throws<InvalidOperationException>(() => facade.GetRemoteSenderId());
        Assert.Equal("rpc peer is not bound", missing.Message);

        facade.Bind(peer);
        Assert.Equal(1, facade.GetRemoteSenderId());
        Assert.Equal(2, facade.UniqueId);

        AntraxRpcCall? seen = null;
        facade.CallReceived += call => seen = call;
        peer.Receive(new AntraxRpcCall(1, MessageTypes.JoinAck, AntraxRpcDelivery.Reliable, ReadOnlyMemory<byte>.Empty));
        Assert.Equal(MessageTypes.JoinAck, seen?.Method);
        Assert.Equal(1, seen?.SenderPeerId);
    }

    [Fact]
    public void LiveLobbyAndArenaUseUdpAndDoNotConstructTheFacade()
    {
        var root = FindRepoRoot();
        foreach (var relative in new[]
                 {
                     Path.Combine("client", "scripts", "ClientLobbySession.cs"),
                     Path.Combine("client", "scripts", "ArenaPlay.cs"),
                     Path.Combine("client", "scenes", "main.tscn"),
                     Path.Combine("client", "scenes", "arena.tscn"),
                     Path.Combine("client", "project.godot"),
                 })
        {
            var text = File.ReadAllText(Path.Combine(root, relative));
            Assert.DoesNotContain("AntraxRpc", text, StringComparison.Ordinal);
        }

        var lobby = File.ReadAllText(Path.Combine(root, "client", "scripts", "ClientLobbySession.cs"));
        Assert.Contains("UdpGameClient", lobby, StringComparison.Ordinal);
        Assert.DoesNotContain("TcpGameClient", lobby, StringComparison.Ordinal);
        Assert.Contains("Fingerprint", lobby, StringComparison.Ordinal);
    }

    [Fact]
    public void BindingCallsPeerRpcAndMapsMethodIdsOntoMessageNames()
    {
        var root = FindRepoRoot();
        var binding = File.ReadAllText(Path.Combine(root, "client", "scripts", "AntraxRpcPeerBinding.cs"));
        Assert.Contains("_peer.Rpc(", binding, StringComparison.Ordinal);
        Assert.Contains("_peer.RpcId(", binding, StringComparison.Ordinal);
        Assert.Contains("RpcCodec.EncodePayload", binding, StringComparison.Ordinal);
        Assert.Contains("RpcMethods.ToMessageType", binding, StringComparison.Ordinal);
        Assert.DoesNotContain("_peer.Join(", binding, StringComparison.Ordinal);
        Assert.DoesNotContain("_peer.Move(", binding, StringComparison.Ordinal);
        Assert.DoesNotContain("_peer.Aim(", binding, StringComparison.Ordinal);
        Assert.DoesNotContain("method.ToString()", binding, StringComparison.Ordinal);

        var project = File.ReadAllText(Path.Combine(root, "client", "Antrax.Client.csproj"));
        Assert.Contains("ANTRAX_RPC", project, StringComparison.Ordinal);

        var rpcProject = Path.Combine(root, "src", "Antrax.Rpc", "Antrax.Rpc.csproj");
        var bindingType = typeof(AntraxRpcNode).Assembly.GetType("Antrax.Client.AntraxRpcPeerBinding");
        if (!File.Exists(rpcProject))
        {
            Assert.Null(bindingType);
            return;
        }

        Assert.Contains("Antrax.Rpc.csproj", project, StringComparison.Ordinal);
        Assert.NotNull(bindingType);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Antrax.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Antrax.slnx was not found above the test output.");
    }

    private sealed class RecordingPeer : IAntraxRpcPeer
    {
        public List<string> Calls { get; } = [];

        public string? LastJoinCode { get; private set; }

        public int UniqueId { get; init; } = 2;

        public bool IsServer { get; init; }

        public int RemoteSenderId { get; init; }

        public event Action<AntraxRpcCall>? CallReceived;

        public int GetRemoteSenderId() => RemoteSenderId;

        public void Join(string name, string? joinCode)
        {
            LastJoinCode = joinCode;
            Calls.Add($"join:{name}");
        }

        public void Ping(string probeId) => Calls.Add($"ping:{probeId}");

        public void Session() => Calls.Add("session");

        public void Ready() => Calls.Add("ready");

        public void Unready() => Calls.Add("unready");

        public void Lobby() => Calls.Add("lobby");

        public void Phase() => Calls.Add("phase");

        public void Timer() => Calls.Add("timer");

        public void Sides() => Calls.Add("sides");

        public void Score() => Calls.Add("score");

        public void Move(bool w, bool a, bool s, bool d) => Calls.Add($"move:{w},{a},{s},{d}");

        public void Aim(float aimX, float aimY) => Calls.Add($"aim:{aimX},{aimY}");

        public void Arena() => Calls.Add("arena");

        public void Character(string character) => Calls.Add($"character:{character}");

        public void Attack(float? aimX, float? aimY) => Calls.Add($"attack:{aimX},{aimY}");

        public void Skill(string slot) => Calls.Add($"skill:{slot}");

        public void Combat() => Calls.Add("combat");

        public void Bomb() => Calls.Add("bomb");

        public void BombThrow() => Calls.Add("bomb_throw");

        public void BombPlant(bool held) => Calls.Add($"bomb_plant:{held}");

        public void BombDefuse(bool held) => Calls.Add($"bomb_defuse:{held}");

        public void Rpc(string method, AntraxRpcDelivery delivery) => Calls.Add($"rpc:{method}:{delivery}");

        public void RpcId(int peerId, string method, AntraxRpcDelivery delivery) =>
            Calls.Add($"rpc_id:{peerId}:{method}:{delivery}");

        public void Receive(AntraxRpcCall call) => CallReceived?.Invoke(call);
    }
}
