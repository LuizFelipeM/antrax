namespace Antrax.Protocol;

/// <summary>
/// Accepted first-arena values. Movement speed comes from <see cref="Characters"/>.
/// Bomb sites are placed in <see cref="BombRules"/>.
/// </summary>
public static class ArenaMap
{
    public const double WidthMeters = 60;
    public const double DepthMeters = 36;
    public const double HalfWidthMeters = WidthMeters / 2;
    public const double HalfDepthMeters = DepthMeters / 2;
    public const double ConquerSpawnX = -24;
    public const double ProtectSpawnX = 24;
    public const double CoverLengthMeters = 6.0;
    public const double CoverThicknessMeters = 0.6;
    public const double CoverHalfLengthMeters = CoverLengthMeters / 2;
    public const double CoverHalfThicknessMeters = CoverThicknessMeters / 2;
    public const double CoverHeightMeters = 3.6;
    public const double WallThicknessMeters = 0.6;
    public const double WallHeightMeters = 1.8;
    public const double WallHalfThicknessMeters = WallThicknessMeters / 2;
    public static double CollisionRadiusMeters => Characters.HitboxRadiusMeters;
    public const double CameraYawDegrees = 45;
    public const double CameraPitchDownDegrees = 36;
    public const double CameraHeightMeters = 21.5;
    public const double CameraViewHeightMeters = 13.25;

    public static readonly double[] SlotY = [-6, 0, 6];

    public static readonly (double X, double Y)[] CoverCenters =
    [
        (-12, 9),
        (-12, -9),
        (12, 9),
        (12, -9),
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
            if (Math.Abs(x - coverX) <= CoverHalfLengthMeters && Math.Abs(y - coverY) <= CoverHalfThicknessMeters)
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

    /// <summary>
    /// True when a movement circle of <see cref="CollisionRadiusMeters"/> overlaps a drawn outer wall or cover wall,
    /// or when that circle is not on the interior side of the outer walls.
    /// Touching a face is allowed. The drawn walls are 0.6 m thick and centered on the map edge.
    /// </summary>
    public static bool IsBodyBlocked(double x, double y)
    {
        return !CircleFitsInsideWalls(x, y) || CircleOverlapsCover(x, y);
    }

    public static (double X, double Y) ResolveMove(double fromX, double fromY, double toX, double toY)
    {
        if (!IsBodyBlocked(toX, toY))
        {
            return (toX, toY);
        }

        if (!IsBodyBlocked(toX, fromY))
        {
            return (toX, fromY);
        }

        if (!IsBodyBlocked(fromX, toY))
        {
            return (fromX, toY);
        }

        return (fromX, fromY);
    }

    public static bool CircleFitsInsideWallsPublic(double x, double y)
    {
        return CircleFitsInsideWalls(x, y);
    }

    private static bool CircleFitsInsideWalls(double x, double y)
    {
        var insetX = HalfWidthMeters - WallHalfThicknessMeters - CollisionRadiusMeters;
        var insetY = HalfDepthMeters - WallHalfThicknessMeters - CollisionRadiusMeters;
        const double touchEpsilon = 1e-9;
        return x >= -insetX - touchEpsilon
            && x <= insetX + touchEpsilon
            && y >= -insetY - touchEpsilon
            && y <= insetY + touchEpsilon;
    }

    private static bool CircleOverlapsCover(double x, double y)
    {
        foreach (var (coverX, coverY) in CoverCenters)
        {
            if (CircleOverlapsBox(
                x,
                y,
                coverX - CoverHalfLengthMeters,
                coverX + CoverHalfLengthMeters,
                coverY - CoverHalfThicknessMeters,
                coverY + CoverHalfThicknessMeters))
            {
                return true;
            }
        }

        return false;
    }

    private static bool CircleOverlapsBox(
        double x,
        double y,
        double minX,
        double maxX,
        double minY,
        double maxY)
    {
        var closestX = Math.Clamp(x, minX, maxX);
        var closestY = Math.Clamp(y, minY, maxY);
        var dx = x - closestX;
        var dy = y - closestY;
        const double touchEpsilon = 1e-9;
        return (dx * dx) + (dy * dy) < (CollisionRadiusMeters * CollisionRadiusMeters) - touchEpsilon;
    }
}
