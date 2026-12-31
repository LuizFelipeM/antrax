using Antrax.Protocol;
using Antrax.Server;

namespace Antrax.UnitTests;

public sealed class CombatBombMatchTests
{
    [Fact]
    public void CharacterPicksRejectDuplicatesAndFallbackAssignsAFreeCharacter()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"), (3, "cam"), (4, "dee"));
        var conquer = driver.Session.SidesSnapshot().Players.Where(player => player.Side == LobbySides.Conquer).Select(player => player.PlayerId).ToArray();
        Assert.True(driver.Session.TryPickCharacter(conquer[0], "brakk", out var error), error);
        Assert.False(driver.Session.TryPickCharacter(conquer[1], "brakk", out error));
        Assert.Equal("character already taken", error);
        driver.EnterLiveRound();
        Assert.Equal("brakk", driver.Body(conquer[0]).Character);
        Assert.False(string.IsNullOrEmpty(driver.Body(conquer[1]).Character));
        Assert.NotEqual("brakk", driver.Body(conquer[1]).Character);
    }

    [Fact]
    public void AttackOutsideALiveRoundIsRefusedAndFriendlyFireIsOff()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"), (3, "cam"), (4, "dee"));
        Assert.False(driver.Session.TryAttack(1, 0, 0, out var phaseError));
        Assert.Equal("cannot fight in this phase", phaseError);

        driver.EnterLiveRound();
        var conquer = driver.Session.SidesSnapshot().Players.Where(player => player.Side == LobbySides.Conquer).Select(player => player.PlayerId).ToArray();
        var teammate = driver.Body(conquer[1]);
        var health = teammate.Health;
        Assert.True(driver.Session.TryAim(conquer[0], teammate.X ?? 0, teammate.Y ?? 0, out var aimError), aimError);
        Assert.True(driver.Session.TryAttack(conquer[0], teammate.X, teammate.Y, out var attackError), attackError);
        driver.Tick(3);
        Assert.Equal(health, driver.Body(conquer[1]).Health);
    }

    [Fact]
    public void VexaHitsAnEnemyAndCoverBlocksTheShot()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);
        Assert.True(driver.Session.TryPickCharacter(conquer, "vexa", out var pickError), pickError);
        Assert.True(driver.Session.TryPickCharacter(protect, "oryn", out pickError), pickError);
        driver.EnterLiveRound();

        driver.WalkToward(conquer, driver.Body(conquer).X ?? 0, 0, 0.4);
        driver.WalkToward(conquer, -8.0, 0, 0.4);
        driver.WalkToward(conquer, -8.0, 9, 0.4);
        driver.WalkToward(protect, driver.Body(protect).X ?? 0, 0, 0.4);
        driver.WalkToward(protect, -16.5, 0, 0.4);
        driver.WalkToward(protect, -16.5, 9, 0.4);
        var blocked = driver.Body(protect).Health;
        Assert.True(driver.Session.TryAttack(conquer, driver.Body(protect).X, driver.Body(protect).Y, out var attackError), attackError);
        driver.Tick(30);
        Assert.Equal(blocked, driver.Body(protect).Health);

        driver.WalkToward(conquer, 0, 0, 0.8);
        driver.WalkToward(protect, 2.25, 0, 0.8);
        Thread.Sleep(600);
        var before = driver.Body(protect).Health ?? 0;
        Assert.True(driver.Session.TryAttack(conquer, driver.Body(protect).X, driver.Body(protect).Y, out attackError), attackError);
        driver.Tick(40);
        Assert.True((driver.Body(protect).Health ?? 0) < before);
    }

    [Fact]
    public void WalkingShotLaunchesFromTheResolveTickPose()
    {
        var driver = StartVexaDuel();
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        driver.WalkToward(conquer, 0, 0, 0.4);
        driver.Stop(conquer);
        driver.Tick();

        Assert.True(driver.Session.TryMove(conquer, false, false, false, true, out var moveError), moveError);
        var accepted = driver.Body(conquer);
        var (shotX, shotY) = ArenaMap.ScreenRelativeMove(false, false, false, true);
        Assert.True(driver.Session.TryAttack(conquer, (accepted.X ?? 0) + (shotX * 8), (accepted.Y ?? 0) + (shotY * 8), out var attackError), attackError);
        driver.Tick();

        var launched = driver.Body(conquer);
        var bolt = Assert.Single(driver.Session.ArenaSnapshot().Projectiles);
        Assert.Equal(launched.X ?? 0, bolt.X, 3);
        Assert.Equal(launched.Y ?? 0, bolt.Y, 3);
        Assert.True(Distance(accepted, launched) > 0.05);
        Assert.True(Distance(accepted.X ?? 0, accepted.Y ?? 0, bolt.X, bolt.Y) > 0.05);
    }

    [Fact]
    public void RangeStaysMeasuredFromTheLaunchPointWhileTheShooterWalks()
    {
        var driver = StartVexaDuel();
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        driver.WalkToward(conquer, 0, 0, 0.4);
        driver.Stop(conquer);
        driver.Tick();

        var standing = driver.Body(conquer);
        var (shotX, shotY) = ArenaMap.ScreenRelativeMove(false, false, false, true);
        Assert.True(driver.Session.TryAttack(conquer, (standing.X ?? 0) + (shotX * 8), (standing.Y ?? 0) + (shotY * 8), out var attackError), attackError);
        driver.Tick();

        var spawn = Assert.Single(driver.Session.ArenaSnapshot().Projectiles);
        var launchX = spawn.X;
        var launchY = spawn.Y;
        Assert.Equal(driver.Body(conquer).X ?? 0, launchX, 3);
        Assert.Equal(driver.Body(conquer).Y ?? 0, launchY, 3);

        Assert.True(driver.Session.TryMove(conquer, false, false, false, true, out var moveError), moveError);
        ProjectileState? last = spawn;
        var previousFromLaunch = 0.0;
        for (var step = 0; step < 12; step++)
        {
            driver.Tick();
            var bolts = driver.Session.ArenaSnapshot().Projectiles;
            if (bolts.Count == 0)
            {
                break;
            }

            last = Assert.Single(bolts);
            var fromLaunch = Distance(launchX, launchY, last.X, last.Y);
            Assert.True(fromLaunch <= Characters.Vexa.RangeMeters + 1e-6);
            // The finishing snapshot holds the last pose once, so travel may stay put there.
            Assert.True(fromLaunch + 1e-9 >= previousFromLaunch);
            previousFromLaunch = fromLaunch;
        }

        Assert.NotNull(last);
        Assert.True(previousFromLaunch > 6);
        var shooter = driver.Body(conquer);
        Assert.True(Distance(shooter.X ?? 0, shooter.Y ?? 0, launchX, launchY) > 0.6);
        Assert.True(Distance(shooter.X ?? 0, shooter.Y ?? 0, last!.X, last.Y) < previousFromLaunch);
    }

    [Fact]
    public void VexaShotPublishesTheMaxRangePoseThenRemovesIt()
    {
        var driver = StartVexaDuel();
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var launch = driver.Body(conquer);
        var poses = CollectShotPoses(driver, conquer, (launch.X ?? 0) + 20, launch.Y ?? 0);

        Assert.True(poses.Count >= 2);
        var end = poses[^1];
        Assert.Equal(Characters.Vexa.RangeMeters, Distance(launch.X ?? 0, launch.Y ?? 0, end.X, end.Y), 6);
        Assert.Contains(poses, pose => Distance(launch.X ?? 0, launch.Y ?? 0, pose.X, pose.Y) < Characters.Vexa.RangeMeters - 1e-6);
        Assert.Empty(driver.Session.ArenaSnapshot().Projectiles);
    }

    [Fact]
    public void VexaShotPublishesTheEnemyImpactPoseThenRemovesIt()
    {
        var driver = StartVexaDuel();
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);
        driver.WalkToward(conquer, 0, 0, 0.8);
        driver.WalkToward(protect, 2.25, 0, 0.8);
        var before = driver.Body(protect).Health ?? 0;
        var target = driver.Body(protect);
        var poses = CollectShotPoses(driver, conquer, target.X ?? 0, target.Y ?? 0);

        Assert.NotEmpty(poses);
        var end = poses[^1];
        var reach = Characters.Vexa.ProjectileRadiusMeters + Characters.HitboxRadiusMeters;
        Assert.Equal(reach, Distance(end.X, end.Y, target.X ?? 0, target.Y ?? 0), 5);
        Assert.True((driver.Body(protect).Health ?? 0) < before);
        driver.Tick(1, 0.02);
        Assert.True((driver.Body(protect).Health ?? 0) <= before - Characters.Vexa.Damage);
        Assert.True((driver.Body(protect).Health ?? 0) >= before - Characters.Vexa.Damage - PlaytestNumbers.Current.Passives.IgniteDamage);
        Assert.Empty(driver.Session.ArenaSnapshot().Projectiles);
    }

    [Fact]
    public void VexaShotPublishesTheCoverImpactPoseThenRemovesIt()
    {
        var driver = StartVexaDuel();
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);
        driver.WalkToward(conquer, driver.Body(conquer).X ?? 0, 0, 0.4);
        driver.WalkToward(conquer, -16.5, 0, 0.4);
        driver.WalkToward(conquer, -16.5, 7.2, 0.4);
        driver.WalkToward(conquer, -12, 7.2, 0.4);
        driver.WalkToward(protect, driver.Body(protect).X ?? 0, 0, 0.4);
        driver.WalkToward(protect, -16.5, 0, 0.4);
        driver.WalkToward(protect, -16.5, 10.8, 0.4);
        driver.WalkToward(protect, -12, 10.8, 0.4);
        var blocked = driver.Body(protect).Health;
        var poses = CollectShotPoses(driver, conquer, driver.Body(protect).X ?? 0, driver.Body(protect).Y ?? 0);

        Assert.NotEmpty(poses);
        var end = poses[^1];
        var coverFace = 9 - ArenaMap.CoverHalfThicknessMeters - Characters.Vexa.ProjectileRadiusMeters;
        Assert.Equal(coverFace, end.Y, 4);
        Assert.InRange(end.X, -12.45, -11.55);
        Assert.Equal(blocked, driver.Body(protect).Health);
        Assert.Empty(driver.Session.ArenaSnapshot().Projectiles);
    }

    [Fact]
    public void EliminationEndsTheRoundAndTheNextRoundResetsHealth()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);
        Assert.True(driver.Session.TryPickCharacter(conquer, "oryn", out var error), error);
        Assert.True(driver.Session.TryPickCharacter(protect, "oryn", out error), error);
        driver.EnterLiveRound();
        driver.WalkToward(conquer, 0, 0, 0.8);
        driver.WalkToward(protect, 1.8, 0, 0.8);

        for (var shot = 0; shot < 24 && driver.Session.PhaseSnapshot().Phase == MatchPhases.RoundLive; shot++)
        {
            driver.Session.TryAttack(conquer, driver.Body(protect).X, driver.Body(protect).Y, out _);
            driver.Tick(24);
            Thread.Sleep(300);
            driver.Tick();
        }

        Assert.Equal(MatchPhases.RoundEnd, driver.Session.PhaseSnapshot().Phase);
        Assert.Equal(LobbySides.Conquer, driver.Session.PhaseSnapshot().LastRoundWinner);
        Assert.Equal(RoundEndOrder.Elimination, driver.Session.PhaseSnapshot().LastRoundEndCause);

        driver.WaitUntilPhase(MatchPhases.RoundLive, TimeSpan.FromSeconds(5));
        Assert.Equal(Characters.Oryn.Health, driver.Body(protect).Health);
        Assert.True(driver.Body(protect).Alive);
    }

    [Fact]
    public void BombSpawnsOnTheFloorAndAConquerPlayerPicksItUp()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        driver.EnterLiveRound();
        var bomb = driver.Session.BombSnapshot();
        Assert.Equal(BombStates.Floor, bomb.BombState);
        Assert.Equal(BombRules.SpawnX, bomb.X);
        Assert.Equal(BombRules.SpawnY, bomb.Y);

        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);
        driver.WalkToward(protect, BombRules.SpawnX, BombRules.SpawnY, 1.2);
        driver.Tick(2);
        Assert.Equal(BombStates.Floor, driver.Session.BombSnapshot().BombState);

        driver.WalkToward(conquer, BombRules.SpawnX, BombRules.SpawnY, 1.2);
        driver.Tick(2);
        bomb = driver.Session.BombSnapshot();
        Assert.Equal(BombStates.Carried, bomb.BombState);
        Assert.Equal(conquer, bomb.CarrierId);
    }

    [Fact]
    public void PlantInterruptResetsAndAFinishedPlantCanBeSecured()
    {
        var driver = new SessionDriver(phaseScale: 20);
        driver.StartMatch((1, "ada"), (2, "beau"));
        driver.EnterLiveRound();
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        driver.WalkToward(conquer, BombRules.SpawnX, BombRules.SpawnY, 1.2);
        driver.Tick(2);
        driver.WalkToward(conquer, 0, 0, 1.2);
        driver.WalkToward(conquer, 0, BombRules.SiteA.Y, 1.2);
        driver.WalkToward(conquer, BombRules.SiteA.X, BombRules.SiteA.Y, 1.2);
        driver.Stop(conquer);
        Assert.True(driver.Session.TryHoldBomb(conquer, BombActions.Plant, true, out var error), error);
        driver.WaitPhase(0.4);
        Assert.True(driver.Session.TryMove(conquer, true, false, false, false, out error), error);
        driver.Tick();
        driver.Stop(conquer);
        Assert.Equal(BombActions.None, driver.Session.BombSnapshot().BombAction);
        Assert.True(driver.Session.TryHoldBomb(conquer, BombActions.Plant, false, out error), error);

        Assert.True(driver.Session.TryHoldBomb(conquer, BombActions.Plant, true, out error), error);
        driver.WaitPhase((BombRules.PlantMilliseconds / 1000.0) + 0.4);
        Assert.Equal(BombStates.Planted, driver.Session.BombSnapshot().BombState);

        driver.WaitPhase((BombRules.SecureMilliseconds / 1000.0) + 0.4);
        Assert.Equal(MatchPhases.RoundEnd, driver.Session.PhaseSnapshot().Phase);
        Assert.Equal(LobbySides.Conquer, driver.Session.PhaseSnapshot().LastRoundWinner);
        Assert.Equal(RoundEndOrder.Objective, driver.Session.PhaseSnapshot().LastRoundEndCause);
    }

    [Fact]
    public void ProtectDefuseWinsTheRound()
    {
        var driver = new SessionDriver(phaseScale: 20);
        driver.StartMatch((1, "ada"), (2, "beau"));
        driver.EnterLiveRound();
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);
        driver.WalkToward(conquer, BombRules.SpawnX, BombRules.SpawnY, 1.2);
        driver.Tick(2);
        driver.WalkToward(conquer, 0, 0, 1.2);
        driver.WalkToward(conquer, 0, BombRules.SiteB.Y, 1.2);
        driver.WalkToward(conquer, BombRules.SiteB.X, BombRules.SiteB.Y, 1.2);
        driver.Stop(conquer);
        Assert.True(driver.Session.TryHoldBomb(conquer, BombActions.Plant, true, out var error), error);
        driver.WaitPhase((BombRules.PlantMilliseconds / 1000.0) + 0.4);
        Assert.Equal(BombStates.Planted, driver.Session.BombSnapshot().BombState);

        driver.WalkToward(protect, 0, 0, 1.2);
        driver.WalkToward(protect, 0, BombRules.SiteB.Y, 1.2);
        driver.WalkToward(protect, BombRules.SiteB.X, BombRules.SiteB.Y, 1.2);
        driver.Stop(protect);
        Assert.True(driver.Session.TryHoldBomb(protect, BombActions.Defuse, true, out error), error);
        driver.WaitPhase((BombRules.DefuseMilliseconds / 1000.0) + 0.2);
        Assert.Equal(MatchPhases.RoundEnd, driver.Session.PhaseSnapshot().Phase);
        Assert.Equal(LobbySides.Protect, driver.Session.PhaseSnapshot().LastRoundWinner);
        Assert.Equal(RoundEndOrder.Objective, driver.Session.PhaseSnapshot().LastRoundEndCause);
    }

    [Fact]
    public void CarrierDeathDropsTheBomb()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"), (3, "cam"), (4, "dee"));
        var conquer = driver.Session.SidesSnapshot().Players.First(player => player.Side == LobbySides.Conquer).PlayerId;
        var protect = driver.Session.SidesSnapshot().Players.First(player => player.Side == LobbySides.Protect).PlayerId;
        Assert.True(driver.Session.TryPickCharacter(conquer, "oryn", out var error), error);
        Assert.True(driver.Session.TryPickCharacter(protect, "oryn", out error), error);
        driver.EnterLiveRound();
        driver.WalkToward(conquer, BombRules.SpawnX, BombRules.SpawnY, 1.2);
        driver.Tick(2);
        Assert.Equal(conquer, driver.Session.BombSnapshot().CarrierId);

        driver.WalkToward(protect, driver.Body(conquer).X ?? 0, (driver.Body(conquer).Y ?? 0) + 1.2, 0.8);
        for (var shot = 0; shot < 24 && driver.Body(conquer).Alive == true; shot++)
        {
            driver.Session.TryAttack(protect, driver.Body(conquer).X, driver.Body(conquer).Y, out _);
            driver.Tick(24);
            Thread.Sleep(300);
            driver.Tick();
        }

        Assert.False(driver.Body(conquer).Alive);
        Assert.Equal(BombStates.Floor, driver.Session.BombSnapshot().BombState);
        Assert.Null(driver.Session.BombSnapshot().CarrierId);
    }

    [Fact]
    public void ProtectEliminationAfterAPlantDoesNotEndTheRound()
    {
        // Combat cooldowns run in real time, so the phase clock stays at 1x and the 40 s secure cannot finish during the kill.
        var driver = new SessionDriver(phaseScale: 1);
        driver.StartMatch((1, "ada"), (2, "beau"));
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);
        Assert.True(driver.Session.TryPickCharacter(conquer, "oryn", out var error), error);
        Assert.True(driver.Session.TryPickCharacter(protect, "oryn", out error), error);
        driver.WaitUntilPhase(MatchPhases.RoundLive, TimeSpan.FromSeconds(40));
        PlantAtSiteA(driver, conquer);

        driver.WalkToward(protect, 0, 0, 1.2);
        driver.WalkToward(protect, 0, BombRules.SiteA.Y, 1.2);
        driver.WalkToward(protect, BombRules.SiteA.X + 1.2, BombRules.SiteA.Y, 0.8);
        Kill(driver, conquer, protect);

        Assert.False(driver.Body(protect).Alive);
        Assert.Equal(MatchPhases.RoundLive, driver.Session.PhaseSnapshot().Phase);
        Assert.Equal(BombStates.Planted, driver.Session.BombSnapshot().BombState);

        driver.WaitUntilPhase(MatchPhases.RoundEnd, TimeSpan.FromSeconds(45));
        Assert.Equal(LobbySides.Conquer, driver.Session.PhaseSnapshot().LastRoundWinner);
        Assert.Equal(RoundEndOrder.Objective, driver.Session.PhaseSnapshot().LastRoundEndCause);
    }

    [Fact]
    public void ProtectCanStillDefuseAfterATeammateDiesFollowingAPlant()
    {
        var driver = new SessionDriver(phaseScale: 1);
        driver.StartMatch((1, "ada"), (2, "beau"), (3, "cam"), (4, "dee"));
        var conquer = driver.Session.SidesSnapshot().Players.Where(player => player.Side == LobbySides.Conquer).Select(player => player.PlayerId).ToArray();
        var protect = driver.Session.SidesSnapshot().Players.Where(player => player.Side == LobbySides.Protect).Select(player => player.PlayerId).ToArray();
        Assert.True(driver.Session.TryPickCharacter(conquer[0], "oryn", out var error), error);
        Assert.True(driver.Session.TryPickCharacter(protect[0], "oryn", out error), error);
        driver.WaitUntilPhase(MatchPhases.RoundLive, TimeSpan.FromSeconds(40));
        PlantAtSiteA(driver, conquer[0]);

        driver.WalkToward(protect[0], 0, 0, 1.2);
        driver.WalkToward(protect[0], 0, BombRules.SiteA.Y, 1.2);
        driver.WalkToward(protect[0], BombRules.SiteA.X + 1.2, BombRules.SiteA.Y, 0.8);
        Kill(driver, conquer[0], protect[0]);
        Assert.False(driver.Body(protect[0]).Alive);
        Assert.True(driver.Body(protect[1]).Alive);
        Assert.Equal(MatchPhases.RoundLive, driver.Session.PhaseSnapshot().Phase);

        driver.WalkToward(protect[1], 0, 0, 1.2);
        driver.WalkToward(protect[1], 0, BombRules.SiteA.Y, 1.2);
        driver.WalkToward(protect[1], BombRules.SiteA.X, BombRules.SiteA.Y, 1.2);
        driver.Stop(protect[1]);
        Assert.True(driver.Session.TryHoldBomb(protect[1], BombActions.Defuse, true, out error), error);
        driver.WaitPhase((BombRules.DefuseMilliseconds / 1000.0) + 0.2);
        Assert.Equal(MatchPhases.RoundEnd, driver.Session.PhaseSnapshot().Phase);
        Assert.Equal(LobbySides.Protect, driver.Session.PhaseSnapshot().LastRoundWinner);
        Assert.Equal(RoundEndOrder.Objective, driver.Session.PhaseSnapshot().LastRoundEndCause);
    }

    [Fact]
    public void ProtectDisconnectAfterAPlantDoesNotEndTheRound()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);
        driver.EnterLiveRound();
        PlantAtSiteA(driver, conquer);

        Assert.False(driver.Session.Remove(protect));
        driver.Tick();
        Assert.Equal(MatchPhases.RoundLive, driver.Session.PhaseSnapshot().Phase);
        Assert.Equal(BombStates.Planted, driver.Session.BombSnapshot().BombState);

        driver.WaitUntilPhase(MatchPhases.RoundEnd, TimeSpan.FromSeconds(5));
        Assert.Equal(LobbySides.Conquer, driver.Session.PhaseSnapshot().LastRoundWinner);
        Assert.Equal(RoundEndOrder.Objective, driver.Session.PhaseSnapshot().LastRoundEndCause);
    }

    [Fact]
    public void ConquerEliminationAfterAPlantStillEndsTheRound()
    {
        var driver = new SessionDriver(phaseScale: 1);
        driver.StartMatch((1, "ada"), (2, "beau"));
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);
        Assert.True(driver.Session.TryPickCharacter(conquer, "oryn", out var error), error);
        Assert.True(driver.Session.TryPickCharacter(protect, "oryn", out error), error);
        driver.WaitUntilPhase(MatchPhases.RoundLive, TimeSpan.FromSeconds(40));
        PlantAtSiteA(driver, conquer);

        driver.WalkToward(protect, 0, 0, 1.2);
        driver.WalkToward(protect, 0, BombRules.SiteA.Y, 1.2);
        driver.WalkToward(protect, BombRules.SiteA.X + 1.2, BombRules.SiteA.Y, 0.8);
        Kill(driver, protect, conquer);

        Assert.False(driver.Body(conquer).Alive);
        Assert.Equal(MatchPhases.RoundEnd, driver.Session.PhaseSnapshot().Phase);
        Assert.Equal(LobbySides.Protect, driver.Session.PhaseSnapshot().LastRoundWinner);
        Assert.Equal(RoundEndOrder.Elimination, driver.Session.PhaseSnapshot().LastRoundEndCause);
    }

    private static SessionDriver StartVexaDuel()
    {
        var driver = new SessionDriver();
        driver.StartMatch((1, "ada"), (2, "beau"));
        var conquer = driver.IdOnSide(LobbySides.Conquer);
        var protect = driver.IdOnSide(LobbySides.Protect);
        Assert.True(driver.Session.TryPickCharacter(conquer, "vexa", out var pickError), pickError);
        Assert.True(driver.Session.TryPickCharacter(protect, "oryn", out pickError), pickError);
        driver.EnterLiveRound();
        return driver;
    }

    private static double Distance(SessionPlayer from, SessionPlayer to)
    {
        return Distance(from.X ?? 0, from.Y ?? 0, to.X ?? 0, to.Y ?? 0);
    }

    private static double Distance(double fromX, double fromY, double toX, double toY)
    {
        var dx = toX - fromX;
        var dy = toY - fromY;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    private static void PlantAtSiteA(SessionDriver driver, int conquer)
    {
        driver.WalkToward(conquer, BombRules.SpawnX, BombRules.SpawnY, 1.2);
        driver.Tick(2);
        driver.WalkToward(conquer, 0, 0, 1.2);
        driver.WalkToward(conquer, 0, BombRules.SiteA.Y, 1.2);
        driver.WalkToward(conquer, BombRules.SiteA.X, BombRules.SiteA.Y, 1.2);
        driver.Stop(conquer);
        Assert.True(driver.Session.TryHoldBomb(conquer, BombActions.Plant, true, out var error), error);
        driver.WaitPhase((BombRules.PlantMilliseconds / 1000.0) + 0.4);
        Assert.Equal(BombStates.Planted, driver.Session.BombSnapshot().BombState);
        Assert.True(driver.Session.TryHoldBomb(conquer, BombActions.Plant, false, out error), error);
    }

    private static void Kill(SessionDriver driver, int attacker, int target)
    {
        for (var shot = 0; shot < 24 && driver.Body(target).Alive == true && driver.Session.PhaseSnapshot().Phase == MatchPhases.RoundLive; shot++)
        {
            Assert.True(driver.Session.TryAttack(attacker, driver.Body(target).X, driver.Body(target).Y, out var error), error);
            driver.Tick(24);
            Thread.Sleep(300);
            driver.Tick();
        }
    }

    private static List<ProjectileState> CollectShotPoses(SessionDriver driver, int shooter, double aimX, double aimY)
    {
        Assert.True(driver.Session.TryAttack(shooter, aimX, aimY, out var error), error);
        var poses = new List<ProjectileState>();
        for (var i = 0; i < 80; i++)
        {
            driver.Tick(1, 0.02);
            var live = driver.Session.ArenaSnapshot().Projectiles;
            if (live.Count == 0)
            {
                if (poses.Count > 0)
                {
                    return poses;
                }

                continue;
            }

            var shot = Assert.Single(live);
            poses.Add(new ProjectileState
            {
                ProjectileId = shot.ProjectileId,
                OwnerId = shot.OwnerId,
                Character = shot.Character,
                X = shot.X,
                Y = shot.Y,
            });
        }

        Assert.Fail("projectile did not leave the snapshot");
        return poses;
    }
}
