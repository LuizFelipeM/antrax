using Antrax.Protocol;
using Antrax.Server;

namespace Antrax.UnitTests;

public sealed class KilnMapTests
{
    [Fact]
    public void KilnIsSixtyFourByFortyTwoMeters()
    {
        Assert.Equal(64, ArenaMap.WidthMeters);
        Assert.Equal(42, ArenaMap.DepthMeters);
        Assert.Equal(64, ArenaMap.GridColumns);
        Assert.Equal(42, ArenaMap.GridRows);
        Assert.Equal(42, ArenaMap.Occupancy.Length);
        Assert.All(ArenaMap.Occupancy, row => Assert.Equal(64, row.Length));
        Assert.Equal('#', ArenaMap.Occupancy[0][0]);
        Assert.True(ArenaMap.CollisionWalls.Count > 4);
        Assert.True(ArenaMap.InteriorWalls.Count > 4);
        Assert.True(ArenaMap.ShellWalls.Count > 0);
        Assert.True(ArenaMap.IsInsideCover(-30.5, 0));
    }

    [Fact]
    public void SpawnsStayUnblockedAndBombSitsInFrontOfConquer()
    {
        foreach (var slot in ArenaMap.SlotY)
        {
            Assert.False(ArenaMap.IsBodyBlocked(ArenaMap.ConquerSpawnX, slot));
            Assert.False(ArenaMap.IsBodyBlocked(ArenaMap.ProtectSpawnX, slot));
            Assert.True(BombRules.Distance(ArenaMap.ConquerSpawnX, slot, BombRules.SpawnX, BombRules.SpawnY) > BombRules.PickupRadiusMeters);
            Assert.True(BombRules.Distance(ArenaMap.ProtectSpawnX, slot, BombRules.SpawnX, BombRules.SpawnY) > BombRules.PickupRadiusMeters);
        }

        Assert.False(ArenaMap.IsBodyBlocked(BombRules.SpawnX, BombRules.SpawnY));
        Assert.True(ArenaRoute.Clear(ArenaMap.ConquerSpawnX, 0, BombRules.SpawnX, BombRules.SpawnY));
    }

    [Fact]
    public void BothSitesAreReachableFromBothSpawns()
    {
        Assert.True(ArenaRoute.HasPath(ArenaMap.ConquerSpawnX, 0, BombRules.SiteA.X, BombRules.SiteA.Y));
        Assert.True(ArenaRoute.HasPath(ArenaMap.ConquerSpawnX, 0, BombRules.SiteB.X, BombRules.SiteB.Y));
        Assert.True(ArenaRoute.HasPath(ArenaMap.ProtectSpawnX, 0, BombRules.SiteA.X, BombRules.SiteA.Y));
        Assert.True(ArenaRoute.HasPath(ArenaMap.ProtectSpawnX, 0, BombRules.SiteB.X, BombRules.SiteB.Y));
        Assert.False(ArenaMap.IsBodyBlocked(BombRules.SiteA.X, BombRules.SiteA.Y));
        Assert.False(ArenaMap.IsBodyBlocked(BombRules.SiteB.X, BombRules.SiteB.Y));
    }

    [Fact]
    public void AKilnWallBlocksMovementAndAShot()
    {
        Assert.True(ArenaMap.IsBodyBlocked(-2.5, -1));
        var stopped = ArenaMap.ResolveMove(-3.8, -1, -2.5, -1);
        Assert.Equal(-3.8, stopped.X);
        Assert.Equal(-1, stopped.Y);
        Assert.True(CombatGeometry.CoverBetween(-3.8, -1, -1.2, -1));
        Assert.False(CombatGeometry.CoverBetween(0, 0, 2, 0));
    }

    [Fact]
    public void BombPickupStillRequiresAClearLine()
    {
        Assert.False(BombRules.InReach(-3.8, -1, -1.2, -1, BombRules.PickupRadiusMeters));
        Assert.True(BombRules.InReach(-3.8, -1, -3.8, -0.2, BombRules.PickupRadiusMeters));
    }

    [Fact]
    public void PlantAndDefuseStillWorkOnBothSites()
    {
        PlantAndDefuse(BombRules.SiteA);
        PlantAndDefuse(BombRules.SiteB);
    }

    private static void PlantAndDefuse(BombSite site)
    {
        var driver = new SessionDriver(phaseScale: 20);
        driver.StartMatch((1, "ada"), (2, "beau"));
        driver.EnterLiveRound();
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);
        driver.WalkToward(conquer, BombRules.SpawnX, BombRules.SpawnY, 1.2);
        driver.Tick(2);
        Assert.Equal(conquer, driver.Session.BombSnapshot().CarrierId);
        driver.WalkToward(conquer, site.X, site.Y, 1.2);
        driver.Stop(conquer);
        Assert.True(driver.Session.TryHoldBomb(conquer, BombActions.Plant, true, out var error), error);
        driver.WaitPhase((BombRules.PlantMilliseconds / 1000.0) + 0.4);
        Assert.Equal(BombStates.Planted, driver.Session.BombSnapshot().BombState);
        Assert.Equal(site.Id, driver.Session.BombSnapshot().SiteId);

        driver.WalkToward(protect, site.X, site.Y, 1.2);
        driver.Stop(protect);
        Assert.True(driver.Session.TryHoldBomb(protect, BombActions.Defuse, true, out error), error);
        driver.WaitPhase((BombRules.DefuseMilliseconds / 1000.0) + 0.2);
        Assert.Equal(MatchPhases.RoundEnd, driver.Session.PhaseSnapshot().Phase);
        Assert.Equal(LobbySides.Protect, driver.Session.PhaseSnapshot().LastRoundWinner);
        Assert.Equal(RoundEndOrder.Objective, driver.Session.PhaseSnapshot().LastRoundEndCause);
    }
}
