namespace Antrax.Protocol;

/// <summary>
/// Settled defense, cooldown, sell-back, and cash-cap math.
/// </summary>
public static class EconomyMath
{
    public static int SellBack(int price) => Math.Max(0, price / 2);

    public static int ClampCash(int amount, int maximum) => Math.Clamp(amount, 0, maximum);

    public static double ApplyDefense(double raw)
    {
        if (raw <= 0)
        {
            return 0;
        }

        if (raw <= 6)
        {
            return raw;
        }

        if (raw <= 12)
        {
            return 6 + ((raw - 6) * 0.5);
        }

        return 9 + ((raw - 12) * 0.25);
    }

    public static double ApplyCooldownReduction(double raw)
    {
        if (raw <= 0)
        {
            return 0;
        }

        var applied = raw <= 0.12 ? raw : 0.12 + ((raw - 0.12) * 0.5);
        return Math.Min(0.40, applied);
    }

    public static int DamageTaken(int incoming, double appliedDefense)
    {
        if (incoming <= 0)
        {
            return 0;
        }

        var scaled = incoming * (20.0 / (20.0 + Math.Max(0, appliedDefense)));
        return Math.Max(1, (int)Math.Round(scaled, MidpointRounding.AwayFromZero));
    }

    public static double CooldownSeconds(double baseSeconds, double appliedReduction)
    {
        return Math.Max(0.01, baseSeconds * (1.0 - Math.Clamp(appliedReduction, 0, 0.40)));
    }

    public static bool AllowsBuyPhase(string phase)
    {
        return phase is MatchPhases.MatchStart or MatchPhases.Intermission;
    }

    public static int WinsToTakeMatch(int bestOf)
    {
        return (bestOf / 2) + 1;
    }

    public static bool IsAllowedBestOf(int bestOf)
    {
        return bestOf is 3 or 5 or 7 or 9;
    }
}
