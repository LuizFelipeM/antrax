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

    /// <summary>
    /// Match start lasts 30 seconds before the first live round.
    /// </summary>
    public const int MatchStartSeconds = 30;

    /// <summary>
    /// A live round lasts 180 seconds.
    /// </summary>
    public const int RoundSeconds = 180;

    /// <summary>
    /// Intermission lasts 30 seconds.
    /// </summary>
    public const int IntermissionSeconds = 30;

    /// <summary>
    /// Round end lasts 5 seconds so players can read the result.
    /// </summary>
    public const int RoundEndSeconds = 5;

    /// <summary>
    /// Match end lasts 10 seconds so players can read the final result.
    /// </summary>
    public const int MatchEndSeconds = 10;

    /// <summary>
    /// A connection that sends no protocol message for 3 minutes is idle.
    /// </summary>
    public const int IdleTimeoutSeconds = 180;

    /// <summary>
    /// Starting cash stub for a match player and a late joiner.
    /// Earnings and the item store are not built yet.
    /// </summary>
    public const int StartingCash = 400;

    public const int WinsToTakeMatch = 3;
    public const int RoundsBeforeSwap = 2;
}
