using System.Security.Cryptography;
using System.Text;
using Antrax.Protocol;
using Antrax.Rpc;

namespace Antrax.UnitTests;

public sealed class UdpRpcTests
{
    [Fact]
    public void MethodIdsMatchThePinnedTable()
    {
        Assert.Equal(16, (ushort)RpcMethodId.Join);
        Assert.Equal(26, (ushort)RpcMethodId.Move);
        Assert.Equal(27, (ushort)RpcMethodId.Aim);
        Assert.Equal(48, (ushort)RpcMethodId.JoinAck);
        Assert.Equal(56, (ushort)RpcMethodId.ArenaState);
        Assert.Equal(59, (ushort)RpcMethodId.Refusal);
        Assert.Equal(3, RpcProtocol.Version);
        Assert.Equal(1, (byte)RpcDelivery.Reliable);
        Assert.Equal(3, (byte)RpcDelivery.UnreliableOrdered);
    }

    [Fact]
    public void EveryListedPayloadRoundTrips()
    {
        RoundTrip(new ProtocolMessage { Type = MessageTypes.Join, Name = "ada", JoinCode = "abcdefgh" });
        RoundTrip(new ProtocolMessage { Type = MessageTypes.Join, Name = "ada", ReconnectToken = "ab" });
        RoundTrip(new ProtocolMessage { Type = MessageTypes.Join, Name = "ada" });
        RoundTrip(new ProtocolMessage { Type = MessageTypes.Ping, Id = "probe" });
        RoundTrip(new ProtocolMessage { Type = MessageTypes.Move, W = true, A = false, S = true, D = false });
        RoundTrip(new ProtocolMessage { Type = MessageTypes.Aim, AimX = 1.5, AimY = -2.25 });
        RoundTrip(new ProtocolMessage { Type = MessageTypes.Character, Character = "brakk" });
        RoundTrip(new ProtocolMessage { Type = MessageTypes.Attack, AimX = 3, AimY = 4 });
        RoundTrip(new ProtocolMessage { Type = MessageTypes.Attack });
        RoundTrip(new ProtocolMessage { Type = MessageTypes.Skill, Slot = "q" });
        RoundTrip(new ProtocolMessage { Type = MessageTypes.Skill, Slot = "space", AimX = 1, AimY = 2, Held = true });
        RoundTrip(new ProtocolMessage { Type = MessageTypes.Skill, Slot = "f", Held = false });
        RoundTrip(new ProtocolMessage { Type = MessageTypes.BombPlant, Held = true });
        RoundTrip(new ProtocolMessage { Type = MessageTypes.JoinAck, Ok = true, PlayerId = 7, Name = "ada", ReconnectToken = "cd" });
        RoundTrip(new ProtocolMessage { Type = MessageTypes.Pong, Id = "probe", PlayerId = 7 });
        RoundTrip(new ProtocolMessage
        {
            Type = MessageTypes.SessionState,
            Players = [new SessionPlayer { PlayerId = 1, Name = "ada" }],
        });
        RoundTrip(new ProtocolMessage
        {
            Type = MessageTypes.LobbyState,
            Phase = LobbyPhases.Lobby,
            Players = [new SessionPlayer { PlayerId = 1, Name = "ada", Ready = true }],
        });
        RoundTrip(new ProtocolMessage
        {
            Type = MessageTypes.Phase,
            Phase = MatchPhases.RoundLive,
            CanFight = true,
            Round = 2,
            Side = LobbySides.Conquer,
        });
        RoundTrip(new ProtocolMessage { Type = MessageTypes.Timer, Timer = 12 });
        RoundTrip(new ProtocolMessage
        {
            Type = MessageTypes.Sides,
            Swapped = false,
            Players = [new SessionPlayer { PlayerId = 1, Name = "ada", Ready = true, Side = LobbySides.Protect, CanPlay = true }],
        });
        RoundTrip(new ProtocolMessage { Type = MessageTypes.Score, ConquerScore = 1, ProtectScore = 2 });
        RoundTrip(ArenaMessage(push: true));
        RoundTrip(ArenaMessage(push: false));
        var combat = ArenaMessage(push: false);
        combat.Type = MessageTypes.Combat;
        combat.Side = LobbySides.Protect;
        combat.RoundEndCause = RoundEndOrder.Timer;
        RoundTrip(combat);
        RoundTrip(new ProtocolMessage
        {
            Type = MessageTypes.Bomb,
            Push = true,
            Tick = 9,
            Phase = MatchPhases.RoundLive,
            BombState = BombStates.Floor,
            BombAction = BombActions.None,
            X = BombRules.SpawnX,
            Y = BombRules.SpawnY,
        });
        RoundTrip(new ProtocolMessage { Type = MessageTypes.Error, Error = "invalid join code" });
        RoundTrip(new ProtocolMessage { Type = MessageTypes.Ready });
        PlaytestNumbers.Reload();
        RoundTrip(new ProtocolMessage { Type = MessageTypes.CyberCredits });
        RoundTrip(new ProtocolMessage { Type = MessageTypes.Items });
        RoundTrip(new ProtocolMessage { Type = MessageTypes.Purchases, Purchase = PurchaseActions.Buy, Item = "crystal-chip" });
        RoundTrip(new ProtocolMessage
        {
            Type = MessageTypes.Items,
            Phase = MatchPhases.MatchStart,
            CanBuy = true,
            CyberCredits = 400,
            SaveCredits = 400,
            SaveBonus = 100,
            ItemSlots = 3,
            Catalog = PlaytestNumbers.Current.Items.Select(CatalogEntry.From).ToList(),
            StorePlayers =
            [
                new StorePlayer { PlayerId = 1, CyberCredits = 400, Items = ["crystal-chip"] },
                new StorePlayer { PlayerId = 2, Items = [] },
            ],
        });
    }

    [Fact]
    public void TruncatedClientHelloDoesNotThrow()
    {
        var truncated = new byte[RpcProtocol.PrefixSize];
        RpcProtocol.Magic.CopyTo(truncated);
        truncated[4] = 1;
        truncated[6] = (byte)RpcPacketKind.ClientHello;
        Assert.False(RpcServerHandshake.TryReadHello(truncated, out _, out _, out _, out _));
    }

    [Fact]
    public void TruncatedUnknownAndWrongVersionFramesFail()
    {
        var payload = RpcCodec.EncodePayload(new ProtocolMessage { Type = MessageTypes.Ping, Id = "probe" }, out var method, out _);
        var frame = RpcCodec.EncodeRpc(RpcDelivery.Reliable, RpcChannel.Control, method, 1, payload);
        Assert.False(RpcCodec.TryReadPrefix(frame.AsSpan(0, 4), out _, out _, out _));
        Assert.Throws<InvalidDataException>(() => RpcCodec.DecodeRpc(frame.AsSpan(RpcProtocol.PrefixSize, 3)));
        Assert.Throws<InvalidDataException>(() => RpcCodec.DecodePayload(RpcMethodId.Ping, payload.AsSpan(0, 1)));
        Assert.Throws<InvalidDataException>(() => RpcCodec.DecodeRpc(new byte[] { 1, 0, 99, 0, 1, 0, 0, 0, 0, 0 }));
        frame[4] = 99;
        Assert.True(RpcCodec.TryReadPrefix(frame, out _, out var version, out _));
        Assert.NotEqual(RpcProtocol.Version, version);
    }

    [Fact]
    public void GoldenJoinPacketKeepsMethodIdAndVersion()
    {
        var payload = RpcCodec.EncodePayload(new ProtocolMessage { Type = MessageTypes.Join, Name = "ada" }, out var method, out _);
        var frame = RpcCodec.EncodeRpc(RpcDelivery.Reliable, RpcChannel.Control, method, 1, payload);
        Assert.Equal((byte)'A', frame[0]);
        Assert.Equal((byte)'N', frame[1]);
        Assert.Equal((byte)'R', frame[2]);
        Assert.Equal((byte)'X', frame[3]);
        Assert.Equal(3, frame[4] | (frame[5] << 8));
        Assert.Equal((byte)RpcPacketKind.Rpc, frame[6]);
        Assert.Equal(16, frame[10] | (frame[11] << 8));
    }

    [Fact]
    public void SealHidesJoinCodeAndRejectsAFlippedByte()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var join = RpcCodec.EncodePayload(
            new ProtocolMessage { Type = MessageTypes.Join, Name = "ada", JoinCode = "throwaway-code" },
            out var method,
            out _);
        var frame = RpcCodec.EncodeRpc(RpcDelivery.Reliable, RpcChannel.Control, method, 1, join);
        var first = RpcSeal.Seal(key, 1, frame.AsSpan(0, RpcProtocol.PrefixSize), frame);
        var second = RpcSeal.Seal(key, 2, frame.AsSpan(0, RpcProtocol.PrefixSize), frame);
        Assert.NotEqual(first, second);
        var utf8 = Encoding.UTF8.GetBytes("throwaway-code");
        Assert.DoesNotContain(Convert.ToHexString(utf8), Convert.ToHexString(first), StringComparison.Ordinal);
        Assert.DoesNotContain("joinCode", Encoding.UTF8.GetString(first), StringComparison.Ordinal);
        var opened = RpcSeal.Open(key, 1, frame.AsSpan(0, RpcProtocol.PrefixSize), first);
        Assert.Equal(frame, opened);
        first[20] ^= 0xFF;
        Assert.ThrowsAny<CryptographicException>(() => RpcSeal.Open(key, 1, frame.AsSpan(0, RpcProtocol.PrefixSize), first));
        Assert.ThrowsAny<CryptographicException>(() => RpcSeal.Open(key, 9, frame.AsSpan(0, RpcProtocol.PrefixSize), second));
    }

    [Fact]
    public void DecryptAcceptsALaterNonceBeforeAnEarlierOne()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var payload = RpcCodec.EncodePayload(new ProtocolMessage { Type = MessageTypes.Ping, Id = "probe" }, out var method, out _);
        var frame = RpcCodec.EncodeRpc(RpcDelivery.Reliable, RpcChannel.Control, method, 1, payload);
        var first = RpcSeal.Seal(key, 2, frame.AsSpan(0, RpcProtocol.PrefixSize), frame);
        var second = RpcSeal.Seal(key, 3, frame.AsSpan(0, RpcProtocol.PrefixSize), frame);
        var window = new RpcNonceWindow();
        var openedLater = RpcSeal.Decrypt(key, frame.AsSpan(0, RpcProtocol.PrefixSize), second);
        Assert.True(window.TryAccept(RpcSeal.ReadCounter(second)));
        var openedEarlier = RpcSeal.Decrypt(key, frame.AsSpan(0, RpcProtocol.PrefixSize), first);
        Assert.True(window.TryAccept(RpcSeal.ReadCounter(first)));
        Assert.False(window.TryAccept(RpcSeal.ReadCounter(first)));
        Assert.Equal(frame, openedLater);
        Assert.Equal(frame, openedEarlier);
    }

    [Fact]
    public void FingerprintPinReadsTheLocalServerStartLine()
    {
        using var identity = RpcServerIdentity.Create();
        var text = $"SERVER_FINGERPRINT {identity.FingerprintHex}\nSERVER_READY host=127.0.0.1 port=17777\n";
        Assert.Equal(identity.FingerprintHex, RpcFingerprintPin.ReadFromText(text));
        Assert.True(RpcFingerprintPin.TryResolve("203.0.113.10", identity.FingerprintHex, out var resolved, out _));
        Assert.Equal(identity.FingerprintHex, resolved);
        Assert.False(RpcFingerprintPin.TryResolve("203.0.113.10", "not-hex", out _, out var reason));
        Assert.Equal("Server fingerprint must be 64 hexadecimal characters", reason);
    }

    [Fact]
    public void SavedFingerprintIsKeptPerHostAndPort()
    {
        var previous = Environment.GetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable);
        var previousPin = Environment.GetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable);
        var directory = Path.Combine(Path.GetTempPath(), "antrax-fingerprint-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            Environment.SetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable, directory);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable, null);
            using var first = RpcServerIdentity.Create();
            using var second = RpcServerIdentity.Create();
            Assert.Null(RpcFingerprintPin.ResolveExpected("203.0.113.10", 17777, typed: null));
            RpcFingerprintStore.Remember("203.0.113.10", 17777, first.FingerprintHex);
            Assert.True(RpcFingerprintStore.TryRead("203.0.113.10", 17777, out var saved));
            Assert.Equal(first.FingerprintHex, saved);
            Assert.False(RpcFingerprintStore.TryRead("203.0.113.10", 17778, out _));
            Assert.False(RpcFingerprintStore.TryRead("203.0.113.11", 17777, out _));
            Assert.Equal(first.FingerprintHex, RpcFingerprintPin.ResolveExpected("203.0.113.10", 17777, typed: null));

            RpcFingerprintStore.Remember("203.0.113.10", 17777, second.FingerprintHex);
            Assert.True(RpcFingerprintStore.TryRead("203.0.113.10", 17777, out saved));
            Assert.Equal(first.FingerprintHex, saved);

            RpcFingerprintStore.Clear("203.0.113.10", 17777);
            Assert.False(RpcFingerprintStore.TryRead("203.0.113.10", 17777, out _));
            Assert.Null(RpcFingerprintPin.ResolveExpected("203.0.113.10", 17777, typed: null));
        }
        finally
        {
            Environment.SetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable, previous);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable, previousPin);
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void StaleDockerCheckLogDoesNotPinLoopbackJoins()
    {
        var previousDir = Environment.GetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable);
        var previousPin = Environment.GetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable);
        var previousLog = Environment.GetEnvironmentVariable(RpcFingerprintPin.ServerLogVariable);
        var previousCwd = Directory.GetCurrentDirectory();
        var repo = Path.Combine(Path.GetTempPath(), "antrax-docker-log-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(repo, "logs", "docker"));
            File.WriteAllText(Path.Combine(repo, "Antrax.slnx"), "");
            using var stale = RpcServerIdentity.Create();
            File.WriteAllText(
                Path.Combine(repo, "logs", "docker", "server.log"),
                $"SERVER_FINGERPRINT {stale.FingerprintHex}\nSERVER_READY host=0.0.0.0 port=17777\n");
            Environment.SetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable, Path.Combine(repo, "store"));
            Environment.SetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable, null);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.ServerLogVariable, null);
            Directory.SetCurrentDirectory(repo);

            Assert.Null(RpcFingerprintPin.ResolveExpected("127.0.0.1", 17777, typed: null));
        }
        finally
        {
            Directory.SetCurrentDirectory(previousCwd);
            Environment.SetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable, previousDir);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable, previousPin);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.ServerLogVariable, previousLog);
            if (Directory.Exists(repo))
            {
                Directory.Delete(repo, recursive: true);
            }
        }
    }

    [Fact]
    public void SavedFingerprintBeatsALocalHarnessLogOnLoopback()
    {
        var previousDir = Environment.GetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable);
        var previousPin = Environment.GetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable);
        var previousLog = Environment.GetEnvironmentVariable(RpcFingerprintPin.ServerLogVariable);
        var previousCwd = Directory.GetCurrentDirectory();
        var repo = Path.Combine(Path.GetTempPath(), "antrax-saved-over-log-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(repo, "logs", "harness"));
            File.WriteAllText(Path.Combine(repo, "Antrax.slnx"), "");
            using var fromLog = RpcServerIdentity.Create();
            using var saved = RpcServerIdentity.Create();
            File.WriteAllText(
                Path.Combine(repo, "logs", "harness", "server.log"),
                $"SERVER_FINGERPRINT {fromLog.FingerprintHex}\nSERVER_READY host=127.0.0.1 port=17777\n");
            var storeDir = Path.Combine(repo, "store");
            Environment.SetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable, storeDir);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable, null);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.ServerLogVariable, null);
            Directory.SetCurrentDirectory(repo);
            RpcFingerprintStore.Remember("127.0.0.1", 17777, saved.FingerprintHex);

            Assert.Equal(saved.FingerprintHex, RpcFingerprintPin.ResolveExpected("127.0.0.1", 17777, typed: null));
        }
        finally
        {
            Directory.SetCurrentDirectory(previousCwd);
            Environment.SetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable, previousDir);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable, previousPin);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.ServerLogVariable, previousLog);
            if (Directory.Exists(repo))
            {
                Directory.Delete(repo, recursive: true);
            }
        }
    }

    [Fact]
    public void SavedFingerprintStoreReadsTheOldStringFormat()
    {
        var previous = Environment.GetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable);
        var directory = Path.Combine(Path.GetTempPath(), "antrax-fingerprint-legacy-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            Environment.SetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable, directory);
            using var identity = RpcServerIdentity.Create();
            File.WriteAllText(
                Path.Combine(directory, "server-fingerprints.json"),
                $"{{\"203.0.113.10:17777\":\"{identity.FingerprintHex}\"}}");
            Assert.True(RpcFingerprintStore.TryRead("203.0.113.10", 17777, out var saved, out var version));
            Assert.Equal(identity.FingerprintHex, saved);
            Assert.Equal("", version);
            Assert.True(RpcFingerprintStore.SavedEntryLacksBuildId("203.0.113.10", 17777));
            Assert.True(RpcFingerprintPin.SavedPinMayBeCleared("203.0.113.10", 17777, RpcBuildId.Current));
        }
        finally
        {
            Environment.SetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable, previous);
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ClientAndServerShareTheJoinScreenBuildId()
    {
        Assert.False(string.IsNullOrWhiteSpace(RpcBuildId.Current));
        Assert.True(RpcBuildId.TryValidate(RpcBuildId.Current, out var buildId));
        Assert.Equal(RpcBuildId.Current, buildId);
        Assert.True(RpcBuildId.Same(RpcBuildId.Current, buildId));
        Assert.False(RpcBuildId.Same(RpcBuildId.Current, "other-build"));
    }

    [Fact]
    public void SavedServerIdentityKeepsTheSameFingerprintAcrossLoads()
    {
        var directory = Path.Combine(Path.GetTempPath(), "antrax-identity-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "server-identity");
        try
        {
            using var first = RpcServerIdentity.LoadOrCreate(path);
            using var second = RpcServerIdentity.LoadOrCreate(path);
            Assert.Equal(first.FingerprintHex, second.FingerprintHex);
            Assert.Equal(first.PublicKey, second.PublicKey);
            using var other = RpcServerIdentity.LoadOrCreate(Path.Combine(directory, "other-identity"));
            Assert.NotEqual(first.FingerprintHex, other.FingerprintHex);

            File.WriteAllBytes(path, [1, 2, 3, 4]);
            var unreadable = Assert.Throws<InvalidDataException>(() => RpcServerIdentity.LoadOrCreate(path));
            Assert.Equal(RpcServerIdentity.UnreadableMessage, unreadable.Message);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void FingerprintIsSha256OfTheIdentityPublicKey()
    {
        using var identity = RpcServerIdentity.Create();
        Assert.Equal(RpcFingerprint.FromPublicKey(identity.PublicKey), identity.FingerprintHex);
        Assert.True(RpcFingerprint.Matches(identity.FingerprintHex, identity.FingerprintHex.ToUpperInvariant()));
        Assert.False(RpcFingerprint.Matches(identity.FingerprintHex, new string('0', 64)));
        var transcript = "transcript"u8.ToArray();
        var signature = identity.Sign(transcript);
        Assert.True(RpcHandshakeVerify(identity.PublicKey, transcript, signature));
        signature[0] ^= 0xFF;
        Assert.False(RpcHandshakeVerify(identity.PublicKey, transcript, signature));
    }

    [Fact]
    public void CookieCheckAcceptsTheCurrentWindowAndRejectsAWrongCookie()
    {
        var secret = RandomNumberGenerator.GetBytes(32);
        var endpoint = "127.0.0.1:9"u8.ToArray();
        var nonce = RandomNumberGenerator.GetBytes(16);
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var cookie = RpcHandshakeCryptoCookie(secret, endpoint, nonce, now / RpcProtocol.CookieWindowSeconds);
        Assert.True(CookieMatches(secret, endpoint, nonce, cookie, now));
        cookie[0] ^= 0xFF;
        Assert.False(CookieMatches(secret, endpoint, nonce, cookie, now));
    }

    [Fact]
    public void LocalRefuseKeepsCurrentCheatStrings()
    {
        Assert.True(UdpGameClient.TryLocalRefuse(
            new ProtocolMessage { Type = MessageTypes.Move, X = 1, Y = 2, W = true },
            out var position));
        Assert.Equal("client cannot set position", position.Error);
        Assert.True(UdpGameClient.TryLocalRefuse(
            new ProtocolMessage { Type = MessageTypes.Ping, Id = "x", JoinCode = "abcdefgh" },
            out var joinCode));
        Assert.Equal("joinCode is only allowed on join", joinCode.Error);
    }

    private static void RoundTrip(ProtocolMessage message)
    {
        var payload = RpcCodec.EncodePayload(message, out var method, out var push);
        var frame = RpcCodec.EncodeRpc(
            RpcDeliveryMap.ForMethod(method, push).Delivery,
            RpcDeliveryMap.ForMethod(method, push).Channel,
            method,
            1,
            payload);
        Assert.True(RpcCodec.TryReadPrefix(frame, out var kind, out var version, out var body));
        Assert.Equal(RpcPacketKind.Rpc, kind);
        Assert.Equal(RpcProtocol.Version, version);
        var decoded = RpcCodec.DecodeRpc(body);
        Assert.Equal(method, decoded.Method);
        var restored = RpcCodec.DecodePayload(decoded.Method, decoded.Payload.Span);
        Assert.Equal(message.Type, restored.Type);
        Assert.Equal(message.Name, restored.Name);
        Assert.Equal(message.JoinCode, restored.JoinCode);
        Assert.Equal(message.ReconnectToken, restored.ReconnectToken);
        Assert.Equal(message.Id, restored.Id);
        Assert.Equal(message.Error, restored.Error);
        Assert.Equal(message.PlayerId, restored.PlayerId);
        if (message.AimX is not null)
        {
            Assert.Equal((float)message.AimX.Value, (float)restored.AimX!.Value);
        }
    }

    private static ProtocolMessage ArenaMessage(bool push)
    {
        return new ProtocolMessage
        {
            Type = MessageTypes.Arena,
            Push = push ? true : null,
            Tick = 4,
            Phase = MatchPhases.RoundLive,
            CanFight = true,
            Players =
            [
                new SessionPlayer
                {
                    PlayerId = 1,
                    Name = "ada",
                    Side = LobbySides.Conquer,
                    OnMap = true,
                    Character = "vexa",
                    X = -16,
                    Y = 0,
                    AimX = 1,
                    AimY = 0,
                    Health = 210,
                    MaxHealth = 210,
                    SkillRmb = 0,
                    SkillQ = 1.5,
                    SkillE = 0,
                    SkillSpace = 0,
                    SkillF = 0,
                    Charges = 1,
                    Shield = 0,
                    Alive = true,
                    Cooldown = 0.5,
                    AttackCount = 2,
                },
            ],
            Projectiles =
            [
                new ProjectileState { ProjectileId = 3, OwnerId = 1, Character = "vexa", X = 1, Y = 2 },
            ],
        };
    }

    private static bool RpcHandshakeVerify(byte[] publicKey, byte[] transcript, byte[] signature)
    {
        using var ecdsa = ECDsa.Create();
        ecdsa.ImportSubjectPublicKeyInfo(publicKey, out _);
        return ecdsa.VerifyData(transcript, signature, HashAlgorithmName.SHA256);
    }

    private static byte[] RpcHandshakeCryptoCookie(byte[] secret, byte[] endpoint, byte[] nonce, long window)
    {
        var buffer = new byte[endpoint.Length + nonce.Length + 8];
        endpoint.CopyTo(buffer, 0);
        nonce.CopyTo(buffer, endpoint.Length);
        BitConverter.TryWriteBytes(buffer.AsSpan(endpoint.Length + nonce.Length), window);
        return HMACSHA256.HashData(secret, buffer);
    }

    private static bool CookieMatches(byte[] secret, byte[] endpoint, byte[] nonce, byte[] cookie, long now)
    {
        var window = now / RpcProtocol.CookieWindowSeconds;
        var current = RpcHandshakeCryptoCookie(secret, endpoint, nonce, window);
        var previous = RpcHandshakeCryptoCookie(secret, endpoint, nonce, window - 1);
        return CryptographicOperations.FixedTimeEquals(current, cookie)
            || CryptographicOperations.FixedTimeEquals(previous, cookie);
    }
}
