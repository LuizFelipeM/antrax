namespace Antrax.Rpc;

/// <summary>
/// Resolves the public server fingerprint a client pins before Join.
/// Loopback may read the fingerprint from the local server start.
/// A first join with no saved fingerprint may accept the handshake and store it.
/// </summary>
public static class RpcFingerprintPin
{
    public const string EnvironmentVariable = "ANTRAX_FINGERPRINT";
    public const string ServerLogVariable = "ANTRAX_SERVER_LOG";

    public static bool IsLoopbackHost(string host)
    {
        var trimmed = host.Trim();
        return trimmed is "127.0.0.1" or "localhost";
    }

    public static bool TryNormalize(string? raw, out string fingerprint)
    {
        fingerprint = RpcFingerprint.Normalize(raw ?? "");
        if (fingerprint.Length != RpcProtocol.FingerprintSize * 2)
        {
            return false;
        }

        foreach (var ch in fingerprint)
        {
            var hex = ch is >= '0' and <= '9' or >= 'a' and <= 'f';
            if (!hex)
            {
                return false;
            }
        }

        return true;
    }

    public static string? ReadFromText(string text)
    {
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line)
        {
            if (TryReadLine(line, out var fingerprint))
            {
                return fingerprint;
            }
        }

        return null;
    }

    public static string? TryReadFromFile(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        return ReadFromText(File.ReadAllText(path));
    }

    public static string? TryReadLocalServerStart()
    {
        var explicitLog = Environment.GetEnvironmentVariable(ServerLogVariable);
        if (!string.IsNullOrWhiteSpace(explicitLog))
        {
            var fromExplicit = TryReadFromFile(explicitLog);
            if (fromExplicit is not null)
            {
                return fromExplicit;
            }
        }

        foreach (var candidate in LocalLogCandidates())
        {
            var found = TryReadFromFile(candidate);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    public static bool TryResolve(string host, string? typed, out string fingerprint, out string reason)
    {
        return TryResolve(host, port: 0, typed, out fingerprint, out reason);
    }

    public static bool TryResolve(string host, int port, string? typed, out string fingerprint, out string reason)
    {
        if (!string.IsNullOrWhiteSpace(typed) && !TryNormalize(typed, out _))
        {
            fingerprint = "";
            reason = "Server fingerprint must be 64 hexadecimal characters";
            return false;
        }

        fingerprint = ResolveExpected(host, port, typed) ?? "";
        reason = "";
        return true;
    }

    /// <summary>
    /// Returns the fingerprint that must match this handshake, or null to accept
    /// the first signed fingerprint and save it after a successful handshake.
    /// </summary>
    public static string? ResolveExpected(string host, int port, string? typed)
    {
        if (TryNormalize(typed, out var fromTyped))
        {
            return fromTyped;
        }

        var fromEnv = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (TryNormalize(fromEnv, out var pinnedEnv))
        {
            return pinnedEnv;
        }

        if (port is >= 1 and <= 65535 && RpcFingerprintStore.TryRead(host, port, out var saved))
        {
            return saved;
        }

        if (IsLoopbackHost(host))
        {
            var pinned = TryReadLocalServerStart();
            if (TryNormalize(pinned, out var fromLog))
            {
                return fromLog;
            }
        }

        return null;
    }

    /// <summary>
    /// True when the expected fingerprint is the saved value for this host
    /// and port, so a later build-id mismatch may clear it.
    /// </summary>
    public static bool PinComesFromSavedStore(string host, int port, string? expected)
    {
        return TryNormalize(expected, out var pin)
            && RpcFingerprintStore.TryRead(host, port, out var saved)
            && RpcFingerprint.Matches(saved, pin);
    }

    /// <summary>
    /// True when the saved store pin may be cleared: the client and server
    /// build ids differ, or the saved record has no build id.
    /// </summary>
    public static bool SavedPinMayBeCleared(string host, int port, string serverBuildId)
    {
        return RpcFingerprintStore.SavedEntryLacksBuildId(host, port)
            || !RpcBuildId.Same(RpcBuildId.Current, serverBuildId);
    }

    /// <summary>
    /// Saves the fingerprint from a successful handshake. A client-to-server
    /// build-id mismatch, or a saved record with no build id, clears the
    /// saved value for that host and port first. If the versions match and
    /// another fingerprint is already saved, refuse.
    /// </summary>
    public static void RememberHandshake(string host, int port, string observed, string serverBuildId)
    {
        if (SavedPinMayBeCleared(host, port, serverBuildId))
        {
            RpcFingerprintStore.Clear(host, port);
        }

        RpcFingerprintStore.Remember(host, port, observed, serverBuildId);
        if (RpcFingerprintStore.TryRead(host, port, out var saved)
            && !RpcFingerprint.Matches(saved, observed))
        {
            throw new InvalidDataException(RpcAuthReasons.FingerprintMismatch);
        }
    }

    public static string? TryReadFromEnvironmentOrLogs()
    {
        if (TryNormalize(Environment.GetEnvironmentVariable(EnvironmentVariable), out var fromEnv))
        {
            return fromEnv;
        }

        return TryReadLocalServerStart();
    }

    private static bool TryReadLine(string line, out string fingerprint)
    {
        fingerprint = "";
        const string prefix = "SERVER_FINGERPRINT ";
        var trimmed = line.Trim();
        if (!trimmed.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        return TryNormalize(trimmed[prefix.Length..], out fingerprint);
    }

    private static IEnumerable<string> LocalLogCandidates()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var directory = new DirectoryInfo(start);
            while (directory is not null)
            {
                foreach (var relative in new[]
                         {
                             Path.Combine("logs", "harness", "server.log"),
                             Path.Combine("logs", "packages", "exported-server.log"),
                         })
                {
                    var path = Path.Combine(directory.FullName, relative);
                    if (seen.Add(path))
                    {
                        yield return path;
                    }
                }

                if (File.Exists(Path.Combine(directory.FullName, "Antrax.slnx")))
                {
                    break;
                }

                directory = directory.Parent;
            }
        }
    }
}
