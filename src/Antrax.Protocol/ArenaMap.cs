namespace Antrax.Protocol;

/// <summary>
/// Accepted first-arena values. Character speeds stay open.
/// The shared move speed is temporary until those character speeds are set.
/// Bomb-site positions stay open and are not placed here.
/// </summary>
public static class ArenaMap
{
    public const double WidthMeters = 40;
    public const double DepthMeters = 24;
    public const double HalfWidthMeters = WidthMeters / 2;
    public const double HalfDepthMeters = DepthMeters / 2;
    public const double ConquerSpawnX = -16;
    public const double ProtectSpawnX = 16;
    public const double CoverSizeMeters = 2;
    public const double CoverHalfSizeMeters = CoverSizeMeters / 2;
    public const double TemporaryMoveSpeedMetersPerSecond = 6;
    public const double CameraYawDegrees = 45;
    public const double CameraPitchDownDegrees = 30;
    public const double CameraHeightMeters = 18;

    public static readonly double[] SlotY = [-4, 0, 4];

    public static readonly (double X, double Y)[] CoverCenters =
    [
        (-8, 6),
        (-8, -6),
        (8, 6),
        (8, -6),
    ];

    public static double SpawnXForSide(string side)
    {
        return side == LobbySides.Protect ? ProtectSpawnX : ConquerSpawnX;
    }

    public static bool IsInsideWalls(double x, double y)
    {
        return x >= -HalfWidthMeters
            && x <= HalfWidthMeters
            && y >= -HalfDepthMeters
            && y <= HalfDepthMeters;
    }

    public static bool IsInsideCover(double x, double y)
    {
        foreach (var (coverX, coverY) in CoverCenters)
        {
            if (Math.Abs(x - coverX) <= CoverHalfSizeMeters && Math.Abs(y - coverY) <= CoverHalfSizeMeters)
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsBlocked(double x, double y)
    {
        return !IsInsideWalls(x, y) || IsInsideCover(x, y);
    }

    public static (double X, double Y) ResolveMove(double fromX, double fromY, double toX, double toY)
    {
        if (!IsBlocked(toX, toY))
        {
            return (toX, toY);
        }

        if (!IsBlocked(toX, fromY))
        {
            return (toX, fromY);
        }

        if (!IsBlocked(fromX, toY))
        {
            return (fromX, toY);
        }

        return (fromX, fromY);
    }
}
