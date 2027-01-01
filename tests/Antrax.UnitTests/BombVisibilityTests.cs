using Antrax.Client;
using Antrax.Protocol;
using Godot;

namespace Antrax.UnitTests;

public sealed class BombVisibilityTests
{
    [Fact]
    public void ProtectHidesACarriedBombAndSeesItWhenDroppedOrPlanted()
    {
        Assert.False(BombVisibility.SeesBomb(LobbySides.Protect, Bomb(BombStates.Carried)));
        Assert.True(BombVisibility.SeesBomb(LobbySides.Protect, Bomb(BombStates.Floor)));
        Assert.True(BombVisibility.SeesBomb(LobbySides.Protect, Bomb(BombStates.Thrown)));
        Assert.True(BombVisibility.SeesBomb(LobbySides.Protect, Bomb(BombStates.Planted)));
        Assert.False(BombVisibility.SeesBomb(LobbySides.Protect, Bomb(BombStates.None)));
    }

    [Fact]
    public void ConquerStillSeesTheCarriedDroppedAndPlantedBomb()
    {
        Assert.True(BombVisibility.SeesBomb(LobbySides.Conquer, Bomb(BombStates.Carried)));
        Assert.True(BombVisibility.SeesBomb(LobbySides.Conquer, Bomb(BombStates.Floor)));
        Assert.True(BombVisibility.SeesBomb(LobbySides.Conquer, Bomb(BombStates.Thrown)));
        Assert.True(BombVisibility.SeesBomb(LobbySides.Conquer, Bomb(BombStates.Planted)));
    }

    [Fact]
    public void NoSideDrawsTheBombArrow()
    {
        Assert.False(BombVisibility.DrawsBombArrow(LobbySides.Protect));
        Assert.False(BombVisibility.DrawsBombArrow(LobbySides.Conquer));
        Assert.False(BombVisibility.DrawsBombArrow(null));
    }

    [Fact]
    public void ProtectSpectateDoesNotLookAtACarriedBomb()
    {
        var model = new MatchHudModel();
        var arena = new ProtocolMessage
        {
            Type = MessageTypes.Arena,
            Phase = MatchPhases.RoundLive,
            CanFight = true,
            Players =
            [
                new SessionPlayer
                {
                    PlayerId = 1,
                    Name = "ada",
                    Side = LobbySides.Protect,
                    OnMap = true,
                    X = 10,
                    Y = 0,
                    Alive = false,
                    CanPlay = true,
                },
            ],
        };
        var sides = new ProtocolMessage
        {
            Type = MessageTypes.Sides,
            Players = [new SessionPlayer { PlayerId = 1, Name = "ada", Side = LobbySides.Protect, CanPlay = true }],
        };
        var score = new ProtocolMessage { Type = MessageTypes.Score, ConquerScore = 0, ProtectScore = 0 };
        var carried = Bomb(BombStates.Carried, x: 4, y: 8);
        var diedAt = DateTime.UtcNow;
        model.Apply(arena, carried, Phase(), Timer(), sides, score, 1, diedAt);
        model.Apply(arena, carried, Phase(), Timer(), sides, score, 1, diedAt.AddMilliseconds(MatchHudModel.DeathHoldMilliseconds));
        Assert.Equal(Vector3.Zero, model.CameraFocus);

        var dropped = Bomb(BombStates.Floor, x: 4, y: 8);
        model.Apply(arena, dropped, Phase(), Timer(), sides, score, 1, diedAt.AddMilliseconds(MatchHudModel.DeathHoldMilliseconds));
        Assert.Equal(ArenaCamera.WorldFromMap(4, 8), model.CameraFocus);
    }

    [Fact]
    public void LivePickupDropAndPlantKeepServerBombStateWhileProtectVisibilityChanges()
    {
        var driver = new SessionDriver(phaseScale: 20);
        driver.StartMatch((1, "ada"), (2, "beau"));
        driver.EnterLiveRound();
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);

        var floor = driver.Session.BombSnapshot();
        Assert.Equal(BombStates.Floor, floor.BombState);
        Assert.True(BombVisibility.SeesBomb(LobbySides.Protect, floor));
        Assert.True(BombVisibility.SeesBomb(LobbySides.Conquer, floor));

        driver.WalkToward(conquer, BombRules.SpawnX, BombRules.SpawnY, 1.2);
        driver.Tick(2);
        var carried = driver.Session.BombSnapshot();
        Assert.Equal(BombStates.Carried, carried.BombState);
        Assert.Equal(conquer, carried.CarrierId);
        Assert.NotNull(carried.X);
        Assert.NotNull(carried.Y);
        Assert.False(BombVisibility.SeesBomb(LobbySides.Protect, carried));
        Assert.True(BombVisibility.SeesBomb(LobbySides.Conquer, carried));
        Assert.False(BombVisibility.DrawsBombArrow(LobbySides.Protect));

        var body = driver.Body(conquer);
        Assert.True(driver.Session.TryAim(conquer, (body.X ?? 0) + 4, body.Y ?? 0, out var aimError), aimError);
        Assert.True(driver.Session.TryThrowBomb(conquer, out var throwError), throwError);
        driver.Tick(40);
        var dropped = driver.Session.BombSnapshot();
        Assert.True(dropped.BombState is BombStates.Thrown or BombStates.Floor);
        Assert.True(BombVisibility.SeesBomb(LobbySides.Protect, dropped));
        Assert.True(BombVisibility.SeesBomb(LobbySides.Conquer, dropped));

        WaitForFloor(driver);
        dropped = driver.Session.BombSnapshot();
        Assert.Equal(BombStates.Floor, dropped.BombState);
        Assert.True(BombVisibility.SeesBomb(LobbySides.Protect, dropped));

        Thread.Sleep(1100);
        driver.WalkToward(conquer, dropped.X ?? BombRules.SpawnX, dropped.Y ?? BombRules.SpawnY, 1.2);
        driver.Tick(2);
        Assert.Equal(BombStates.Carried, driver.Session.BombSnapshot().BombState);
        Assert.False(BombVisibility.SeesBomb(LobbySides.Protect, driver.Session.BombSnapshot()));

        driver.WalkToward(conquer, BombRules.SiteA.X, BombRules.SiteA.Y, 1.2);
        driver.Stop(conquer);
        Assert.True(driver.Session.TryHoldBomb(conquer, BombActions.Plant, true, out var plantError), plantError);
        driver.WaitPhase((BombRules.PlantMilliseconds / 1000.0) + 0.4);
        var planted = driver.Session.BombSnapshot();
        Assert.Equal(BombStates.Planted, planted.BombState);
        Assert.True(BombVisibility.SeesBomb(LobbySides.Protect, planted));
        Assert.True(BombVisibility.SeesBomb(LobbySides.Conquer, planted));
        Assert.True(driver.Session.TryHoldBomb(conquer, BombActions.Plant, false, out plantError), plantError);
        Assert.Equal(LobbySides.Protect, driver.Body(protect).Side);
    }

    private static void WaitForFloor(SessionDriver driver)
    {
        for (var i = 0; i < 80 && driver.Session.BombSnapshot().BombState == BombStates.Thrown; i++)
        {
            driver.Tick(2);
        }
    }

    private static ProtocolMessage Bomb(string state, double x = -24, double y = 0)
    {
        return new ProtocolMessage
        {
            Type = MessageTypes.Bomb,
            BombState = state,
            X = state == BombStates.None ? null : x,
            Y = state == BombStates.None ? null : y,
            CarrierId = state == BombStates.Carried ? 2 : null,
            SiteId = state == BombStates.Planted ? "A" : null,
        };
    }

    private static ProtocolMessage Phase()
    {
        return new ProtocolMessage { Type = MessageTypes.Phase, Phase = MatchPhases.RoundLive, Round = 1, CanFight = true };
    }

    private static ProtocolMessage Timer()
    {
        return new ProtocolMessage { Type = MessageTypes.Timer, Timer = 40 };
    }
}
