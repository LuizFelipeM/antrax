using Antrax.Protocol;

namespace Antrax.UnitTests;

public sealed class ProtocolRulesTests
{
    [Fact]
    public void ScreenRelativeWMovesUpTheScreen()
    {
        var (x, y) = ArenaMap.ScreenRelativeMove(w: true, a: false, s: false, d: false);
        Assert.True(x < 0);
        Assert.True(y < 0);
        Assert.Equal(1, Math.Sqrt((x * x) + (y * y)), 5);
    }

    [Fact]
    public void CoverAndWallsBlockTheSharedMap()
    {
        Assert.True(ArenaMap.IsInsideCover(-8, 6));
        Assert.True(ArenaMap.IsBlocked(-21, 0));
        Assert.False(ArenaMap.IsBlocked(0, 0));
        var stopped = ArenaMap.ResolveMove(-8, 4, -8, 6);
        Assert.Equal(-8, stopped.X);
        Assert.Equal(4, stopped.Y);
    }

    [Fact]
    public void RoundEndOrderPrefersObjectiveThenEliminationThenTimer()
    {
        Assert.Equal(LobbySides.Conquer, RoundEndOrder.Resolve(LobbySides.Conquer, LobbySides.Protect, LobbySides.Protect));
        Assert.Equal(LobbySides.Protect, RoundEndOrder.Resolve(null, LobbySides.Protect, LobbySides.Protect));
        Assert.Equal(LobbySides.Protect, RoundEndOrder.Resolve(null, null, LobbySides.Protect));
    }

    [Fact]
    public void CombatRosterMatchesTheSettledCharacters()
    {
        Assert.Equal(160, Characters.Brakk.Health);
        Assert.Equal(24, Characters.Brakk.Damage);
        Assert.Equal(120, Characters.Vexa.Health);
        Assert.Equal(100, Characters.Oryn.Health);
        Assert.Equal(["vexa", "brakk", "oryn"], Characters.FallbackOrder.Select(character => character.Id));
    }

    [Fact]
    public void BombSitesAndSpawnMatchTheSettledMap()
    {
        Assert.Equal("A", BombRules.SiteAt(4, 8)?.Id);
        Assert.Equal("B", BombRules.SiteAt(4, -8)?.Id);
        Assert.Null(BombRules.SiteAt(0, 0));
        Assert.Equal(-13, BombRules.SpawnX);
        Assert.Equal(0, BombRules.SpawnY);
    }

    [Fact]
    public void CoverBetweenBlocksAStraightShotThroughABlock()
    {
        Assert.True(CombatGeometry.CoverBetween(-10, 6, -6, 6));
        Assert.False(CombatGeometry.CoverBetween(0, 0, 2, 0));
    }
}
