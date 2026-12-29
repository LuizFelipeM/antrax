using Antrax.Protocol;
using Antrax.Server;

namespace Antrax.UnitTests;

public sealed class ReconnectTests
{
    [Fact]
    public void JoinIssuesAReconnectToken()
    {
        var session = new GameSession();
        Assert.Equal(JoinAttempt.Joined, session.TryJoin(1, "ada"));
        var token = session.TokenOf(1);
        Assert.False(string.IsNullOrWhiteSpace(token));
        Assert.Equal(64, token!.Length);
        Assert.Equal(180, ProtocolDefaults.IdleTimeoutSeconds);
        Assert.Equal(400, ProtocolDefaults.StartingCash);
    }

    [Fact]
    public void LobbyDisconnectRemovesThePlayerAndDoesNotHoldTheToken()
    {
        var session = new GameSession();
        Assert.Equal(JoinAttempt.Joined, session.TryJoin(1, "ada"));
        Assert.Equal(JoinAttempt.Joined, session.TryJoin(2, "beau"));
        var token = session.TokenOf(1);
        session.Remove(1);
        Assert.False(session.IsReserved(1));
        Assert.Equal(2, session.Snapshot().Single().PlayerId);
        Assert.False(session.TryReconnect(token, out _, out _));
        Assert.Equal(JoinAttempt.Joined, session.TryJoin(3, "ada"));
        Assert.NotEqual(1, session.Snapshot().Single(player => player.Name == "ada").PlayerId);
    }

    [Fact]
    public void MatchDisconnectHoldsThePlayerIdAndName()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        var token = driver.Session.TokenOf(1);
        driver.Session.Remove(1);
        Assert.True(driver.Session.MatchInProgress);
        Assert.True(driver.Session.IsReserved(1));
        Assert.Equal(1, driver.Session.Count);
        Assert.Equal(JoinAttempt.NameTaken, driver.Session.TryJoin(3, "ada"));
        Assert.True(driver.Session.TryReconnect(token, out var playerId, out var attempt));
        Assert.Equal(JoinAttempt.Joined, attempt);
        Assert.Equal(1, playerId);
        Assert.False(driver.Session.IsReserved(1));
        Assert.Equal(2, driver.Session.Count);
    }

    [Fact]
    public void DisplayNameAloneDoesNotReconnect()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        driver.Session.Remove(1);
        Assert.Equal(JoinAttempt.NameTaken, driver.Session.TryJoin(3, "ada"));
        Assert.Equal(JoinAttempt.Joined, driver.Session.TryJoin(3, "cam"));
        Assert.Equal(3, driver.Session.Snapshot().Single(player => player.Name == "cam").PlayerId);
        Assert.True(driver.Session.IsReserved(1));
    }

    [Fact]
    public void ReconnectResumesFromTheNextRoundWithHeldCashOnly()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"), (3, "cam"), (4, "dee"));
        Assert.Equal(ProtocolDefaults.StartingCash, driver.Session.CashOf(1));
        Assert.True(driver.Session.TryPurchase(1, PurchaseActions.Buy, "crystal-chip", null, out var error), error);
        Assert.Equal(200, driver.Session.CashOf(1));
        driver.EnterLiveRound();
        var token = driver.Session.TokenOf(1);
        driver.Session.Remove(1);
        Assert.Equal(MatchPhases.RoundLive, driver.Session.PhaseSnapshot().Phase);
        Assert.Equal(200, driver.Session.CashOf(1));
        Assert.Empty(driver.Session.ItemsOf(1));
        Assert.True(driver.Session.TryReconnect(token, out var playerId, out _));
        Assert.Equal(1, playerId);
        Assert.Equal(200, driver.Session.CashOf(1));
        Assert.Empty(driver.Session.ItemsOf(1));
        var waiting = driver.Session.SidesSnapshot().Players.Single(player => player.PlayerId == 1);
        Assert.False(waiting.CanPlay);
        Assert.False(driver.Body(1).OnMap);
        driver.JumpPhase(ProtocolDefaults.RoundSeconds);
        driver.JumpPhase(ProtocolDefaults.RoundEndSeconds);
        driver.JumpPhase(ProtocolDefaults.IntermissionSeconds);
        Assert.Equal(MatchPhases.RoundLive, driver.Session.PhaseSnapshot().Phase);
        var playing = driver.Session.SidesSnapshot().Players.Single(player => player.PlayerId == 1);
        Assert.True(playing.CanPlay);
        Assert.True(driver.Body(1).OnMap);
        Assert.True(driver.Session.CashOf(1) is 200 + 1800 or 200 + 1400);
        Assert.Empty(driver.Session.ItemsOf(1));
    }

    [Fact]
    public void LateJoinCannotTakeAReservedSlot()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"), (3, "cam"), (4, "dee"), (5, "eve"), (6, "fay"));
        driver.Session.Remove(1);
        Assert.Equal(JoinAttempt.Full, driver.Session.TryJoin(7, "gus"));
        Assert.True(driver.Session.IsReserved(1));
        Assert.DoesNotContain(driver.Session.Snapshot(), player => player.PlayerId == 7);
    }

    [Fact]
    public void LateJoinerStartsWithFourHundred()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        Assert.Equal(JoinAttempt.Joined, driver.Session.TryJoin(3, "cam"));
        Assert.Equal(ProtocolDefaults.StartingCash, driver.Session.CashOf(3));
    }

    [Fact]
    public void LiveRoundDisconnectIsADeathAndDropsTheBomb()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"), (3, "cam"), (4, "dee"));
        var conquer = driver.Session.SidesSnapshot().Players.First(player => player.Side == LobbySides.Conquer).PlayerId;
        driver.EnterLiveRound();
        driver.WalkToward(conquer, BombRules.SpawnX, BombRules.SpawnY, 1.2);
        driver.Tick(2);
        Assert.Equal(BombStates.Carried, driver.Session.BombSnapshot().BombState);
        Assert.Equal(conquer, driver.Session.BombSnapshot().CarrierId);
        driver.Session.Remove(conquer);
        driver.Tick();
        Assert.Equal(BombStates.Floor, driver.Session.BombSnapshot().BombState);
        Assert.True(driver.Session.IsReserved(conquer));
        Assert.Equal(MatchPhases.RoundLive, driver.Session.PhaseSnapshot().Phase);
    }

    [Fact]
    public void UnreturnedHeldCashIsDiscardedWhenTheMatchEnds()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        driver.EnterLiveRound();
        driver.Session.Remove(1);
        Assert.True(driver.Session.IsReserved(1));
        Assert.Equal(400 + 1400 + 100, driver.Session.CashOf(1));

        for (var round = 1; round <= 5 && driver.Session.PhaseSnapshot().Phase != MatchPhases.MatchEnd; round++)
        {
            if (driver.Session.PhaseSnapshot().Phase == MatchPhases.RoundLive)
            {
                driver.JumpPhase(ProtocolDefaults.RoundSeconds);
            }

            if (driver.Session.PhaseSnapshot().Phase == MatchPhases.RoundEnd)
            {
                driver.JumpPhase(ProtocolDefaults.RoundEndSeconds);
            }

            if (driver.Session.PhaseSnapshot().Phase == MatchPhases.Intermission)
            {
                driver.JumpPhase(ProtocolDefaults.IntermissionSeconds);
            }
        }

        Assert.Equal(MatchPhases.MatchEnd, driver.Session.PhaseSnapshot().Phase);
        driver.JumpPhase(ProtocolDefaults.MatchEndSeconds);
        driver.Session.Advance(driver.PhaseNow);
        Assert.Equal(MatchPhases.Lobby, driver.Session.PhaseSnapshot().Phase);
        Assert.False(driver.Session.IsReserved(1));
        Assert.Equal(0, driver.Session.CashOf(1));
        Assert.DoesNotContain(driver.Session.Snapshot(), player => player.PlayerId == 1);
    }
}
