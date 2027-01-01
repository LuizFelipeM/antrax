namespace Antrax.Protocol;

/// <summary>
/// Hit shapes for the basic attacks on the shared arena.
/// </summary>
public static class CombatGeometry
{
    /// <summary>
    /// True when a target hitbox touches the melee arc centered on the aim direction.
    /// </summary>
    public static bool InMeleeArc(
        double fromX,
        double fromY,
        double dirX,
        double dirY,
        double range,
        double arcDegrees,
        double targetX,
        double targetY)
    {
        var dx = targetX - fromX;
        var dy = targetY - fromY;
        var distance = Math.Sqrt((dx * dx) + (dy * dy));
        var hitbox = Characters.HitboxRadiusMeters;
        if (distance > range + hitbox)
        {
            return false;
        }

        if (distance <= hitbox)
        {
            return true;
        }

        var half = arcDegrees * Math.PI / 360;
        var cosine = Math.Clamp(((dx * dirX) + (dy * dirY)) / distance, -1, 1);
        if (Math.Acos(cosine) <= half)
        {
            return true;
        }

        return DistanceToEdge(dx, dy, dirX, dirY, half, range) <= hitbox
            || DistanceToEdge(dx, dy, dirX, dirY, -half, range) <= hitbox;
    }

    /// <summary>
    /// True when a cover wall lies on the straight line between two points.
    /// </summary>
    public static bool CoverBetween(double fromX, double fromY, double toX, double toY)
    {
        var dx = toX - fromX;
        var dy = toY - fromY;
        var length = Math.Sqrt((dx * dx) + (dy * dy));
        if (length <= 0)
        {
            return ArenaMap.IsInsideCover(fromX, fromY);
        }

        return CoverDistance(fromX, fromY, dx / length, dy / length, length, 0, fromX, fromY) is not null;
    }

    /// <summary>
    /// Distance along a ray to the first cover wall or outer wall it touches.
    /// </summary>
    public static double? ObstacleDistance(
        double x,
        double y,
        double dirX,
        double dirY,
        double length,
        double radius,
        double launchX,
        double launchY)
    {
        var nearest = CoverDistance(x, y, dirX, dirY, length, radius, launchX, launchY);
        var wall = WallDistance(x, y, dirX, dirY, radius);
        if (wall <= length && (nearest is null || wall < nearest))
        {
            nearest = wall;
        }

        return nearest;
    }

    /// <summary>
    /// Distance along a ray at which a moving circle first touches a target circle.
    /// </summary>
    public static double? CircleDistance(
        double x,
        double y,
        double dirX,
        double dirY,
        double length,
        double targetX,
        double targetY,
        double reach)
    {
        var ox = targetX - x;
        var oy = targetY - y;
        var along = (ox * dirX) + (oy * dirY);
        var offSquared = (ox * ox) + (oy * oy) - (along * along);
        var reachSquared = reach * reach;
        if (offSquared > reachSquared)
        {
            return null;
        }

        var back = Math.Sqrt(Math.Max(0, reachSquared - offSquared));
        if (along + back < 0)
        {
            return null;
        }

        var entry = Math.Max(0, along - back);
        return entry <= length ? entry : null;
    }

    private static double DistanceToEdge(double dx, double dy, double dirX, double dirY, double angle, double range)
    {
        var cos = Math.Cos(angle);
        var sin = Math.Sin(angle);
        var ex = (dirX * cos) - (dirY * sin);
        var ey = (dirX * sin) + (dirY * cos);
        var t = Math.Clamp((dx * ex) + (dy * ey), 0, range);
        var px = dx - (ex * t);
        var py = dy - (ey * t);
        return Math.Sqrt((px * px) + (py * py));
    }

    private static double? CoverDistance(
        double x,
        double y,
        double dirX,
        double dirY,
        double length,
        double radius,
        double launchX,
        double launchY)
    {
        double? nearest = null;
        foreach (var wall in ArenaMap.CollisionWalls)
        {
            var minX = wall.MinX - radius;
            var maxX = wall.MaxX + radius;
            var minY = wall.MinY - radius;
            var maxY = wall.MaxY + radius;
            if (radius > 0
                && launchX > minX && launchX < maxX
                && launchY > minY && launchY < maxY)
            {
                // A shot fired from beside a wall may travel away from it.
                minX = wall.MinX;
                maxX = wall.MaxX;
                minY = wall.MinY;
                maxY = wall.MaxY;
            }

            var entry = BoxEntry(x, y, dirX, dirY, minX, maxX, minY, maxY);
            if (entry is not null && entry <= length && (nearest is null || entry < nearest))
            {
                nearest = entry;
            }
        }

        return nearest;
    }

    private static double? BoxEntry(double x, double y, double dirX, double dirY, double minX, double maxX, double minY, double maxY)
    {
        var near = double.NegativeInfinity;
        var far = double.PositiveInfinity;
        if (!Clip(x, dirX, minX, maxX, ref near, ref far) || !Clip(y, dirY, minY, maxY, ref near, ref far))
        {
            return null;
        }

        return far < 0 ? null : Math.Max(0, near);
    }

    private static bool Clip(double origin, double dir, double min, double max, ref double near, ref double far)
    {
        if (Math.Abs(dir) < 1e-12)
        {
            return origin >= min && origin <= max;
        }

        var a = (min - origin) / dir;
        var b = (max - origin) / dir;
        near = Math.Max(near, Math.Min(a, b));
        far = Math.Min(far, Math.Max(a, b));
        return near <= far;
    }

    private static double WallDistance(double x, double y, double dirX, double dirY, double radius)
    {
        var tx = AxisExit(x, dirX, ArenaMap.HalfWidthMeters - radius);
        var ty = AxisExit(y, dirY, ArenaMap.HalfDepthMeters - radius);
        return Math.Max(0, Math.Min(tx, ty));
    }

    private static double AxisExit(double origin, double dir, double half)
    {
        if (dir > 1e-12)
        {
            return (half - origin) / dir;
        }

        if (dir < -1e-12)
        {
            return (-half - origin) / dir;
        }

        return double.PositiveInfinity;
    }
}
