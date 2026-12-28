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

    /// <summary>
    /// Maps screen-relative WASD intent onto the map under the fixed camera yaw.
    /// W points up the screen, D points right, S down, and A left.
    /// Returns a unit vector, or zero when no direction is held.
    /// </summary>
    public static (double X, double Y) ScreenRelativeMove(bool w, bool a, bool s, bool d)
    {
        var up = (w ? 1 : 0) - (s ? 1 : 0);
        var right = (d ? 1 : 0) - (a ? 1 : 0);
        if (up == 0 && right == 0)
        {
            return (0, 0);
        }

        var yaw = CameraYawDegrees * Math.PI / 180;
        var sin = Math.Sin(yaw);
        var cos = Math.Cos(yaw);
        var x = Snap(-sin * up + cos * right);
        var y = Snap(-cos * up - sin * right);
        var length = Math.Sqrt((x * x) + (y * y));
        return (x / length, y / length);
    }

    private static double Snap(double value)
    {
        return Math.Abs(value) < 1e-12 ? 0 : value;
    }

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
