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
        Assert.True(ArenaMap.IsInsideCover(-12, 9));
        Assert.True(ArenaMap.IsBlocked(-31.5, 0));
        Assert.False(ArenaMap.IsBlocked(0, 0));
        Assert.True(ArenaMap.IsInsideWalls(-30, 0));
        Assert.True(ArenaMap.IsBodyBlocked(-30, 0));
        Assert.True(ArenaMap.IsBodyBlocked(-31.65, 0));
        Assert.True(ArenaMap.IsInsideCover(-14, 9));
        Assert.True(ArenaMap.IsBodyBlocked(-14, 9));
        Assert.False(ArenaMap.IsInsideCover(-12, 7.5));
        Assert.False(ArenaMap.IsBodyBlocked(-29.1, 0));
        Assert.False(ArenaMap.IsBodyBlocked(-12, 6.3));
        Assert.False(ArenaMap.IsBodyBlocked(-24, -6));
        Assert.True(ArenaMap.CoverLengthMeters > ArenaMap.CoverThicknessMeters * 4);
        Assert.True(ArenaMap.CoverThicknessMeters < 1);
        Assert.True(ArenaMap.CoverHeightMeters > 1.8);
        var jumpedWall = ArenaMap.ResolveMove(-29.1, 0, -31.65, 0);
        Assert.Equal(-29.1, jumpedWall.X);
        Assert.Equal(0, jumpedWall.Y);
        Assert.False(ArenaMap.IsBodyBlocked(jumpedWall.X, jumpedWall.Y));
        var stopped = ArenaMap.ResolveMove(-12, 6, -12, 9);
        Assert.Equal(-12, stopped.X);
        Assert.Equal(6, stopped.Y);
        Assert.False(ArenaMap.IsBodyBlocked(stopped.X, stopped.Y));

        var towardWall = (-27.0, 0.0);
        for (var step = 0; step < 40; step++)
        {
            towardWall = ArenaMap.ResolveMove(towardWall.Item1, towardWall.Item2, towardWall.Item1 - 0.18, towardWall.Item2);
            Assert.False(ArenaMap.IsBodyBlocked(towardWall.Item1, towardWall.Item2));
        }

        Assert.True(towardWall.Item1 >= -29.1 - 1e-9);
        Assert.True(towardWall.Item1 < -28.8);

        var towardCover = (-12.0, 6.0);
        for (var step = 0; step < 40; step++)
        {
            towardCover = ArenaMap.ResolveMove(towardCover.Item1, towardCover.Item2, towardCover.Item1, towardCover.Item2 + 0.18);
            Assert.False(ArenaMap.IsBodyBlocked(towardCover.Item1, towardCover.Item2));
        }

        Assert.True(towardCover.Item2 <= 8.1 + 1e-9);
        Assert.True(towardCover.Item2 > 7.8);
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
        Assert.Equal("A", BombRules.SiteAt(6, 12)?.Id);
        Assert.Equal("B", BombRules.SiteAt(6, -12)?.Id);
        Assert.Null(BombRules.SiteAt(0, 0));
        Assert.Equal(-19.5, BombRules.SpawnX);
        Assert.Equal(0, BombRules.SpawnY);
    }

    [Fact]
    public void CoverBetweenBlocksAStraightShotThroughABlock()
    {
        Assert.True(CombatGeometry.CoverBetween(-15, 9, -9, 9));
        Assert.True(CombatGeometry.CoverBetween(-12, 6, -12, 12));
        Assert.False(CombatGeometry.CoverBetween(-7.2, 6, -7.2, 12));
        Assert.False(CombatGeometry.CoverBetween(-24, -6, 0, -6));
        Assert.False(CombatGeometry.CoverBetween(0, 0, 2, 0));
    }
}
