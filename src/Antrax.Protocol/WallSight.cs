namespace Antrax.Protocol;

/// <summary>
/// Client-side wall line of sight. The server still reports every pose.
/// Collision and attacks stay on the existing cover rules.
/// </summary>
public static class WallSight
{
    public const double DrawnBodyRadiusMeters = 0.525;
    public const int MaxShaderWalls = 64;
    private const int RimSamples = 12;
    private const double TouchEpsilon = 1e-6;

    /// <summary>
    /// Kiln collision boxes plus the four drawn outer rim walls.
    /// </summary>
    public static IReadOnlyList<MapBox> ViewWalls { get; } = BuildViewWalls();

    /// <summary>
    /// Where this viewer sees from. Death hold stays on the local corpse.
    /// Watching uses the watched teammate. No living teammate shows the full arena.
    /// </summary>
    public static SightOrigin Origin(
        ProtocolMessage arena,
        int localPlayerId,
        bool watching,
        int? watchedPlayerId)
    {
        if (watching)
        {
            if (watchedPlayerId is int watchedId)
            {
                var watched = FindOnMap(arena, watchedId);
                if (watched is { X: { } watchedX, Y: { } watchedY })
                {
                    return new SightOrigin(false, watchedX, watchedY, watchedId);
                }
            }

            return SightOrigin.FullArena;
        }

        var self = FindOnMap(arena, localPlayerId);
        if (self is { X: { } x, Y: { } y })
        {
            return new SightOrigin(false, x, y, localPlayerId);
        }

        return SightOrigin.FullArena;
    }

    public static bool HasLineOfSight(double fromX, double fromY, double toX, double toY)
    {
        var dx = toX - fromX;
        var dy = toY - fromY;
        var length = Math.Sqrt((dx * dx) + (dy * dy));
        if (length <= TouchEpsilon)
        {
            return !IsInsideViewWall(fromX, fromY);
        }

        return FirstWallHit(fromX, fromY, dx / length, dy / length, length) is null;
    }

    /// <summary>
    /// Share of body samples with a clear line from the viewer.
    /// A partly hidden body stays between 0 and 1.
    /// </summary>
    public static double BodyVisibleFraction(
        double fromX,
        double fromY,
        double bodyX,
        double bodyY,
        double radius = DrawnBodyRadiusMeters)
    {
        var seen = 0;
        var total = RimSamples + 1;
        if (HasLineOfSight(fromX, fromY, bodyX, bodyY))
        {
            seen++;
        }

        for (var i = 0; i < RimSamples; i++)
        {
            var angle = (Math.PI * 2 * i) / RimSamples;
            var sampleX = bodyX + (Math.Cos(angle) * radius);
            var sampleY = bodyY + (Math.Sin(angle) * radius);
            if (HasLineOfSight(fromX, fromY, sampleX, sampleY))
            {
                seen++;
            }
        }

        return seen / (double)total;
    }

    public static bool ShowsAny(SightOrigin origin, double bodyX, double bodyY, double radius = DrawnBodyRadiusMeters)
    {
        return origin.Full || BodyVisibleFraction(origin.X, origin.Y, bodyX, bodyY, radius) > 0;
    }

    /// <summary>
    /// Side rules stay. A dropped or thrown bomb also needs line of sight.
    /// Carried and planted bombs keep the current side rules.
    /// </summary>
    public static bool SeesBomb(string? viewerSide, ProtocolMessage? bomb, SightOrigin origin)
    {
        if (!BombVisibility.SeesBomb(viewerSide, bomb) || bomb is null)
        {
            return false;
        }

        if (bomb.BombState is BombStates.Carried or BombStates.Planted || origin.Full)
        {
            return true;
        }

        if (bomb.BombState is not (BombStates.Floor or BombStates.Thrown) || bomb.X is null || bomb.Y is null)
        {
            return false;
        }

        return HasLineOfSight(origin.X, origin.Y, bomb.X.Value, bomb.Y.Value)
            || BodyVisibleFraction(origin.X, origin.Y, bomb.X.Value, bomb.Y.Value, 0.375) > 0;
    }

    public static bool IsInsideViewWall(double x, double y)
    {
        foreach (var wall in ViewWalls)
        {
            if (x >= wall.MinX && x <= wall.MaxX && y >= wall.MinY && y <= wall.MaxY)
            {
                return true;
            }
        }

        return false;
    }

    private static SessionPlayer? FindOnMap(ProtocolMessage arena, int playerId)
    {
        return arena.Players?.FirstOrDefault(player => player.PlayerId == playerId && player.OnMap == true);
    }

    private static double? FirstWallHit(double x, double y, double dirX, double dirY, double length)
    {
        double? nearest = null;
        foreach (var wall in ViewWalls)
        {
            var entry = BoxEntry(x, y, dirX, dirY, wall.MinX, wall.MaxX, wall.MinY, wall.MaxY);
            if (entry is null || entry >= length - TouchEpsilon)
            {
                continue;
            }

            if (nearest is null || entry < nearest)
            {
                nearest = entry;
            }
        }

        return nearest;
    }

    private static double? BoxEntry(
        double x,
        double y,
        double dirX,
        double dirY,
        double minX,
        double maxX,
        double minY,
        double maxY)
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

    private static MapBox[] BuildViewWalls()
    {
        var walls = new List<MapBox>(ArenaMap.CollisionWalls.Count + 4);
        walls.AddRange(ArenaMap.CollisionWalls);
        var halfW = ArenaMap.HalfWidthMeters;
        var halfD = ArenaMap.HalfDepthMeters;
        var halfT = ArenaMap.WallHalfThicknessMeters;
        walls.Add(new MapBox(-halfW - halfT, -halfW + halfT, -halfD - halfT, halfD + halfT));
        walls.Add(new MapBox(halfW - halfT, halfW + halfT, -halfD - halfT, halfD + halfT));
        walls.Add(new MapBox(-halfW - halfT, halfW + halfT, -halfD - halfT, -halfD + halfT));
        walls.Add(new MapBox(-halfW - halfT, halfW + halfT, halfD - halfT, halfD + halfT));
        if (walls.Count > MaxShaderWalls)
        {
            throw new InvalidOperationException("Wall sight has more view walls than the client shader can hold.");
        }

        return [.. walls];
    }
}

/// <summary>
/// Viewer pose for wall line of sight.
/// </summary>
public readonly record struct SightOrigin(bool Full, double X, double Y, int? SourcePlayerId)
{
    public static SightOrigin FullArena { get; } = new(true, 0, 0, null);
}
