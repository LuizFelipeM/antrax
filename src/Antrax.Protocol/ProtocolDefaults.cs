namespace Antrax.Protocol;

public static class ProtocolDefaults
{
    public const string Host = "127.0.0.1";
    public const int Port = 17777;
    public const string HarnessClientName = "harness-client";
    public const string HarnessClientNameA = "harness-client-a";
    public const string HarnessClientNameB = "harness-client-b";

    /// <summary>
    /// Full 3v3 human roster. This is the planned session size, not a join cap.
    /// How the server treats a seventh concurrent join stays unspecified.
    /// </summary>
    public const int FullRosterSize = 6;
}
