namespace Antrax.Protocol;

public static class MatchPhases
{
    public const string Lobby = "lobby";
    public const string MatchStart = "match_start";
    public const string RoundLive = "round_live";
    public const string RoundEnd = "round_end";
    public const string Intermission = "intermission";
    public const string MatchEnd = "match_end";
    public const string ReturnToLobby = "return_to_lobby";

    public static bool IsMatchInProgress(string phase)
    {
        return phase is MatchStart or RoundLive or RoundEnd or Intermission or MatchEnd or ReturnToLobby;
    }

    public static bool AllowsReadyChange(string phase)
    {
        return phase is Lobby or MatchStart or RoundEnd or Intermission or MatchEnd;
    }

    public static bool AllowsFighting(string phase)
    {
        return phase == RoundLive;
    }

    public static bool AllowsMovement(string phase)
    {
        return phase is MatchStart or RoundLive or RoundEnd or Intermission or MatchEnd;
    }

    public static bool AllowsBuying(string phase)
    {
        return EconomyMath.AllowsBuyPhase(phase);
    }
}
