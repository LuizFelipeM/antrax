using System.Text.Json;

namespace Antrax.Rpc;

/// <summary>
/// Saves the first server fingerprint seen for each host and port.
/// A later different fingerprint is refused before Join when the client
/// and server present the same build id.
/// </summary>
public static class RpcFingerprintStore
{
    public const string DirectoryVariable = "ANTRAX_FINGERPRINT_DIR";
    public const string UnreadableMessage = "saved server fingerprint store is unreadable";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static readonly object Gate = new();

    public static string Key(string host, int port)
    {
        var trimmed = host.Trim();
        if (RpcFingerprintPin.IsLoopbackHost(trimmed))
        {
            trimmed = "127.0.0.1";
        }
        else
        {
            trimmed = trimmed.ToLowerInvariant();
        }

        return $"{trimmed}:{port}";
    }

    public static bool TryRead(string host, int port, out string fingerprint)
    {
        return TryRead(host, port, out fingerprint, out _);
    }

    public static bool TryRead(string host, int port, out string fingerprint, out string version)
    {
        lock (Gate)
        {
            using var storeLock = LockStore();
            return TryReadUnlocked(Key(host, port), out fingerprint, out version);
        }
    }

    public static void Remember(string host, int port, string fingerprint)
    {
        Remember(host, port, fingerprint, RpcBuildId.Current);
    }

    public static void Remember(string host, int port, string fingerprint, string version)
    {
        if (!RpcFingerprintPin.TryNormalize(fingerprint, out var normalized))
        {
            throw new ArgumentException("Server fingerprint must be 64 hexadecimal characters", nameof(fingerprint));
        }

        if (!RpcBuildId.TryValidate(version, out var normalizedVersion))
        {
            throw new ArgumentException("Build id is outside the packet bound", nameof(version));
        }

        lock (Gate)
        {
            using var storeLock = LockStore();
            var records = LoadUnlocked();
            var key = Key(host, port);
            if (records.TryGetValue(key, out var existing)
                && RpcFingerprintPin.TryNormalize(existing.Fingerprint, out var saved)
                && !RpcFingerprint.Matches(saved, normalized))
            {
                return;
            }

            records[key] = new SavedFingerprint
            {
                Fingerprint = normalized,
                Version = normalizedVersion,
            };
            SaveUnlocked(records);
        }
    }

    /// <summary>
    /// Drops the saved fingerprint for this host and port so the next handshake
    /// can pin the server again.
    /// </summary>
    public static void Clear(string host, int port)
    {
        lock (Gate)
        {
            using var storeLock = LockStore();
            var records = LoadUnlocked();
            if (!records.Remove(Key(host, port)))
            {
                return;
            }

            SaveUnlocked(records);
        }
    }

    /// <summary>
    /// True when a saved fingerprint exists for this host and port and that
    /// record has no build id. A store written before this change looks like that.
    /// </summary>
    public static bool SavedEntryLacksBuildId(string host, int port)
    {
        return TryRead(host, port, out _, out var version) && string.IsNullOrWhiteSpace(version);
    }

    private static bool TryReadUnlocked(string key, out string fingerprint, out string version)
    {
        fingerprint = "";
        version = "";
        var records = LoadUnlocked();
        if (!records.TryGetValue(key, out var stored) || !RpcFingerprintPin.TryNormalize(stored.Fingerprint, out fingerprint))
        {
            fingerprint = "";
            return false;
        }

        version = string.IsNullOrWhiteSpace(stored.Version) ? "" : RpcBuildId.Normalize(stored.Version);
        return true;
    }

    private static Dictionary<string, SavedFingerprint> LoadUnlocked()
    {
        var path = StorePath();
        if (!File.Exists(path))
        {
            return new Dictionary<string, SavedFingerprint>(StringComparer.Ordinal);
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException(UnreadableMessage);
            }

            var records = new Dictionary<string, SavedFingerprint>(StringComparer.Ordinal);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                records[property.Name] = ReadRecord(property.Value);
            }

            return records;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException(UnreadableMessage, ex);
        }
        catch (IOException ex)
        {
            throw new InvalidDataException(UnreadableMessage, ex);
        }
    }

    private static SavedFingerprint ReadRecord(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.String)
        {
            return new SavedFingerprint
            {
                Fingerprint = value.GetString() ?? "",
                Version = "",
            };
        }

        if (value.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException(UnreadableMessage);
        }

        var fingerprint = value.TryGetProperty("fingerprint", out var fingerprintElement)
            ? fingerprintElement.GetString() ?? ""
            : "";
        var version = value.TryGetProperty("version", out var versionElement)
            ? versionElement.GetString() ?? ""
            : "";
        return new SavedFingerprint
        {
            Fingerprint = fingerprint,
            Version = version,
        };
    }

    private static void SaveUnlocked(Dictionary<string, SavedFingerprint> records)
    {
        var path = StorePath();
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(records, JsonOptions));
        File.Move(temp, path, overwrite: true);
    }

    private static FileStream LockStore()
    {
        var path = StorePath() + ".lock";
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    private static string StorePath()
    {
        var overrideDir = Environment.GetEnvironmentVariable(DirectoryVariable);
        if (!string.IsNullOrWhiteSpace(overrideDir))
        {
            return Path.Combine(overrideDir.Trim(), "server-fingerprints.json");
        }

        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(root))
        {
            root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        }

        return Path.Combine(root, "Antrax", "server-fingerprints.json");
    }

    private sealed class SavedFingerprint
    {
        public string Fingerprint { get; set; } = "";

        public string Version { get; set; } = "";
    }
}
