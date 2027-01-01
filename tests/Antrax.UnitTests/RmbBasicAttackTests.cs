using Antrax.Protocol;
using Antrax.Server;

namespace Antrax.UnitTests;

public sealed class RmbBasicAttackTests
{
    public RmbBasicAttackTests()
    {
        PlaytestNumbers.Reload();
    }

    [Fact]
    public void FiledEdgeAddsBasicAttackDamageToSteadyShot()
    {
        var driver = OpeningDuel("oryn", "vexa");
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);
        Assert.True(driver.Session.TryPurchase(conquer, PurchaseActions.Buy, "filed-edge", null, out var error), error);
        driver.EnterLiveRound();
        CloseIn(driver, conquer, protect);
        var before = driver.Body(protect).Health ?? 0;
        Assert.True(driver.Session.TrySkill(conquer, "rmb", driver.Body(protect).X, driver.Body(protect).Y, null, out error), error);
        driver.Tick(40, 0.05);
        Assert.Equal(30, before - (driver.Body(protect).Health ?? 0));
    }

    [Fact]
    public void FiledEdgeAddsBasicAttackDamageToBloodSword()
    {
        var driver = OpeningDuel("brakk", "oryn");
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);
        Assert.True(driver.Session.TryPurchase(conquer, PurchaseActions.Buy, "filed-edge", null, out var error), error);
        driver.EnterLiveRound();
        CloseIn(driver, conquer, protect);
        var before = driver.Body(protect).Health ?? 0;
        Assert.True(driver.Session.TrySkill(conquer, "rmb", driver.Body(protect).X, driver.Body(protect).Y, null, out error), error);
        driver.Tick(40, 0.05);
        Assert.Equal(18, before - (driver.Body(protect).Health ?? 0));
    }

    [Fact]
    public void AbilityPowerChangesRainOfArrowsAndLeavesSteadyShotAlone()
    {
        var driver = AfterFirstIntermission("oryn", "vexa");
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);
        Assert.True(driver.Session.TryPurchase(conquer, PurchaseActions.Buy, "pulse-capacitor", null, out var error), error);
        EnterNextLiveRound(driver);
        CloseIn(driver, conquer, protect);

        var beforeRmb = driver.Body(protect).Health ?? 0;
        Assert.True(driver.Session.TrySkill(conquer, "rmb", driver.Body(protect).X, driver.Body(protect).Y, null, out error), error);
        driver.Tick(40, 0.05);
        Assert.Equal(28, beforeRmb - (driver.Body(protect).Health ?? 0));

        var flamestrike = AfterFirstIntermission("vexa", "oryn");
        var vexa = flamestrike.IdOnSide(LobbySides.Conquer);
        var oryn = flamestrike.IdOnSide(LobbySides.Protect);
        Assert.True(flamestrike.Session.TryPurchase(vexa, PurchaseActions.Buy, "pulse-capacitor", null, out error), error);
        EnterNextLiveRound(flamestrike);
        CloseIn(flamestrike, vexa, oryn);
        var beforeQ = flamestrike.Body(oryn).Health ?? 0;
        Assert.True(flamestrike.Session.TrySkill(vexa, "q", flamestrike.Body(oryn).X, flamestrike.Body(oryn).Y, null, out error), error);
        flamestrike.Tick(40, 0.05);
        Assert.Equal(28, beforeQ - (flamestrike.Body(oryn).Health ?? 0));
    }

    [Fact]
    public void CrystalVestReducesSteadyShotAndLeavesRainOfArrowsAlone()
    {
        var driver = AfterFirstIntermission("oryn", "vexa");
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);
        Assert.True(driver.Session.TryPurchase(protect, PurchaseActions.Buy, "crystal-vest", null, out var error), error);
        EnterNextLiveRound(driver);
        CloseIn(driver, conquer, protect);

        var beforeRmb = driver.Body(protect).Health ?? 0;
        Assert.True(driver.Session.TrySkill(conquer, "rmb", driver.Body(protect).X, driver.Body(protect).Y, null, out error), error);
        driver.Tick(40, 0.05);
        Assert.Equal(EconomyMath.DamageTaken(28, 3), beforeRmb - (driver.Body(protect).Health ?? 0));

        driver.Tick(8, 0.05);
        var beforeQ = driver.Body(protect).Health ?? 0;
        Assert.True(driver.Session.TrySkill(conquer, "q", driver.Body(protect).X, driver.Body(protect).Y, null, out error), error);
        driver.Tick(60, 0.05);
        var rainLost = beforeQ - (driver.Body(protect).Health ?? 0);
        Assert.InRange(rainLost, 18, 22);
    }

    [Fact]
    public void StrikeTunerShortensSteadyShotAndOverclockDoesNot()
    {
        var tuned = AfterFirstIntermission("oryn", "vexa");
        var tunedOryn = tuned.IdOnSide(LobbySides.Conquer);
        Assert.True(tuned.Session.TryPurchase(tunedOryn, PurchaseActions.Buy, "strike-tuner", null, out var error), error);
        EnterNextLiveRound(tuned);
        CloseIn(tuned, tunedOryn, tuned.IdOnSide(LobbySides.Protect));
        Assert.True(tuned.Session.TrySkill(tunedOryn, "rmb", 1, 0, null, out error), error);
        var tunedLeft = tuned.Body(tunedOryn).SkillRmb ?? 0;
        Assert.InRange(tunedLeft, 5.5, 5.75);

        var overclocked = AfterFirstIntermission("oryn", "vexa");
        var overclockOryn = overclocked.IdOnSide(LobbySides.Conquer);
        Assert.True(overclocked.Session.TryPurchase(overclockOryn, PurchaseActions.Buy, "overclock-matrix", null, out error), error);
        EnterNextLiveRound(overclocked);
        CloseIn(overclocked, overclockOryn, overclocked.IdOnSide(LobbySides.Protect));
        Assert.True(overclocked.Session.TrySkill(overclockOryn, "rmb", 1, 0, null, out error), error);
        var overclockLeft = overclocked.Body(overclockOryn).SkillRmb ?? 0;
        Assert.InRange(overclockLeft, 5.85, 6.05);
        overclocked.Tick(30, 0.05);

        Assert.True(overclocked.Session.TrySkill(overclockOryn, "q", 1, 0, null, out error), error);
        var rainLeft = overclocked.Body(overclockOryn).SkillQ ?? 0;
        Assert.InRange(rainLeft, 7.7, 8.05);
    }

    [Fact]
    public void RangeBeadExtendsSteadyShotPastTheBaseRange()
    {
        var missed = LiveDuel("oryn", "vexa");
        var missOryn = missed.IdOnSide(LobbySides.Conquer);
        var missTarget = missed.IdOnSide(LobbySides.Protect);
        PlaceApart(missed, missOryn, missTarget, 22.5);
        var missBefore = missed.Body(missTarget).Health ?? 0;
        Assert.True(missed.Session.TrySkill(missOryn, "rmb", missed.Body(missTarget).X, missed.Body(missTarget).Y, null, out var error), error);
        missed.Tick(40, 0.05);
        Assert.Equal(missBefore, missed.Body(missTarget).Health);

        var reached = AfterFirstIntermission("oryn", "vexa");
        var reachOryn = reached.IdOnSide(LobbySides.Conquer);
        var reachTarget = reached.IdOnSide(LobbySides.Protect);
        Assert.True(reached.Session.TryPurchase(reachOryn, PurchaseActions.Buy, "range-bead", null, out error), error);
        EnterNextLiveRound(reached);
        PlaceApart(reached, reachOryn, reachTarget, 22.5);
        var reachBefore = reached.Body(reachTarget).Health ?? 0;
        Assert.True(reached.Session.TrySkill(reachOryn, "rmb", reached.Body(reachTarget).X, reached.Body(reachTarget).Y, null, out error), error);
        reached.Tick(40, 0.05);
        Assert.True((reached.Body(reachTarget).Health ?? 0) < reachBefore);
    }

    private static void CloseIn(SessionDriver driver, int conquer, int protect)
    {
        driver.WalkToward(conquer, 0, 0, 0.6);
        driver.WalkToward(protect, 2.4, 0, 0.6);
    }

    private static void PlaceApart(SessionDriver driver, int conquer, int protect, double meters)
    {
        driver.WalkToward(conquer, -6, 13, 0.15);
        driver.WalkToward(protect, -6 + meters, 13, 0.15);
        var from = driver.Body(conquer);
        var to = driver.Body(protect);
        var dx = (to.X ?? 0) - (from.X ?? 0);
        var dy = (to.Y ?? 0) - (from.Y ?? 0);
        Assert.InRange(Math.Sqrt((dx * dx) + (dy * dy)), meters - 0.2, meters + 0.2);
    }

    private static SessionDriver AfterFirstIntermission(string conquerCharacter, string protectCharacter)
    {
        var driver = LiveDuel(conquerCharacter, protectCharacter);
        driver.JumpPhase(ProtocolDefaults.RoundSeconds);
        Assert.Equal(MatchPhases.RoundEnd, driver.Session.PhaseSnapshot().Phase);
        driver.JumpPhase(ProtocolDefaults.RoundEndSeconds);
        Assert.Equal(MatchPhases.Intermission, driver.Session.PhaseSnapshot().Phase);
        return driver;
    }

    private static void EnterNextLiveRound(SessionDriver driver)
    {
        driver.JumpPhase(ProtocolDefaults.IntermissionSeconds);
        driver.WaitUntilPhase(MatchPhases.RoundLive, TimeSpan.FromSeconds(5));
    }

    private static SessionDriver OpeningDuel(string conquerCharacter, string protectCharacter)
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);
        Assert.True(driver.Session.TryPickCharacter(conquer, conquerCharacter, out var error), error);
        Assert.True(driver.Session.TryPickCharacter(protect, protectCharacter, out error), error);
        return driver;
    }

    private static SessionDriver LiveDuel(string conquerCharacter, string protectCharacter)
    {
        var driver = OpeningDuel(conquerCharacter, protectCharacter);
        driver.EnterLiveRound();
        return driver;
    }
}
