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
        Assert.True(ArenaMap.IsInsideWalls(-20, 0));
        Assert.True(ArenaMap.IsBodyBlocked(-20, 0));
        Assert.True(ArenaMap.IsBodyBlocked(-21.1, 0));
        Assert.True(ArenaMap.IsInsideCover(-8, 5));
        Assert.True(ArenaMap.IsBodyBlocked(-8, 5));
        Assert.False(ArenaMap.IsBodyBlocked(-19.4, 0));
        Assert.False(ArenaMap.IsBodyBlocked(-8, 4.6));
        var jumpedWall = ArenaMap.ResolveMove(-19.4, 0, -21.1, 0);
        Assert.Equal(-19.4, jumpedWall.X);
        Assert.Equal(0, jumpedWall.Y);
        Assert.False(ArenaMap.IsBodyBlocked(jumpedWall.X, jumpedWall.Y));
        var stopped = ArenaMap.ResolveMove(-8, 4, -8, 6);
        Assert.Equal(-8, stopped.X);
        Assert.Equal(4, stopped.Y);
        Assert.False(ArenaMap.IsBodyBlocked(stopped.X, stopped.Y));

        var towardWall = (-18.0, 0.0);
        for (var step = 0; step < 40; step++)
        {
            towardWall = ArenaMap.ResolveMove(towardWall.Item1, towardWall.Item2, towardWall.Item1 - 0.12, towardWall.Item2);
            Assert.False(ArenaMap.IsBodyBlocked(towardWall.Item1, towardWall.Item2));
        }

        Assert.True(towardWall.Item1 >= -19.4 - 1e-9);
        Assert.True(towardWall.Item1 < -19.2);

        var towardCover = (-8.0, 4.0);
        for (var step = 0; step < 40; step++)
        {
            towardCover = ArenaMap.ResolveMove(towardCover.Item1, towardCover.Item2, towardCover.Item1, towardCover.Item2 + 0.12);
            Assert.False(ArenaMap.IsBodyBlocked(towardCover.Item1, towardCover.Item2));
        }

        Assert.True(towardCover.Item2 <= 4.6 + 1e-9);
        Assert.True(towardCover.Item2 > 4.4);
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
        Assert.Equal(260, Characters.Brakk.Health);
        Assert.Equal(24, Characters.Brakk.Damage);
        Assert.Equal(210, Characters.Vexa.Health);
        Assert.Equal(210, Characters.Oryn.Health);
        Assert.Equal("Fireball", Characters.Vexa.AttackName);
        Assert.Equal("Hunting Arrow", Characters.Oryn.AttackName);
        Assert.Equal(["rmb", "q", "e", "space", "f"], Characters.SkillSlots);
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
