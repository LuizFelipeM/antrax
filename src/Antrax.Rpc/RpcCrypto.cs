using System.Security.Cryptography;
using System.Text;

namespace Antrax.Rpc;

public sealed class RpcServerIdentity : IDisposable
{
    private readonly ECDsa _identity;
    private bool _disposed;

    private RpcServerIdentity(ECDsa identity, byte[] publicKey, string fingerprintHex)
    {
        _identity = identity;
        PublicKey = publicKey;
        FingerprintHex = fingerprintHex;
        Fingerprint = Convert.FromHexString(fingerprintHex);
    }

    public byte[] PublicKey { get; }

    public byte[] Fingerprint { get; }

    public string FingerprintHex { get; }

    public const string PathVariable = "ANTRAX_SERVER_IDENTITY";
    public const string UnreadableMessage = "server identity is unreadable";

    public static RpcServerIdentity Create()
    {
        var identity = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return FromKey(identity);
    }

    /// <summary>
    /// Loads the saved server identity, or creates and stores one on the first start.
    /// A later start of the same server keeps the same fingerprint.
    /// </summary>
    public static RpcServerIdentity LoadOrCreate(string? path = null)
    {
        path = string.IsNullOrWhiteSpace(path) ? ResolvePath() : path.Trim();
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var identityLock = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        if (File.Exists(path))
        {
            return Load(path);
        }

        var created = Create();
        try
        {
            created.Save(path);
            return created;
        }
        catch
        {
            created.Dispose();
            throw;
        }
    }

    public static string ResolvePath()
    {
        var configured = Environment.GetEnvironmentVariable(PathVariable);
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured.Trim();
        }

        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(root))
        {
            root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        }

        return Path.Combine(root, "Antrax", "server-identity");
    }

    private static RpcServerIdentity Load(string path)
    {
        ECDsa? identity = null;
        try
        {
            var bytes = File.ReadAllBytes(path);
            identity = ECDsa.Create();
            identity.ImportPkcs8PrivateKey(bytes, out var read);
            if (read != bytes.Length || identity.KeySize != 256)
            {
                throw new InvalidDataException(UnreadableMessage);
            }

            var loaded = FromKey(identity);
            identity = null;
            return loaded;
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException)
        {
            throw new InvalidDataException(UnreadableMessage, ex);
        }
        finally
        {
            identity?.Dispose();
        }
    }

    private static RpcServerIdentity FromKey(ECDsa identity)
    {
        var publicKey = identity.ExportSubjectPublicKeyInfo();
        var fingerprint = SHA256.HashData(publicKey);
        return new RpcServerIdentity(identity, publicKey, Convert.ToHexString(fingerprint).ToLowerInvariant());
    }

    private void Save(string path)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, _identity.ExportPkcs8PrivateKey());
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        File.Move(temp, path, overwrite: true);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    public byte[] Sign(ReadOnlySpan<byte> transcript)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _identity.SignData(transcript, HashAlgorithmName.SHA256);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _identity.Dispose();
    }
}

public static class RpcFingerprint
{
    public static string FromPublicKey(ReadOnlySpan<byte> publicKey)
    {
        return Convert.ToHexString(SHA256.HashData(publicKey)).ToLowerInvariant();
    }

    public static bool Matches(string expected, string actual)
    {
        var left = Normalize(expected);
        var right = Normalize(actual);
        if (left.Length != RpcProtocol.FingerprintSize * 2 || right.Length != RpcProtocol.FingerprintSize * 2)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(Convert.FromHexString(left), Convert.FromHexString(right));
    }

    public static string Normalize(string value)
    {
        return value.Trim().Replace(":", "", StringComparison.Ordinal).ToLowerInvariant();
    }
}

public static class RpcSeal
{
    public static bool IsSupported => AesGcm.IsSupported;

    public static byte[] Seal(ReadOnlySpan<byte> key, ulong nonceCounter, ReadOnlySpan<byte> associatedData, ReadOnlySpan<byte> plaintext)
    {
        var nonce = NonceBytes(nonceCounter);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[RpcProtocol.AesTagSize];
        using var aes = new AesGcm(key, RpcProtocol.AesTagSize);
        aes.Encrypt(nonce, plaintext, ciphertext, tag, associatedData);
        var packet = new byte[RpcProtocol.AesNonceSize + ciphertext.Length + RpcProtocol.AesTagSize];
        nonce.CopyTo(packet, 0);
        ciphertext.CopyTo(packet, RpcProtocol.AesNonceSize);
        tag.CopyTo(packet, RpcProtocol.AesNonceSize + ciphertext.Length);
        return packet;
    }

    public static byte[] Open(ReadOnlySpan<byte> key, ulong expectedCounter, ReadOnlySpan<byte> associatedData, ReadOnlySpan<byte> packet)
    {
        if (packet.Length < RpcProtocol.AesNonceSize)
        {
            throw new CryptographicException("sealed packet is truncated");
        }

        var expected = NonceBytes(expectedCounter);
        if (!CryptographicOperations.FixedTimeEquals(packet[..RpcProtocol.AesNonceSize], expected))
        {
            throw new CryptographicException("nonce reuse or out of order");
        }

        return Decrypt(key, associatedData, packet);
    }

    public static byte[] Decrypt(ReadOnlySpan<byte> key, ReadOnlySpan<byte> associatedData, ReadOnlySpan<byte> packet)
    {
        if (packet.Length < RpcProtocol.AesNonceSize + RpcProtocol.AesTagSize)
        {
            throw new CryptographicException("sealed packet is truncated");
        }

        var nonce = packet[..RpcProtocol.AesNonceSize];
        if (ReadCounter(nonce) == 0)
        {
            throw new CryptographicException("nonce is malformed");
        }

        var cipherLength = packet.Length - RpcProtocol.AesNonceSize - RpcProtocol.AesTagSize;
        var ciphertext = packet.Slice(RpcProtocol.AesNonceSize, cipherLength);
        var tag = packet[^RpcProtocol.AesTagSize..];
        var plaintext = new byte[cipherLength];
        using var aes = new AesGcm(key, RpcProtocol.AesTagSize);
        aes.Decrypt(nonce, ciphertext, tag, plaintext, associatedData);
        return plaintext;
    }

    public static ulong ReadCounter(ReadOnlySpan<byte> nonceOrPacket)
    {
        if (nonceOrPacket.Length < RpcProtocol.AesNonceSize)
        {
            throw new CryptographicException("sealed packet is truncated");
        }

        var counterBytes = nonceOrPacket.Slice(4, 8);
        if (!BitConverter.IsLittleEndian)
        {
            Span<byte> reversed = stackalloc byte[8];
            counterBytes.CopyTo(reversed);
            reversed.Reverse();
            return BitConverter.ToUInt64(reversed);
        }

        return BitConverter.ToUInt64(counterBytes);
    }

    public static byte[] NonceBytes(ulong counter)
    {
        var nonce = new byte[RpcProtocol.AesNonceSize];
        BitConverter.TryWriteBytes(nonce.AsSpan(4), counter);
        if (!BitConverter.IsLittleEndian)
        {
            nonce.AsSpan(4).Reverse();
        }

        return nonce;
    }
}

/// <summary>
/// Sliding window so a lost or reordered UDP packet does not reject later counters.
/// </summary>
public sealed class RpcNonceWindow
{
    private const int WindowSize = 64;
    private ulong _highest;
    private ulong _seen;

    public bool TryAccept(ulong counter)
    {
        if (counter == 0)
        {
            return false;
        }

        if (_highest == 0)
        {
            _highest = counter;
            _seen = 1;
            return true;
        }

        if (counter > _highest)
        {
            var shift = counter - _highest;
            _seen = shift >= WindowSize ? 1 : (_seen << (int)shift) | 1;
            _highest = counter;
            return true;
        }

        var age = _highest - counter;
        if (age >= WindowSize)
        {
            return false;
        }

        var bit = 1UL << (int)age;
        if ((_seen & bit) != 0)
        {
            return false;
        }

        _seen |= bit;
        return true;
    }
}

public sealed class RpcSessionKeys
{
    public required byte[] ClientToServer { get; init; }

    public required byte[] ServerToClient { get; init; }
}

internal static class RpcHandshakeCrypto
{
    public static ECDiffieHellman CreateEphemeral()
    {
        return ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
    }

    public static RpcSessionKeys Derive(ECDiffieHellman local, ReadOnlySpan<byte> remotePublic, ReadOnlySpan<byte> transcript)
    {
        using var remote = ECDiffieHellman.Create();
        remote.ImportSubjectPublicKeyInfo(remotePublic, out _);
        var secret = local.DeriveRawSecretAgreement(remote.PublicKey);
        var salt = SHA256.HashData(transcript);
        var clientToServer = HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, RpcProtocol.AesKeySize, salt, "antrax-rpc-v1 c2s"u8.ToArray());
        var serverToClient = HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, RpcProtocol.AesKeySize, salt, "antrax-rpc-v1 s2c"u8.ToArray());
        CryptographicOperations.ZeroMemory(secret);
        return new RpcSessionKeys { ClientToServer = clientToServer, ServerToClient = serverToClient };
    }

    public static byte[] Cookie(ReadOnlySpan<byte> secret, ReadOnlySpan<byte> endpoint, ReadOnlySpan<byte> nonce, long window)
    {
        var buffer = new byte[endpoint.Length + nonce.Length + 8];
        endpoint.CopyTo(buffer);
        nonce.CopyTo(buffer.AsSpan(endpoint.Length));
        BitConverter.TryWriteBytes(buffer.AsSpan(endpoint.Length + nonce.Length), window);
        return HMACSHA256.HashData(secret, buffer);
    }

    public static bool CookieMatches(ReadOnlySpan<byte> secret, ReadOnlySpan<byte> endpoint, ReadOnlySpan<byte> nonce, ReadOnlySpan<byte> cookie, long nowUnix)
    {
        if (cookie.Length != RpcProtocol.CookieSize)
        {
            return false;
        }

        var window = nowUnix / RpcProtocol.CookieWindowSeconds;
        var current = Cookie(secret, endpoint, nonce, window);
        var previous = Cookie(secret, endpoint, nonce, window - 1);
        return CryptographicOperations.FixedTimeEquals(current, cookie)
            || CryptographicOperations.FixedTimeEquals(previous, cookie);
    }

    public static byte[] Transcript(params byte[][] parts)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var part in parts)
        {
            sha.AppendData(part);
        }

        return sha.GetHashAndReset();
    }

    public static bool VerifySignature(ReadOnlySpan<byte> publicKey, ReadOnlySpan<byte> transcript, ReadOnlySpan<byte> signature)
    {
        try
        {
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportSubjectPublicKeyInfo(publicKey, out _);
            return ecdsa.VerifyData(transcript, signature, HashAlgorithmName.SHA256);
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    public static byte[] RandomBytes(int length)
    {
        var bytes = new byte[length];
        RandomNumberGenerator.Fill(bytes);
        return bytes;
    }

    public static byte[] EndpointBytes(string remote)
    {
        return Encoding.UTF8.GetBytes(remote);
    }
}
