using System.Reflection;

namespace Antrax.Client;

/// <summary>
/// Commit label shown on the join screen. Packaging stamps the git commit
/// into assembly metadata. A build from source without that stamp shows dev.
/// </summary>
internal static class BuildInfo
{
    public const string MetadataKey = "AntraxBuildCommit";

    public static string Commit { get; } = ReadCommit();

    public static string JoinScreenLabel => $"Build {Commit}";

    private static string ReadCommit()
    {
        foreach (var attribute in typeof(BuildInfo).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>())
        {
            if (attribute.Key == MetadataKey && !string.IsNullOrWhiteSpace(attribute.Value))
            {
                return attribute.Value.Trim();
            }
        }

        return "dev";
    }
}
