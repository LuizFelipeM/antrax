using Antrax.Rpc;

namespace Antrax.Client;

/// <summary>
/// Commit label shown on the join screen. The same build id is the value
/// the client compares with the server during the handshake.
/// </summary>
internal static class BuildInfo
{
    public const string MetadataKey = RpcBuildId.MetadataKey;

    public static string Commit => RpcBuildId.Current;

    public static string JoinScreenLabel => $"Build {Commit}";
}
