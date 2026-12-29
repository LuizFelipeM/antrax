using Antrax.Protocol;
using Antrax.Server;

namespace Antrax.UnitTests;

public sealed class CharacterSkillTests
{
    [Fact]
    public void PlaytestFileCanChangeHealthWithoutARebuild()
    {
        var path = Path.Combine(Path.GetTempPath(), "antrax-playtest-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, """{"characters":{"brakk":{"health":333,"speedMetersPerSecond":6.8,"attackName":"Drill-hammer swing","damage":24,"cooldownSeconds":0.6,"rangeMeters":2.0,"arcDegrees":100}}}""");
        try
        {
            PlaytestNumbers.Reload(path);
            Assert.Equal(333, Characters.Brakk.Health);
        }
        finally
        {
            PlaytestNumbers.Reload();
            File.Delete(path);
        }
    }

    [Fact]
    public void UnknownAndReservedRSlotsAreRefused()
    {
        var driver = LiveDuel("brakk", "oryn");
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        Assert.False(driver.Session.TrySkill(conquer, "r", 0, 0, null, out var error));
        Assert.Equal("unknown skill slot", error);
        Assert.False(driver.Session.TrySkill(conquer, "g", 0, 0, null, out error));
        Assert.Equal("unknown skill slot", error);
    }

    [Fact]
    public void SkillOutsideALiveRoundIsRefused()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        Assert.False(driver.Session.TrySkill(1, "q", 0, 0, null, out var error));
        Assert.Equal("cannot fight in this phase", error);
    }

    [Fact]
    public void BloodAxeHitsAnEnemyAndCoverBlocksIt()
    {
        var driver = LiveDuel("brakk", "oryn");
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);
        driver.WalkToward(conquer, 0, 0, 0.6);
        driver.WalkToward(protect, 1.5, 0, 0.6);
        var before = driver.Body(protect).Health ?? 0;
        Assert.True(driver.Session.TrySkill(conquer, "rmb", driver.Body(protect).X, driver.Body(protect).Y, null, out var error), error);
        driver.Tick(40, 0.05);
        Assert.True((driver.Body(protect).Health ?? 0) < before);

        driver.WalkToward(conquer, -5.5, 6, 0.5);
        driver.WalkToward(protect, -10.5, 6, 0.5);
        Thread.Sleep(3600);
        driver.Tick();
        var blocked = driver.Body(protect).Health;
        Assert.True(driver.Session.TrySkill(conquer, "rmb", driver.Body(protect).X, driver.Body(protect).Y, null, out error), error);
        driver.Tick(40, 0.05);
        Assert.Equal(blocked, driver.Body(protect).Health);
    }

    [Fact]
    public void FireballAppliesIgniteThatCannotKill()
    {
        var driver = LiveDuel("vexa", "oryn");
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);
        driver.WalkToward(conquer, 0, 0, 0.6);
        driver.WalkToward(protect, 1.4, 0, 0.6);
        Assert.True(driver.Session.TryAttack(conquer, driver.Body(protect).X, driver.Body(protect).Y, out var error), error);
        driver.Tick(20, 0.05);
        var afterHit = driver.Body(protect).Health ?? 0;
        Assert.True(afterHit < Characters.Oryn.Health);
        driver.Tick(10, 0.05);
        Assert.True(driver.Body(protect).Alive);
        Assert.True((driver.Body(protect).Health ?? 0) >= 1);
    }

    [Fact]
    public void FlamestrikeHitsOverCover()
    {
        var driver = LiveDuel("vexa", "oryn");
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);
        driver.WalkToward(conquer, -5.5, 6, 0.5);
        driver.WalkToward(protect, -10.5, 6, 0.5);
        var before = driver.Body(protect).Health ?? 0;
        Assert.True(driver.Session.TrySkill(conquer, "q", driver.Body(protect).X, driver.Body(protect).Y, null, out var error), error);
        driver.Tick(40, 0.05);
        Assert.True((driver.Body(protect).Health ?? 0) < before);
    }

    [Fact]
    public void RefusedSkillInterruptsAPlant()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        driver.EnterLiveRound();
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        driver.WalkToward(conquer, BombRules.SpawnX, BombRules.SpawnY, 1.2);
        driver.Tick(2);
        driver.WalkToward(conquer, BombRules.SiteA.X, BombRules.SiteA.Y, 1.2);
        driver.Stop(conquer);
        Assert.True(driver.Session.TryHoldBomb(conquer, BombActions.Plant, true, out var error), error);
        driver.WaitPhase(0.3);
        Assert.True(driver.Session.TrySkill(conquer, "f", driver.Body(conquer).X, driver.Body(conquer).Y, true, out error), error);
        Assert.False(driver.Session.TrySkill(conquer, "f", driver.Body(conquer).X, driver.Body(conquer).Y, true, out error));
        Assert.Equal(BombActions.None, driver.Session.BombSnapshot().BombAction);
    }

    [Fact]
    public void HeroicChargeIgnoresEnergyAndUsesTheOneSecondCooldown()
    {
        var driver = LiveDuel("brakk", "oryn");
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        Assert.True(driver.Session.TrySkill(conquer, "f", driver.Body(conquer).X, driver.Body(conquer).Y, true, out var error), error);
        driver.Tick(4, 0.05);
        Assert.True((driver.Body(conquer).SkillF ?? 0) > 0);
        Assert.False(driver.Session.TrySkill(conquer, "f", driver.Body(conquer).X, driver.Body(conquer).Y, true, out error));
        Assert.Equal("skill on cooldown", error);
    }

    [Fact]
    public void RainOfArrowsDealsTheSettledTwentyDamage()
    {
        var driver = LiveDuel("oryn", "vexa");
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);
        driver.WalkToward(conquer, 0, 0, 0.6);
        driver.WalkToward(protect, 1.6, 0, 0.6);
        var before = driver.Body(protect).Health ?? 0;
        Assert.True(driver.Session.TrySkill(conquer, "q", driver.Body(protect).X, driver.Body(protect).Y, null, out var error), error);
        driver.Tick(60, 0.05);
        var lost = before - (driver.Body(protect).Health ?? 0);
        Assert.InRange(lost, 18, 22);
    }

    [Fact]
    public void DeathDoesNotClearASkillCooldown()
    {
        var driver = LiveDuel("brakk", "oryn");
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);
        driver.WalkToward(conquer, 0, 0, 0.6);
        driver.WalkToward(protect, 1.4, 0, 0.6);
        Assert.True(driver.Session.TrySkill(conquer, "e", driver.Body(conquer).X, driver.Body(conquer).Y, null, out var error), error);
        driver.Tick(8, 0.05);
        Assert.True((driver.Body(conquer).SkillE ?? 0) > 0);
        for (var shot = 0; shot < 30 && driver.Body(conquer).Alive == true; shot++)
        {
            Assert.True(driver.Session.TryAttack(protect, driver.Body(conquer).X, driver.Body(conquer).Y, out error), error);
            Thread.Sleep(280);
            driver.Tick(8, 0.05);
        }

        Assert.False(driver.Body(conquer).Alive);
        Assert.True((driver.Body(conquer).SkillE ?? 0) > 0);
    }

    [Fact]
    public void WarShoutShieldsANearbyAlly()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"), (3, "cam"), (4, "dee"));
        var conquer = driver.Session.SidesSnapshot().Players.Where(player => player.Side == LobbySides.Conquer).Select(player => player.PlayerId).ToArray();
        Assert.True(driver.Session.TryPickCharacter(conquer[0], "brakk", out var error), error);
        driver.EnterLiveRound();
        driver.WalkToward(conquer[0], 0, 0, 0.5);
        driver.WalkToward(conquer[1], 0.8, 0, 0.5);
        Assert.True(driver.Session.TrySkill(conquer[0], "e", 0, 0, null, out error), error);
        driver.Tick(10, 0.05);
        Assert.True((driver.Body(conquer[0]).Shield ?? 0) > 0);
        Assert.True((driver.Body(conquer[1]).Shield ?? 0) > 0);
    }

    private static SessionDriver LiveDuel(string conquerCharacter, string protectCharacter)
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);
        Assert.True(driver.Session.TryPickCharacter(conquer, conquerCharacter, out var error), error);
        Assert.True(driver.Session.TryPickCharacter(protect, protectCharacter, out error), error);
        driver.EnterLiveRound();
        return driver;
    }
}
