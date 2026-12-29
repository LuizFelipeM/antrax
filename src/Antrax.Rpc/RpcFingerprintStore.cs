using System.Text.Json;

namespace Antrax.Rpc;

/// <summary>
/// Saves the first server fingerprint seen for each host and port.
/// A later different fingerprint is refused before Join.
/// </summary>
public static class RpcFingerprintStore
{
    public const string DirectoryVariable = "ANTRAX_FINGERPRINT_DIR";
    public const string UnreadableMessage = "saved server fingerprint store is unreadable";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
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
        lock (Gate)
        {
            using var storeLock = LockStore();
            return TryReadUnlocked(Key(host, port), out fingerprint);
        }
    }

    public static void Remember(string host, int port, string fingerprint)
    {
        if (!RpcFingerprintPin.TryNormalize(fingerprint, out var normalized))
        {
            throw new ArgumentException("Server fingerprint must be 64 hexadecimal characters", nameof(fingerprint));
        }

        lock (Gate)
        {
            using var storeLock = LockStore();
            var records = LoadUnlocked();
            var key = Key(host, port);
            if (records.TryGetValue(key, out var existing)
                && RpcFingerprintPin.TryNormalize(existing, out var saved)
                && !RpcFingerprint.Matches(saved, normalized))
            {
                return;
            }

            records[key] = normalized;
            SaveUnlocked(records);
        }
    }

    private static bool TryReadUnlocked(string key, out string fingerprint)
    {
        fingerprint = "";
        var records = LoadUnlocked();
        return records.TryGetValue(key, out var stored) && RpcFingerprintPin.TryNormalize(stored, out fingerprint);
    }

    private static Dictionary<string, string> LoadUnlocked()
    {
        var path = StorePath();
        if (!File.Exists(path))
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
            if (parsed is null)
            {
                throw new InvalidDataException(UnreadableMessage);
            }

            return new Dictionary<string, string>(parsed, StringComparer.Ordinal);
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

    private static void SaveUnlocked(Dictionary<string, string> records)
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
}
