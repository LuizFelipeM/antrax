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
        Assert.True(ArenaMap.IsInsideCover(-2.5, -1));
        Assert.True(ArenaMap.IsBlocked(-31.5, 0));
        Assert.False(ArenaMap.IsBlocked(0, 0));
        Assert.True(ArenaMap.IsInsideWalls(-30, 0));
        Assert.True(ArenaMap.IsBodyBlocked(-30, 0));
        Assert.True(ArenaMap.IsBodyBlocked(-31.65, 0));
        Assert.True(ArenaMap.IsInsideCover(-16, 15.5));
        Assert.True(ArenaMap.IsBodyBlocked(-16, 15.5));
        Assert.False(ArenaMap.IsInsideCover(-16, 14.2));
        Assert.False(ArenaMap.IsBodyBlocked(-28, 0));
        Assert.False(ArenaMap.IsBodyBlocked(-16, 14.2));
        Assert.False(ArenaMap.IsBodyBlocked(-28, -3));
        Assert.True(ArenaMap.CoverHeightMeters > 1.8);
        var jumpedWall = ArenaMap.ResolveMove(-28.5, 0, -31.65, 0);
        Assert.Equal(-28.5, jumpedWall.X);
        Assert.Equal(0, jumpedWall.Y);
        Assert.False(ArenaMap.IsBodyBlocked(jumpedWall.X, jumpedWall.Y));
        var stopped = ArenaMap.ResolveMove(-16, 14.2, -16, 15.5);
        Assert.Equal(-16, stopped.X);
        Assert.Equal(14.2, stopped.Y);
        Assert.False(ArenaMap.IsBodyBlocked(stopped.X, stopped.Y));

        var towardWall = (-28.0, 0.0);
        for (var step = 0; step < 40; step++)
        {
            towardWall = ArenaMap.ResolveMove(towardWall.Item1, towardWall.Item2, towardWall.Item1 - 0.18, towardWall.Item2);
            Assert.False(ArenaMap.IsBodyBlocked(towardWall.Item1, towardWall.Item2));
        }

        Assert.True(towardWall.Item1 >= -29.4 - 1e-9);
        Assert.True(towardWall.Item1 < -29.1);

        var towardCover = (-16.0, 14.2);
        for (var step = 0; step < 40; step++)
        {
            towardCover = ArenaMap.ResolveMove(towardCover.Item1, towardCover.Item2, towardCover.Item1, towardCover.Item2 + 0.18);
            Assert.False(ArenaMap.IsBodyBlocked(towardCover.Item1, towardCover.Item2));
        }

        Assert.True(towardCover.Item2 <= 14.4 + 1e-9);
        Assert.True(towardCover.Item2 > 14.1);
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
        Assert.Equal("A", BombRules.SiteAt(9, 11)?.Id);
        Assert.Equal("B", BombRules.SiteAt(10, -16)?.Id);
        Assert.Null(BombRules.SiteAt(0, 0));
        Assert.Equal(-24, BombRules.SpawnX);
        Assert.Equal(0, BombRules.SpawnY);
    }

    [Fact]
    public void CoverBetweenBlocksAStraightShotThroughABlock()
    {
        Assert.True(CombatGeometry.CoverBetween(-3.8, -1, -1.2, -1));
        Assert.True(CombatGeometry.CoverBetween(-16, 14.2, -16, 16.8));
        Assert.False(CombatGeometry.CoverBetween(-4.5, -1, -3.8, -1));
        Assert.False(CombatGeometry.CoverBetween(-28, -3, -24, 0));
        Assert.False(CombatGeometry.CoverBetween(0, 0, 2, 0));
    }
}
