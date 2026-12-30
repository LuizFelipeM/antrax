namespace Antrax.Protocol;

/// <summary>
/// One circular bomb site on the shared arena.
/// </summary>
public sealed record BombSite(string Id, double X, double Y);

/// <summary>
/// Approved bomb values, shared by the server and the client.
/// </summary>
public static class BombRules
{
    public const double SiteRadiusMeters = 3.75;
    public const double SpawnX = -19.5;
    public const double SpawnY = 0;
    public const double PickupRadiusMeters = 2.25;
    public const double ThrowRangeMeters = 9;
    public const double ThrowSpeedMetersPerSecond = 18;
    public const double ThrowerRepickupSeconds = 1;
    public const double DefuseRangeMeters = 3;
    public const int PlantMilliseconds = 3200;
    public const int DefuseMilliseconds = 10000;
    public const int SecureMilliseconds = 40000;

    public static readonly BombSite SiteA = new("A", 6, 12);
    public static readonly BombSite SiteB = new("B", 6, -12);

    public static IReadOnlyList<BombSite> Sites { get; } = [SiteA, SiteB];

    public static BombSite? SiteAt(double x, double y)
    {
        return Sites.FirstOrDefault(site => Distance(x, y, site.X, site.Y) <= SiteRadiusMeters);
    }

    public static double Distance(double fromX, double fromY, double toX, double toY)
    {
        var dx = toX - fromX;
        var dy = toY - fromY;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    /// <summary>
    /// True when a player at one point can reach the bomb at another without reaching through cover.
    /// </summary>
    public static bool InReach(double fromX, double fromY, double toX, double toY, double range)
    {
        return Distance(fromX, fromY, toX, toY) <= range && !CombatGeometry.CoverBetween(fromX, fromY, toX, toY);
    }
}

public static class BombStates
{
    public const string None = "none";
    public const string Floor = "floor";
    public const string Carried = "carried";
    public const string Thrown = "thrown";
    public const string Planted = "planted";
}

public static class BombActions
{
    public const string None = "none";
    public const string Plant = "plant";
    public const string Defuse = "defuse";
}
