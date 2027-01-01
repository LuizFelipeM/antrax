using System.Security.Cryptography;

namespace Antrax.Rpc;

internal sealed class RpcClientHandshake
{
    private readonly byte[] _clientNonce = RpcHandshakeCrypto.RandomBytes(RpcProtocol.NonceSize);
    private readonly ECDiffieHellman _ephemeral = RpcHandshakeCrypto.CreateEphemeral();
    private byte[]? _helloWithCookie;
    private byte[]? _cookie;
    private byte[]? _serverHello;
    private RpcSessionKeys? _keys;

    public byte[] ClientNonce => _clientNonce;

    public RpcSessionKeys Keys => _keys ?? throw new InvalidOperationException("handshake keys are not ready");

    public string ServerFingerprint { get; private set; } = "";

    public string ServerBuildId { get; private set; } = "";

    public byte[] BuildInitialHello(ushort version)
    {
        return BuildHello(version, cookie: default, includeKey: false);
    }

    public byte[] BuildCookieHello(ushort version, ReadOnlySpan<byte> cookie)
    {
        _cookie = cookie.ToArray();
        _helloWithCookie = BuildHello(version, cookie, includeKey: true);
        return _helloWithCookie;
    }

    public void AcceptServerHello(ReadOnlySpan<byte> body, string? expectedFingerprint, bool pinFromSavedStore, string host, int port)
    {
        var reader = new ByteReader(body);
        var nonce = reader.ReadBytes(RpcProtocol.NonceSize);
        if (!nonce.SequenceEqual(_clientNonce))
        {
            throw new InvalidDataException(RpcAuthReasons.AuthFailed);
        }

        _ = reader.ReadBytes(RpcProtocol.NonceSize);
        var serverEph = reader.ReadBytes(reader.ReadByte()).ToArray();
        var identity = reader.ReadBytes(reader.ReadByte()).ToArray();
        var serverBuildId = reader.ReadString(RpcProtocol.MaxBuildIdBytes);
        if (!RpcBuildId.TryValidate(serverBuildId, out var normalizedBuildId))
        {
            throw new InvalidDataException(RpcAuthReasons.AuthFailed);
        }

        var signature = reader.ReadBytes(reader.ReadByte()).ToArray();
        reader.ExpectEnd();
        var unsignedLength = body.Length - signature.Length - 1;
        if (unsignedLength <= 0)
        {
            throw new InvalidDataException(RpcAuthReasons.AuthFailed);
        }

        _serverHello = body[..unsignedLength].ToArray();
        var transcript = Transcript();
        if (!RpcHandshakeCrypto.VerifySignature(identity, transcript, signature))
        {
            throw new InvalidDataException(RpcAuthReasons.AuthFailed);
        }

        var fingerprint = RpcFingerprint.FromPublicKey(identity);
        var savedPinMayBeCleared = RpcFingerprintPin.SavedPinMayBeCleared(host, port, normalizedBuildId);
        var enforcePin = !pinFromSavedStore || !savedPinMayBeCleared;
        if (enforcePin
            && !string.IsNullOrWhiteSpace(expectedFingerprint)
            && !RpcFingerprint.Matches(expectedFingerprint, fingerprint))
        {
            throw new InvalidDataException(RpcAuthReasons.FingerprintMismatch);
        }

        ServerFingerprint = fingerprint;
        ServerBuildId = normalizedBuildId;
        _keys = RpcHandshakeCrypto.Derive(_ephemeral, serverEph, transcript);
    }

    public byte[] BuildAuthFinish()
    {
        var proof = HMACSHA256.HashData(Keys.ClientToServer, Transcript());
        var prefix = RpcCodec.EncodePrefix(RpcPacketKind.AuthFinish, []);
        var sealedBody = RpcSeal.Seal(Keys.ClientToServer, 1, prefix, proof);
        var packet = new byte[prefix.Length + sealedBody.Length];
        prefix.CopyTo(packet, 0);
        sealedBody.CopyTo(packet, prefix.Length);
        return packet;
    }

    public int ReadAuthOk(ReadOnlySpan<byte> packet)
    {
        if (!RpcCodec.TryReadPrefix(packet, out var kind, out _, out _) || kind != RpcPacketKind.AuthOk)
        {
            throw new InvalidDataException(RpcAuthReasons.AuthFailed);
        }

        var prefix = packet[..RpcProtocol.PrefixSize];
        var opened = RpcSeal.Open(Keys.ServerToClient, 1, prefix, packet[RpcProtocol.PrefixSize..]);
        var reader = new ByteReader(opened);
        var peerId = reader.ReadInt32();
        reader.ExpectEnd();
        if (peerId < 2)
        {
            throw new InvalidDataException(RpcAuthReasons.AuthFailed);
        }

        return peerId;
    }

    public void Dispose()
    {
        _ephemeral.Dispose();
    }

    private byte[] Transcript()
    {
        return RpcHandshakeCrypto.Transcript(_helloWithCookie ?? [], _cookie ?? [], _serverHello ?? []);
    }

    private byte[] BuildHello(ushort version, ReadOnlySpan<byte> cookie, bool includeKey)
    {
        Span<byte> body = stackalloc byte[RpcProtocol.ClientHelloPadSize];
        var writer = new ByteWriter(body);
        writer.WriteBytes(_clientNonce);
        writer.WriteBool(includeKey || cookie.Length > 0);
        if (cookie.Length > 0)
        {
            writer.WriteBytes(cookie);
        }

        writer.WriteBool(includeKey);
        if (includeKey)
        {
            var key = _ephemeral.ExportSubjectPublicKeyInfo();
            writer.WriteByte((byte)key.Length);
            writer.WriteBytes(key);
        }

        while (writer.Length < RpcProtocol.ClientHelloPadSize - RpcProtocol.PrefixSize)
        {
            writer.WriteByte(0);
        }

        var frame = new byte[RpcProtocol.ClientHelloPadSize];
        var prefix = new ByteWriter(frame);
        prefix.WriteBytes(RpcProtocol.Magic);
        prefix.WriteUInt16(version);
        prefix.WriteByte((byte)RpcPacketKind.ClientHello);
        prefix.WriteByte(0);
        prefix.WriteBytes(body[..writer.Length].ToArray());
        return frame;
    }
}

internal sealed class RpcServerHandshake
{
    private readonly RpcServerIdentity _identity;
    private readonly byte[] _cookieSecret;
    private ECDiffieHellman? _ephemeral;
    private byte[]? _helloWithCookie;
    private byte[]? _cookie;
    private byte[]? _serverHello;

    public RpcServerHandshake(RpcServerIdentity identity, byte[] cookieSecret)
    {
        _identity = identity;
        _cookieSecret = cookieSecret;
    }

    public RpcSessionKeys? Keys { get; private set; }

    public DateTime StartedAt { get; } = DateTime.UtcNow;

    public static bool TryReadHello(ReadOnlySpan<byte> frame, out ushort version, out byte[] nonce, out byte[]? cookie, out byte[]? ephemeral)
    {
        version = 0;
        nonce = [];
        cookie = null;
        ephemeral = null;
        if (!RpcCodec.TryReadPrefix(frame, out var kind, out version, out var body) || kind != RpcPacketKind.ClientHello)
        {
            return false;
        }

        try
        {
            var reader = new ByteReader(body);
            nonce = reader.ReadBytes(RpcProtocol.NonceSize).ToArray();
            if (reader.ReadBool())
            {
                cookie = reader.ReadBytes(RpcProtocol.CookieSize).ToArray();
            }

            if (reader.Remaining > 0 && reader.ReadBool())
            {
                var length = reader.ReadByte();
                ephemeral = reader.ReadBytes(length).ToArray();
            }

            return true;
        }
        catch (InvalidDataException)
        {
            version = 0;
            nonce = [];
            cookie = null;
            ephemeral = null;
            return false;
        }
    }

    public byte[] BuildCookie(string remote, ReadOnlySpan<byte> helloFrame, ReadOnlySpan<byte> nonce)
    {
        var window = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / RpcProtocol.CookieWindowSeconds;
        var cookie = RpcHandshakeCrypto.Cookie(_cookieSecret, RpcHandshakeCrypto.EndpointBytes(remote), nonce, window);
        _ = helloFrame;
        Span<byte> body = stackalloc byte[RpcProtocol.NonceSize + RpcProtocol.CookieSize];
        var writer = new ByteWriter(body);
        writer.WriteBytes(nonce);
        writer.WriteBytes(cookie);
        return RpcCodec.EncodePrefix(RpcPacketKind.Cookie, body);
    }

    public bool CookieOk(string remote, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> cookie)
    {
        return RpcHandshakeCrypto.CookieMatches(
            _cookieSecret,
            RpcHandshakeCrypto.EndpointBytes(remote),
            nonce,
            cookie,
            DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    }

    public byte[] BuildServerHello(ReadOnlySpan<byte> helloFrame, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> cookie, ReadOnlySpan<byte> clientEph)
    {
        _helloWithCookie = helloFrame.ToArray();
        _cookie = cookie.ToArray();
        _ephemeral = RpcHandshakeCrypto.CreateEphemeral();
        var serverNonce = RpcHandshakeCrypto.RandomBytes(RpcProtocol.NonceSize);
        var serverEph = _ephemeral.ExportSubjectPublicKeyInfo();
        Span<byte> unsigned = stackalloc byte[RpcProtocol.MaxFrameSize];
        var writer = new ByteWriter(unsigned);
        writer.WriteBytes(nonce);
        writer.WriteBytes(serverNonce);
        writer.WriteByte((byte)serverEph.Length);
        writer.WriteBytes(serverEph);
        writer.WriteByte((byte)_identity.PublicKey.Length);
        writer.WriteBytes(_identity.PublicKey);
        if (!RpcBuildId.TryValidate(RpcBuildId.Current, out var buildId))
        {
            throw new InvalidOperationException("build id is outside the packet bound");
        }

        writer.WriteString(buildId, RpcProtocol.MaxBuildIdBytes);
        var unsignedBody = unsigned[..writer.Length].ToArray();
        var signTranscript = RpcHandshakeCrypto.Transcript(_helloWithCookie, _cookie, unsignedBody);
        var signature = _identity.Sign(signTranscript);
        writer.WriteByte((byte)signature.Length);
        writer.WriteBytes(signature);
        _serverHello = unsignedBody;
        Keys = RpcHandshakeCrypto.Derive(_ephemeral, clientEph, signTranscript);
        return RpcCodec.EncodePrefix(RpcPacketKind.ServerHello, unsigned[..writer.Length]);
    }

    public bool TryOpenAuthFinish(ReadOnlySpan<byte> packet)
    {
        if (Keys is null || !RpcCodec.TryReadPrefix(packet, out var kind, out _, out _) || kind != RpcPacketKind.AuthFinish)
        {
            return false;
        }

        try
        {
            var opened = RpcSeal.Open(Keys.ClientToServer, 1, packet[..RpcProtocol.PrefixSize], packet[RpcProtocol.PrefixSize..]);
            var expected = HMACSHA256.HashData(Keys.ClientToServer, RpcHandshakeCrypto.Transcript(_helloWithCookie ?? [], _cookie ?? [], _serverHello ?? []));
            return opened.Length == expected.Length && CryptographicOperations.FixedTimeEquals(opened, expected);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    public byte[] BuildAuthOk(int peerId)
    {
        if (Keys is null)
        {
            throw new InvalidOperationException("handshake keys are not ready");
        }

        Span<byte> body = stackalloc byte[4];
        var writer = new ByteWriter(body);
        writer.WriteInt32(peerId);
        var prefix = RpcCodec.EncodePrefix(RpcPacketKind.AuthOk, []);
        var sealedBody = RpcSeal.Seal(Keys.ServerToClient, 1, prefix, body);
        var packet = new byte[prefix.Length + sealedBody.Length];
        prefix.CopyTo(packet, 0);
        sealedBody.CopyTo(packet, prefix.Length);
        return packet;
    }

    public void Dispose()
    {
        _ephemeral?.Dispose();
    }
}

public static class RpcRefuse
{
    public static byte[] Encode(string reason)
    {
        Span<byte> body = stackalloc byte[RpcProtocol.MaxRefusalBytes + 1];
        var writer = new ByteWriter(body);
        writer.WriteString(reason, RpcProtocol.MaxRefusalBytes);
        return RpcCodec.EncodePrefix(RpcPacketKind.AuthRefuse, body[..writer.Length]);
    }

    public static string Decode(ReadOnlySpan<byte> body)
    {
        var reader = new ByteReader(body);
        return reader.ReadString(RpcProtocol.MaxRefusalBytes);
    }
}
