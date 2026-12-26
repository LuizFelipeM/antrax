namespace Antrax.Protocol;

public static class ProtocolDefaults
{
    public const string Host = "127.0.0.1";
    public const int Port = 17777;
    public const string HarnessClientName = "harness-client";
    public const string HarnessClientNameA = "harness-client-a";
    public const string HarnessClientNameB = "harness-client-b";

    /// <summary>
    /// Full 3v3 human roster. The lobby refuses a seventh concurrent join.
    /// </summary>
    public const int FullRosterSize = 6;

    public const int MinPlayersToStart = 2;
    public const int MaxSlotsPerSide = 3;
}
