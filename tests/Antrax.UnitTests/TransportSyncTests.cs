using Antrax.Protocol;

namespace Antrax.UnitTests;

public sealed class TransportSyncTests
{
    [Fact]
    public void MoveAndAimAreUnreliableAndJoinStaysReliable()
    {
        Assert.Equal(MessageDelivery.UnreliableOrdered, GameDelivery.ForOutbound(MessageTypes.Move));
        Assert.Equal(MessageDelivery.UnreliableOrdered, GameDelivery.ForOutbound(MessageTypes.Aim));
        Assert.Equal(MessageDelivery.Reliable, GameDelivery.ForOutbound(MessageTypes.Join));
        Assert.Equal(MessageDelivery.Reliable, GameDelivery.ForOutbound(MessageTypes.Attack));
        Assert.Equal(MessageDelivery.UnreliableOrdered, GameDelivery.ForSnapshotPush());
    }

    [Fact]
    public void SnapshotBufferIgnoresAnOlderTick()
    {
        var buffer = new SnapshotBuffer();
        var now = DateTime.UtcNow;
        buffer.Ingest(Arena(tick: 4, x: 2), now);
        buffer.Ingest(Arena(tick: 3, x: 9), now.AddMilliseconds(20));
        Assert.Equal(4, buffer.LatestArena?.Tick);
        Assert.Equal(2, buffer.LatestArena?.Players?[0].X);
    }

    [Fact]
    public void RemoteBodiesProjectilesAndBombInterpolateBetweenSnapshots()
    {
        var buffer = new SnapshotBuffer();
        var t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        buffer.Ingest(Arena(tick: 1, x: 0, remoteX: 0, projectileX: 0, localProjectileX: 0), t0);
        buffer.Ingest(Bomb(tick: 1, x: 0), t0);
        buffer.Ingest(Arena(tick: 2, x: 0, remoteX: 10, projectileX: 8, localProjectileX: 8), t0.AddMilliseconds(40));
        buffer.Ingest(Bomb(tick: 2, x: 4), t0.AddMilliseconds(40));

        var sample = buffer.Sample(t0.AddMilliseconds(40), TimeSpan.FromMilliseconds(20), localPlayerId: 1);
        Assert.Equal(0, sample.Players[1].X);
        Assert.Equal(5, sample.Players[2].X, 3);
        Assert.Equal(4, sample.Projectiles[8].X, 3);
        Assert.Equal(8, sample.Projectiles[7].X, 3);
        Assert.Equal(2, sample.BombX!.Value, 3);
    }

    [Fact]
    public void LocalShotsDrawOnTheSameClockAsTheLocalBody()
    {
        var buffer = new SnapshotBuffer();
        var t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        buffer.Ingest(Arena(tick: 1, x: 0, remoteX: 0, projectileX: 0, localProjectileX: 1), t0);
        buffer.Ingest(Arena(tick: 2, x: 4, remoteX: 10, projectileX: 8, localProjectileX: 5), t0.AddMilliseconds(40));

        var sample = buffer.Sample(t0.AddMilliseconds(40), TimeSpan.FromMilliseconds(20), localPlayerId: 1);
        Assert.Equal(4, sample.Players[1].X);
        Assert.Equal(5, sample.Projectiles[7].X, 3);
        Assert.Equal(4, sample.Projectiles[8].X, 3);
    }

    [Fact]
    public void ACombatReplyOnTheSameTickDoesNotRewindInterpolation()
    {
        var buffer = new SnapshotBuffer();
        var t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        buffer.Ingest(Arena(tick: 1, x: 0, remoteX: 0), t0);
        buffer.Ingest(Arena(tick: 2, x: 0, remoteX: 10), t0.AddMilliseconds(40));
        var combat = Arena(tick: 2, x: 0, remoteX: 10);
        combat.Type = MessageTypes.Combat;
        buffer.Ingest(combat, t0.AddMilliseconds(45));

        var sample = buffer.Sample(t0.AddMilliseconds(40), TimeSpan.FromMilliseconds(20), localPlayerId: 1);
        Assert.Equal(5, sample.Players[2].X, 3);
        Assert.Equal(MessageTypes.Arena, buffer.LatestArena?.Type);
    }

    [Fact]
    public void LatestSnapshotOmitsAProjectileThePreviousSnapshotStillHeld()
    {
        var buffer = new SnapshotBuffer();
        var t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        buffer.Ingest(Arena(tick: 1, x: 0, remoteX: 0, projectileX: 7.6), t0);
        var gone = Arena(tick: 2, x: 0, remoteX: 0, projectileX: 8);
        gone.Projectiles = [];
        buffer.Ingest(gone, t0.AddMilliseconds(20));

        var sample = buffer.Sample(t0.AddMilliseconds(40), TimeSpan.FromMilliseconds(20), localPlayerId: 1);
        Assert.Empty(sample.Projectiles);
        Assert.Empty(buffer.LatestArena?.Projectiles ?? []);
    }

    [Fact]
    public void FirstSnapshotHoldsUntilASecondSnapshotArrives()
    {
        var buffer = new SnapshotBuffer();
        buffer.Ingest(Arena(tick: 1, x: 3, remoteX: 6), DateTime.UtcNow);
        var sample = buffer.Sample(DateTime.UtcNow, TimeSpan.FromMilliseconds(20), localPlayerId: 1);
        Assert.Equal(6, sample.Players[2].X);
    }

    private static ProtocolMessage Arena(
        int tick,
        double x,
        double remoteX = 1,
        double projectileX = 0,
        double localProjectileX = 0)
    {
        return new ProtocolMessage
        {
            Type = MessageTypes.Arena,
            Tick = tick,
            Players =
            [
                new SessionPlayer { PlayerId = 1, OnMap = true, X = x, Y = 0 },
                new SessionPlayer { PlayerId = 2, OnMap = true, X = remoteX, Y = 0 },
            ],
            Projectiles =
            [
                new ProjectileState { ProjectileId = 7, OwnerId = 1, X = localProjectileX, Y = 0 },
                new ProjectileState { ProjectileId = 8, OwnerId = 2, X = projectileX, Y = 0 },
            ],
        };
    }

    private static ProtocolMessage Bomb(int tick, double x)
    {
        return new ProtocolMessage
        {
            Type = MessageTypes.Bomb,
            Tick = tick,
            BombState = BombStates.Thrown,
            X = x,
            Y = 0,
        };
    }
}
