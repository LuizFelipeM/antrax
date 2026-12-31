using Antrax.Protocol;
using Antrax.Server;

namespace Antrax.UnitTests;

public sealed class PhaseArenaTests
{
    [Fact]
    public void MatchStartLeadsIntoALiveRoundAndProtectWinsOnTimer()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        Assert.False(driver.Session.PhaseSnapshot().CanFight);
        Assert.True(driver.Session.TrySetReady(1, false, out _, out _));
        driver.EnterLiveRound();
        Assert.True(driver.Session.PhaseSnapshot().CanFight);
        Assert.False(driver.Session.TrySetReady(1, true, out var readyError, out _));
        Assert.Equal("cannot change ready during a live round", readyError);

        driver.JumpPhase(ProtocolDefaults.RoundSeconds);
        var ended = driver.Session.PhaseSnapshot();
        Assert.Equal(MatchPhases.RoundEnd, ended.Phase);
        Assert.Equal(LobbySides.Protect, ended.LastRoundWinner);
        Assert.Equal(RoundEndOrder.Timer, ended.LastRoundEndCause);
        Assert.InRange(driver.Session.RemainingSeconds(driver.Clock.PhaseNow()), 1, ProtocolDefaults.RoundEndSeconds);
    }

    [Fact]
    public void SidesSwapAfterTwoRoundsAndTheMatchReturnsToLobbyAtFirstToThree()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        driver.EnterLiveRound();

        for (var round = 1; round <= 2; round++)
        {
            driver.JumpPhase(ProtocolDefaults.RoundSeconds);
            Assert.Equal(MatchPhases.RoundEnd, driver.Session.PhaseSnapshot().Phase);
            driver.JumpPhase(ProtocolDefaults.RoundEndSeconds);
            Assert.Equal(MatchPhases.Intermission, driver.Session.PhaseSnapshot().Phase);
            driver.JumpPhase(ProtocolDefaults.IntermissionSeconds);
            Assert.Equal(MatchPhases.RoundLive, driver.Session.PhaseSnapshot().Phase);
        }

        Assert.True(driver.Session.SidesSnapshot().Swapped);
        for (var round = 3; round <= 5 && driver.Session.PhaseSnapshot().Phase != MatchPhases.MatchEnd; round++)
        {
            if (driver.Session.PhaseSnapshot().Phase == MatchPhases.RoundLive)
            {
                driver.JumpPhase(ProtocolDefaults.RoundSeconds);
            }

            driver.JumpPhase(ProtocolDefaults.RoundEndSeconds);
            if (driver.Session.PhaseSnapshot().Phase == MatchPhases.MatchEnd)
            {
                break;
            }

            Assert.Equal(MatchPhases.Intermission, driver.Session.PhaseSnapshot().Phase);
            driver.JumpPhase(ProtocolDefaults.IntermissionSeconds);
        }

        Assert.Equal(MatchPhases.MatchEnd, driver.Session.PhaseSnapshot().Phase);
        Assert.InRange(driver.Session.RemainingSeconds(driver.Clock.PhaseNow()), 1, ProtocolDefaults.MatchEndSeconds);
        driver.JumpPhase(ProtocolDefaults.MatchEndSeconds);
        driver.Session.Advance(driver.PhaseNow);
        Assert.Equal(MatchPhases.Lobby, driver.Session.PhaseSnapshot().Phase);
        Assert.All(driver.Session.LobbySnapshot().Players, player => Assert.Null(player.Side));
        Assert.Equal(0, driver.Session.ScoreSnapshot().ConquerScore);
        Assert.Equal(0, driver.Session.ScoreSnapshot().ProtectScore);
    }

    [Fact]
    public void PlayersSpawnOnTheCurrentRoleAndMoveWithScreenRelativeWasd()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);
        Assert.Equal(ArenaMap.ConquerSpawnX, driver.Body(conquer).X);
        Assert.Equal(ArenaMap.ProtectSpawnX, driver.Body(protect).X);

        var start = driver.Body(conquer);
        Assert.True(driver.Session.TryMove(conquer, true, false, false, false, out var error), error);
        driver.Tick(4);
        var moved = driver.Body(conquer);
        Assert.True(moved.X < start.X);
        Assert.True(moved.Y < start.Y);
    }

    [Fact]
    public void WallsAndCoverStopMovement()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        driver.WalkToward(conquer, -28.5, driver.Body(conquer).Y ?? 0, 0.8);
        var beforeWall = driver.Body(conquer);
        Assert.True(driver.Session.TryMove(conquer, true, true, false, false, out var error), error);
        for (var i = 0; i < 40; i++)
        {
            driver.Tick();
            var body = driver.Body(conquer);
            Assert.False(ArenaMap.IsBodyBlocked(body.X ?? 0, body.Y ?? 0));
            Assert.True((body.X ?? 0) >= -29.1 - 1e-9);
        }

        var atWall = driver.Body(conquer);
        Assert.True((atWall.X ?? 0) >= -29.1 - 1e-9);
        Assert.True((atWall.X ?? 0) <= -28.575);

        driver.WalkToward(conquer, -12, 6.3, 0.8);
        Assert.True(driver.Session.TryMove(conquer, false, false, true, false, out error), error);
        for (var i = 0; i < 40; i++)
        {
            driver.Tick();
            var body = driver.Body(conquer);
            Assert.False(ArenaMap.IsBodyBlocked(body.X ?? 0, body.Y ?? 0));
        }

        var atCover = driver.Body(conquer);
        var cover = ArenaMap.CoverCenters[0];
        var nearestX = Math.Clamp(atCover.X ?? 0, cover.X - ArenaMap.CoverHalfLengthMeters, cover.X + ArenaMap.CoverHalfLengthMeters);
        var nearestY = Math.Clamp(atCover.Y ?? 0, cover.Y - ArenaMap.CoverHalfThicknessMeters, cover.Y + ArenaMap.CoverHalfThicknessMeters);
        var coverDx = (atCover.X ?? 0) - nearestX;
        var coverDy = (atCover.Y ?? 0) - nearestY;
        Assert.True((coverDx * coverDx) + (coverDy * coverDy) >= (ArenaMap.CollisionRadiusMeters * ArenaMap.CollisionRadiusMeters) - 1e-9);

        Assert.True((beforeWall.X ?? 0) < -27);
    }

    [Fact]
    public void LateJoinStaysOffTheMapUntilTheNextRound()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        driver.EnterLiveRound();
        Assert.Equal(JoinAttempt.Joined, driver.Session.TryJoin(3, "cam"));
        Assert.False(driver.Body(3).OnMap);
        Assert.False(driver.Session.TryMove(3, true, false, false, false, out var error));
        Assert.Equal("cannot play until the next round", error);

        driver.JumpPhase(ProtocolDefaults.RoundSeconds);
        driver.WaitUntilPhase(MatchPhases.RoundLive, TimeSpan.FromSeconds(5));
        Assert.True(driver.Body(3).OnMap);
        Assert.True(driver.Session.SidesSnapshot().Players.Single(player => player.PlayerId == 3).CanPlay);
    }

    [Fact]
    public void SpawnsFollowTheNewRoleAfterTheSwap()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        driver.EnterLiveRound();
        driver.JumpPhase(ProtocolDefaults.RoundSeconds);
        driver.JumpPhase(ProtocolDefaults.RoundEndSeconds);
        driver.JumpPhase(ProtocolDefaults.IntermissionSeconds);
        driver.JumpPhase(ProtocolDefaults.RoundSeconds);
        driver.JumpPhase(ProtocolDefaults.RoundEndSeconds);
        driver.JumpPhase(ProtocolDefaults.IntermissionSeconds);

        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);
        Assert.Equal(ArenaMap.ConquerSpawnX, driver.Body(conquer).X);
        Assert.Equal(ArenaMap.ProtectSpawnX, driver.Body(protect).X);
    }
}
