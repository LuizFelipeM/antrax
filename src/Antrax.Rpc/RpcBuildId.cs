using System.Reflection;
using System.Text;

namespace Antrax.Rpc;

/// <summary>
/// Build id shared by the client join screen and the server handshake.
/// Packaging stamps the git commit. A build from source without that stamp shows dev.
/// </summary>
public static class RpcBuildId
{
    public const string MetadataKey = "AntraxBuildCommit";
    public const string EnvironmentVariable = "ANTRAX_BUILD_ID";
    public const string Fallback = "dev";

    public static string Current { get; } = Read();

    public static bool Same(string? left, string? right)
    {
        return string.Equals(Normalize(left), Normalize(right), StringComparison.Ordinal);
    }

    public static string Normalize(string? value)
    {
        var trimmed = value?.Trim() ?? "";
        return trimmed.Length == 0 ? Fallback : trimmed;
    }

    public static bool TryValidate(string? value, out string buildId)
    {
        buildId = Normalize(value);
        var bytes = Encoding.UTF8.GetByteCount(buildId);
        return bytes is >= 1 and <= RpcProtocol.MaxBuildIdBytes;
    }

    private static string Read()
    {
        var fromEnv = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(fromEnv) && TryValidate(fromEnv, out var envId))
        {
            return envId;
        }

        foreach (var attribute in typeof(RpcBuildId).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>())
        {
            if (attribute.Key == MetadataKey && TryValidate(attribute.Value, out var stamped))
            {
                return stamped;
            }
        }

        return Fallback;
    }
}
