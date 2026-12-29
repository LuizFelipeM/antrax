namespace Antrax.Protocol;

/// <summary>
/// Client apply path for inbound match state. Snapshots arrive from a poll
/// reply or from a server push. A later tick replaces an older one.
/// </summary>
public sealed class SnapshotBuffer
{
    private readonly object _gate = new();
    private TimedSnapshot? _previousArena;
    private TimedSnapshot? _currentArena;
    private TimedSnapshot? _previousBomb;
    private TimedSnapshot? _currentBomb;

    public ProtocolMessage? LatestArena
    {
        get
        {
            lock (_gate)
            {
                return _currentArena?.Message;
            }
        }
    }

    public ProtocolMessage? LatestBomb
    {
        get
        {
            lock (_gate)
            {
                return _currentBomb?.Message;
            }
        }
    }

    public void Ingest(ProtocolMessage message, DateTime receivedAt)
    {
        if (message.Type is not (MessageTypes.Arena or MessageTypes.Combat or MessageTypes.Bomb))
        {
            return;
        }

        lock (_gate)
        {
            if (message.Type == MessageTypes.Bomb)
            {
                IngestLocked(ref _previousBomb, ref _currentBomb, message, receivedAt);
                return;
            }

            IngestLocked(ref _previousArena, ref _currentArena, message, receivedAt);
        }
    }

    public InterpolatedMotion Sample(DateTime now, TimeSpan delay, int localPlayerId = 0)
    {
        lock (_gate)
        {
            return new InterpolatedMotion
            {
                Arena = _currentArena?.Message,
                Bomb = _currentBomb?.Message,
                Players = InterpolatePlayers(_previousArena, _currentArena, now, delay, localPlayerId),
                Projectiles = InterpolateProjectiles(_previousArena, _currentArena, now, delay, localPlayerId),
                BombX = InterpolateBombAxis(_previousBomb, _currentBomb, now, delay, axisX: true),
                BombY = InterpolateBombAxis(_previousBomb, _currentBomb, now, delay, axisX: false),
            };
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _previousArena = null;
            _currentArena = null;
            _previousBomb = null;
            _currentBomb = null;
        }
    }

    private static void IngestLocked(
        ref TimedSnapshot? previous,
        ref TimedSnapshot? current,
        ProtocolMessage message,
        DateTime receivedAt)
    {
        if (current is not null && message.Tick is int incoming && current.Message.Tick is int held)
        {
            if (incoming < held)
            {
                return;
            }

            if (incoming == held)
            {
                current = new TimedSnapshot(MergeSnapshot(current.Message, message), current.ReceivedAt);
                return;
            }
        }

        previous = current;
        current = new TimedSnapshot(message, receivedAt);
    }

    private static ProtocolMessage MergeSnapshot(ProtocolMessage held, ProtocolMessage incoming)
    {
        if (incoming.Type == MessageTypes.Combat && held.Type == MessageTypes.Arena)
        {
            incoming.Type = MessageTypes.Arena;
        }

        return incoming;
    }

    private static Dictionary<int, MapPoint> InterpolatePlayers(
        TimedSnapshot? previous,
        TimedSnapshot? current,
        DateTime now,
        TimeSpan delay,
        int localPlayerId)
    {
        var result = new Dictionary<int, MapPoint>();
        if (current?.Message.Players is null)
        {
            return result;
        }

        var alpha = Alpha(previous, current, now, delay);
        foreach (var player in current.Message.Players)
        {
            if (player.OnMap != true || player.X is null || player.Y is null)
            {
                continue;
            }

            if (player.PlayerId == localPlayerId)
            {
                result[player.PlayerId] = new MapPoint(player.X.Value, player.Y.Value);
                continue;
            }

            var from = previous?.Message.Players?.FirstOrDefault(other => other.PlayerId == player.PlayerId);
            if (from is { OnMap: true, X: not null, Y: not null } && alpha < 1)
            {
                result[player.PlayerId] = new MapPoint(
                    Lerp(from.X.Value, player.X.Value, alpha),
                    Lerp(from.Y.Value, player.Y.Value, alpha));
            }
            else
            {
                result[player.PlayerId] = new MapPoint(player.X.Value, player.Y.Value);
            }
        }

        return result;
    }

    private static Dictionary<int, MapPoint> InterpolateProjectiles(
        TimedSnapshot? previous,
        TimedSnapshot? current,
        DateTime now,
        TimeSpan delay,
        int localPlayerId)
    {
        var result = new Dictionary<int, MapPoint>();
        if (current?.Message.Projectiles is null)
        {
            return result;
        }

        var alpha = Alpha(previous, current, now, delay);
        foreach (var projectile in current.Message.Projectiles)
        {
            // Local shots share the local body's latest-snapshot clock.
            if (projectile.OwnerId == localPlayerId)
            {
                result[projectile.ProjectileId] = new MapPoint(projectile.X, projectile.Y);
                continue;
            }

            var from = previous?.Message.Projectiles?.FirstOrDefault(other => other.ProjectileId == projectile.ProjectileId);
            if (from is not null && alpha < 1)
            {
                result[projectile.ProjectileId] = new MapPoint(
                    Lerp(from.X, projectile.X, alpha),
                    Lerp(from.Y, projectile.Y, alpha));
            }
            else
            {
                result[projectile.ProjectileId] = new MapPoint(projectile.X, projectile.Y);
            }
        }

        return result;
    }

    private static double? InterpolateBombAxis(
        TimedSnapshot? previous,
        TimedSnapshot? current,
        DateTime now,
        TimeSpan delay,
        bool axisX)
    {
        if (current?.Message.X is null || current.Message.Y is null)
        {
            return null;
        }

        var currentValue = axisX ? current.Message.X.Value : current.Message.Y.Value;
        if (previous?.Message.X is null || previous.Message.Y is null)
        {
            return currentValue;
        }

        var alpha = Alpha(previous, current, now, delay);
        var previousValue = axisX ? previous.Message.X.Value : previous.Message.Y.Value;
        return Lerp(previousValue, currentValue, alpha);
    }

    private static double Alpha(TimedSnapshot? previous, TimedSnapshot current, DateTime now, TimeSpan delay)
    {
        if (previous is null)
        {
            return 1;
        }

        var span = current.ReceivedAt - previous.ReceivedAt;
        if (span <= TimeSpan.Zero)
        {
            return 1;
        }

        var renderAt = now - delay;
        if (renderAt <= previous.ReceivedAt)
        {
            return 0;
        }

        if (renderAt >= current.ReceivedAt)
        {
            return 1;
        }

        return (renderAt - previous.ReceivedAt).TotalMilliseconds / span.TotalMilliseconds;
    }

    private static double Lerp(double from, double to, double alpha)
    {
        return from + ((to - from) * Math.Clamp(alpha, 0, 1));
    }

    private sealed record TimedSnapshot(ProtocolMessage Message, DateTime ReceivedAt);
}

public readonly record struct MapPoint(double X, double Y);

public sealed class InterpolatedMotion
{
    public ProtocolMessage? Arena { get; init; }

    public ProtocolMessage? Bomb { get; init; }

    public required Dictionary<int, MapPoint> Players { get; init; }

    public required Dictionary<int, MapPoint> Projectiles { get; init; }

    public double? BombX { get; init; }

    public double? BombY { get; init; }
}
