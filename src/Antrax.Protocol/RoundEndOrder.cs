namespace Antrax.Protocol;

/// <summary>
/// Settled simultaneous round-end order: objective, then elimination, then timer.
/// Objective and elimination events are recorded here and are not produced yet.
/// </summary>
public static class RoundEndOrder
{
    public const string Objective = "objective";
    public const string Elimination = "elimination";
    public const string Timer = "timer";

    public static string? Resolve(string? objectiveWinner, string? eliminationWinner, string? timerWinner)
    {
        if (!string.IsNullOrWhiteSpace(objectiveWinner))
        {
            return objectiveWinner;
        }

        if (!string.IsNullOrWhiteSpace(eliminationWinner))
        {
            return eliminationWinner;
        }

        return string.IsNullOrWhiteSpace(timerWinner) ? null : timerWinner;
    }
}
