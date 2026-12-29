using Antrax.Protocol;
using Antrax.Server;

namespace Antrax.UnitTests;

public sealed class EconomyStoreTests
{
    public EconomyStoreTests()
    {
        PlaytestNumbers.Reload();
    }

    [Fact]
    public void DefenseAndCooldownCurvesMatchTheSettledBands()
    {
        Assert.Equal(3, EconomyMath.ApplyDefense(3));
        Assert.Equal(8, EconomyMath.ApplyDefense(10));
        Assert.Equal(9.75, EconomyMath.ApplyDefense(15));
        Assert.Equal(10.5, EconomyMath.ApplyDefense(18));
        Assert.Equal(17, EconomyMath.DamageTaken(20, 3));
        Assert.Equal(0.05, EconomyMath.ApplyCooldownReduction(0.05));
        Assert.Equal(0.12, EconomyMath.ApplyCooldownReduction(0.12));
        Assert.Equal(0.40, EconomyMath.ApplyCooldownReduction(0.80));
        Assert.Equal(100, EconomyMath.SellBack(200));
        Assert.Equal(125, EconomyMath.SellBack(250));
    }

    [Fact]
    public void OpeningBuyUsesStartingCashAndUndoRestoresIt()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        Assert.Equal(400, driver.Session.CyberCreditsOf(1));
        Assert.True(driver.Session.TryPurchase(1, PurchaseActions.Buy, "crystal-chip", null, out var error), error);
        Assert.Equal(200, driver.Session.CyberCreditsOf(1));
        Assert.Equal(["crystal-chip"], driver.Session.ItemsOf(1));
        Assert.True(driver.Session.TryPurchase(1, PurchaseActions.Undo, "crystal-chip", null, out error), error);
        Assert.Equal(400, driver.Session.CyberCreditsOf(1));
        Assert.Empty(driver.Session.ItemsOf(1));
    }

    [Fact]
    public void EachItemIsBoughtOnceAndSlotsStartAtThree()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        Assert.True(driver.Session.TryPurchase(1, PurchaseActions.Buy, "crystal-chip", null, out var error), error);
        Assert.False(driver.Session.TryPurchase(1, PurchaseActions.Buy, "crystal-chip", null, out error));
        Assert.Equal("item already owned", error);
        Assert.True(driver.Session.TryPurchase(1, PurchaseActions.Undo, "crystal-chip", null, out error), error);
        Assert.True(driver.Session.TryPurchase(1, PurchaseActions.Buy, "spare-battery", null, out error), error);
        Assert.False(driver.Session.TryPurchase(1, PurchaseActions.Buy, "filed-edge", null, out error));
        Assert.Equal("not enough cyber credits", error);
    }

    [Fact]
    public void LiveRoundRefusesBuyingAndDeathClearsItems()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        Assert.True(driver.Session.TryPurchase(1, PurchaseActions.Buy, "crystal-chip", null, out var error), error);
        driver.EnterLiveRound();
        Assert.False(driver.Session.TryPurchase(1, PurchaseActions.Buy, "spare-battery", null, out error));
        Assert.Equal("store is closed", error);
        var self = driver.Body(1);
        Assert.Equal(128, self.MaxHealth);
        var enemy = driver.Session.SidesSnapshot().Players.First(player => player.PlayerId != 1).PlayerId;
        Kill(driver, enemy, 1);
        Assert.Empty(driver.Session.ItemsOf(1));
    }

    [Fact]
    public void SaveBonusPaysWhenTheOpeningBuySpendsNothing()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        driver.EnterLiveRound();
        driver.JumpPhase(ProtocolDefaults.RoundSeconds);
        Assert.Equal(MatchPhases.RoundEnd, driver.Session.PhaseSnapshot().Phase);
        var winner = driver.Session.SidesSnapshot().Players.First(player => player.Side == driver.Session.PhaseSnapshot().LastRoundWinner).PlayerId;
        var loser = winner == 1 ? 2 : 1;
        Assert.Equal(400 + 1800 + 100, driver.Session.CyberCreditsOf(winner));
        Assert.Equal(400 + 1400 + 100, driver.Session.CyberCreditsOf(loser));
    }

    [Fact]
    public void BuyingSkipsTheSaveBonusAndSellReturnsHalfAfterTheBuyPhase()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        Assert.True(driver.Session.TryPurchase(1, PurchaseActions.Buy, "crystal-chip", null, out var error), error);
        driver.EnterLiveRound();
        driver.JumpPhase(ProtocolDefaults.RoundSeconds);
        Assert.Equal(MatchPhases.RoundEnd, driver.Session.PhaseSnapshot().Phase);
        var afterRound = driver.Session.CyberCreditsOf(1);
        Assert.True(afterRound is 200 + 1800 or 200 + 1400);
        driver.JumpPhase(ProtocolDefaults.RoundEndSeconds);
        Assert.Equal(MatchPhases.Intermission, driver.Session.PhaseSnapshot().Phase);
        Assert.True(driver.Session.TryPurchase(1, PurchaseActions.Sell, "crystal-chip", null, out error), error);
        Assert.Equal(afterRound + 100, driver.Session.CyberCreditsOf(1));
        Assert.Empty(driver.Session.ItemsOf(1));
    }

    [Fact]
    public void TeammatesSeeCashAndEnemiesSeeItemsOnlyAfterTheRoundBegins()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"), (3, "cam"), (4, "dee"));
        var sides = driver.Session.SidesSnapshot().Players;
        var ada = sides.First(player => player.Name == "ada");
        var teammate = sides.First(player => player.Side == ada.Side && player.PlayerId != ada.PlayerId);
        var enemy = sides.First(player => player.Side != ada.Side);
        Assert.True(driver.Session.TryPurchase(ada.PlayerId, PurchaseActions.Buy, "crystal-chip", null, out var error), error);

        var buyView = driver.Session.StoreSnapshot(enemy.PlayerId, itemsMessage: true);
        var hidden = buyView.StorePlayers!.Single(player => player.PlayerId == ada.PlayerId);
        Assert.Null(hidden.CyberCredits);
        Assert.Empty(hidden.Items!);

        var teamView = driver.Session.StoreSnapshot(teammate.PlayerId, itemsMessage: true);
        var seen = teamView.StorePlayers!.Single(player => player.PlayerId == ada.PlayerId);
        Assert.Equal(200, seen.CyberCredits);
        Assert.Equal(["crystal-chip"], seen.Items);

        driver.EnterLiveRound();
        var liveView = driver.Session.StoreSnapshot(enemy.PlayerId, itemsMessage: true);
        var revealed = liveView.StorePlayers!.Single(player => player.PlayerId == ada.PlayerId);
        Assert.Null(revealed.CyberCredits);
        Assert.Equal(["crystal-chip"], revealed.Items);
    }

    [Fact]
    public void GiveMovesAnItemToATeammateDuringTheBuyPhase()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"), (3, "cam"), (4, "dee"));
        var sides = driver.Session.SidesSnapshot().Players;
        var ada = sides.First(player => player.Name == "ada");
        var teammate = sides.First(player => player.Side == ada.Side && player.PlayerId != ada.PlayerId);
        Assert.True(driver.Session.TryPurchase(ada.PlayerId, PurchaseActions.Buy, "crystal-chip", null, out var error), error);
        Assert.True(driver.Session.TryPurchase(ada.PlayerId, PurchaseActions.Give, "crystal-chip", teammate.PlayerId, out error), error);
        Assert.Empty(driver.Session.ItemsOf(ada.PlayerId));
        Assert.Equal(["crystal-chip"], driver.Session.ItemsOf(teammate.PlayerId));
    }

    [Fact]
    public void CashStopsAtTheMaximum()
    {
        Assert.Equal(8000, EconomyMath.ClampCash(9000, PlaytestNumbers.Current.Economy.CashMaximum));
    }

    private static void Kill(SessionDriver driver, int attacker, int victim)
    {
        driver.WalkToward(attacker, 0, 0, 0.8);
        driver.WalkToward(victim, 1.5, 0, 0.8);
        for (var shot = 0; shot < 12 && driver.Body(victim).Alive == true; shot++)
        {
            Assert.True(driver.Session.TryAttack(attacker, driver.Body(victim).X, driver.Body(victim).Y, out var error), error);
            driver.Tick(24);
            Thread.Sleep(1100);
            driver.Tick();
        }

        Assert.Equal(false, driver.Body(victim).Alive);
    }
}
