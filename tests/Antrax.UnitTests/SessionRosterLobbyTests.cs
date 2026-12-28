using Antrax.Protocol;
using Antrax.Server;

namespace Antrax.UnitTests;

public sealed class SessionRosterLobbyTests
{
    [Fact]
    public void TwoPlayersJoinWithDistinctIdsAndShareTheSession()
    {
        var session = new GameSession();
        Assert.Equal(JoinAttempt.Joined, session.TryJoin(1, "ada"));
        Assert.Equal(JoinAttempt.Joined, session.TryJoin(2, "beau"));
        var snapshot = session.Snapshot();
        Assert.Equal(2, snapshot.Count);
        Assert.Equal([1, 2], snapshot.Select(player => player.PlayerId));
        Assert.Equal(["ada", "beau"], snapshot.Select(player => player.Name));
    }

    [Fact]
    public void DisconnectRemovesOnlyThatPlayer()
    {
        var session = new GameSession();
        Assert.Equal(JoinAttempt.Joined, session.TryJoin(1, "ada"));
        Assert.Equal(JoinAttempt.Joined, session.TryJoin(2, "beau"));
        Assert.False(session.Remove(1));
        var snapshot = session.Snapshot();
        Assert.Single(snapshot);
        Assert.Equal(2, snapshot[0].PlayerId);
    }

    [Fact]
    public void SixPlayersFillTheRosterAndASeventhIsRefused()
    {
        var session = new GameSession();
        for (var id = 1; id <= ProtocolDefaults.FullRosterSize; id++)
        {
            Assert.Equal(JoinAttempt.Joined, session.TryJoin(id, $"p{id}"));
        }

        Assert.Equal(JoinAttempt.Full, session.TryJoin(7, "p7"));
        Assert.Equal(6, session.Count);
        Assert.DoesNotContain(session.Snapshot(), player => player.Name?.StartsWith("bot", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void DuplicateNameIsRefused()
    {
        var session = new GameSession();
        Assert.Equal(JoinAttempt.Joined, session.TryJoin(1, "ada"));
        Assert.Equal(JoinAttempt.NameTaken, session.TryJoin(2, "ada"));
        Assert.Equal(1, session.Count);
    }

    [Fact]
    public void SidesStayUnassignedUntilAMatchStarts()
    {
        var session = new GameSession();
        Assert.Equal(JoinAttempt.Joined, session.TryJoin(1, "ada"));
        Assert.Equal(JoinAttempt.Joined, session.TryJoin(2, "beau"));
        Assert.All(session.LobbySnapshot().Players, player => Assert.Null(player.Side));
        Assert.True(session.TrySetReady(1, true, out _, out var started));
        Assert.False(started);
        Assert.True(session.TrySetReady(2, true, out _, out started));
        Assert.True(started);
        var sides = session.SidesSnapshot().Players;
        Assert.Contains(sides, player => player.Side == LobbySides.Conquer);
        Assert.Contains(sides, player => player.Side == LobbySides.Protect);
        Assert.Equal(1, sides.Count(player => player.Side == LobbySides.Conquer));
        Assert.Equal(1, sides.Count(player => player.Side == LobbySides.Protect));
    }

    [Fact]
    public void ReadyCanBeClearedUntilTheMatchStarts()
    {
        var session = new GameSession();
        Assert.Equal(JoinAttempt.Joined, session.TryJoin(1, "ada"));
        Assert.Equal(JoinAttempt.Joined, session.TryJoin(2, "beau"));
        Assert.True(session.TrySetReady(1, true, out _, out _));
        Assert.True(session.TrySetReady(1, false, out _, out var started));
        Assert.False(started);
        Assert.False(session.LobbySnapshot().Players.Single(player => player.PlayerId == 1).Ready);
        Assert.Equal(MatchPhases.Lobby, session.PhaseSnapshot().Phase);
    }

    [Fact]
    public void OddReadyCountsStayInTheLobby()
    {
        var session = new GameSession();
        for (var id = 1; id <= 3; id++)
        {
            Assert.Equal(JoinAttempt.Joined, session.TryJoin(id, $"p{id}"));
        }

        for (var id = 1; id <= 3; id++)
        {
            Assert.True(session.TrySetReady(id, true, out _, out var started));
            Assert.False(started);
        }

        Assert.Equal(MatchPhases.Lobby, session.PhaseSnapshot().Phase);
    }

    [Fact]
    public void EvenRostersStartOneTwoAndThreeASide()
    {
        AssertEvenStart(2);
        AssertEvenStart(4);
        AssertEvenStart(6);
    }

    [Fact]
    public void LateJoinFillsTheSmallerSideAndWaitsUntilTheNextRound()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        Assert.Equal(JoinAttempt.Joined, driver.Session.TryJoin(3, "cam"));
        var late = driver.Session.SidesSnapshot().Players.Single(player => player.PlayerId == 3);
        Assert.False(string.IsNullOrEmpty(late.Side));
        Assert.False(late.CanPlay);
        Assert.False(driver.Body(3).OnMap);
        var sides = driver.Session.SidesSnapshot().Players;
        var conquer = sides.Count(player => player.Side == LobbySides.Conquer);
        var protect = sides.Count(player => player.Side == LobbySides.Protect);
        Assert.True(Math.Abs(conquer - protect) <= 1);
    }

    [Fact]
    public void DisconnectAfterStartKeepsTheMatchShortHanded()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        var remainingSide = driver.Session.SidesSnapshot().Players.Single(player => player.PlayerId == 2).Side;
        driver.Session.Remove(1);
        Assert.True(driver.Session.MatchInProgress);
        Assert.Equal(remainingSide, driver.Session.SidesSnapshot().Players.Single(player => player.PlayerId == 2).Side);
        Assert.Equal(1, driver.Session.Count);
    }

    [Fact]
    public void LobbyDisconnectRemovesThatPlayerAndStaysInTheLobby()
    {
        var session = new GameSession();
        Assert.Equal(JoinAttempt.Joined, session.TryJoin(1, "ada"));
        Assert.Equal(JoinAttempt.Joined, session.TryJoin(2, "beau"));
        session.Remove(1);
        Assert.Equal(MatchPhases.Lobby, session.PhaseSnapshot().Phase);
        Assert.Equal(2, session.Snapshot().Single().PlayerId);
    }

    private static void AssertEvenStart(int count)
    {
        var session = new GameSession();
        for (var id = 1; id <= count; id++)
        {
            Assert.Equal(JoinAttempt.Joined, session.TryJoin(id, $"p{id}"));
        }

        var started = false;
        for (var id = 1; id <= count; id++)
        {
            Assert.True(session.TrySetReady(id, true, out _, out started));
        }

        Assert.True(started);
        var sides = session.SidesSnapshot().Players;
        Assert.Equal(count / 2, sides.Count(player => player.Side == LobbySides.Conquer));
        Assert.Equal(count / 2, sides.Count(player => player.Side == LobbySides.Protect));
    }
}
