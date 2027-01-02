using Antrax.Client;
using Antrax.Protocol;
using Godot;

namespace Antrax.UnitTests;

public sealed class WallSightTests
{
    [Fact]
    public void AWallHidesABodyUntilLineOfSight()
    {
        Assert.True(WallSight.ViewWalls.Count <= WallSight.MaxShaderWalls);
        Assert.False(WallSight.HasLineOfSight(-3.8, -1, -1.2, -1));
        Assert.Equal(0, WallSight.BodyVisibleFraction(-3.8, -1, -1.2, -1));
        Assert.True(WallSight.HasLineOfSight(0, 0, 2, 0));
        Assert.Equal(1, WallSight.BodyVisibleFraction(0, 0, 2, 0));
    }

    [Fact]
    public void APeekingBodyRevealsProgressively()
    {
        var hidden = WallSight.BodyVisibleFraction(-3.8, -1, -1.2, -1);
        var open = WallSight.BodyVisibleFraction(0, 0, 2, 0);
        var partial = FindPartialPeek();
        Assert.Equal(0, hidden);
        Assert.Equal(1, open);
        Assert.InRange(partial.Fraction, 0.01, 0.99);
        Assert.True(WallSight.ShowsAny(new SightOrigin(false, partial.FromX, partial.FromY, 1), partial.BodyX, partial.BodyY));
    }

    [Fact]
    public void SightOriginFollowsTheLocalBodyDeathHoldAndWatchedTeammate()
    {
        var arena = Arena(
            Player(1, -3.8, -1, alive: true),
            Player(2, 0, 0, alive: true));
        var local = WallSight.Origin(arena, 1, watching: false, watchedPlayerId: null);
        Assert.False(local.Full);
        Assert.Equal(-3.8, local.X);
        Assert.Equal(1, local.SourcePlayerId);

        var deadHold = WallSight.Origin(
            Arena(Player(1, -3.8, -1, alive: false), Player(2, 0, 0, alive: true)),
            1,
            watching: false,
            watchedPlayerId: 2);
        Assert.Equal(1, deadHold.SourcePlayerId);
        Assert.Equal(-3.8, deadHold.X);

        var watching = WallSight.Origin(arena, 1, watching: true, watchedPlayerId: 2);
        Assert.Equal(2, watching.SourcePlayerId);
        Assert.Equal(0, watching.X);

        var alone = WallSight.Origin(arena, 1, watching: true, watchedPlayerId: null);
        Assert.True(alone.Full);
    }

    [Fact]
    public void DroppedAndThrownBombsNeedLineOfSightWhileCarriedAndPlantedKeepSideRules()
    {
        var hidden = new SightOrigin(false, -3.8, -1, 1);
        var open = new SightOrigin(false, 0, 0, 1);
        Assert.False(WallSight.SeesBomb(LobbySides.Protect, Bomb(BombStates.Floor, -1.2, -1), hidden));
        Assert.True(WallSight.SeesBomb(LobbySides.Protect, Bomb(BombStates.Floor, 2, 0), open));
        Assert.False(WallSight.SeesBomb(LobbySides.Conquer, Bomb(BombStates.Thrown, -1.2, -1), hidden));
        Assert.True(WallSight.SeesBomb(LobbySides.Conquer, Bomb(BombStates.Carried, -1.2, -1), hidden));
        Assert.False(WallSight.SeesBomb(LobbySides.Protect, Bomb(BombStates.Carried, -1.2, -1), open));
        Assert.True(WallSight.SeesBomb(LobbySides.Protect, Bomb(BombStates.Planted, -1.2, -1), hidden));
        Assert.True(WallSight.SeesBomb(LobbySides.Conquer, Bomb(BombStates.Floor, -1.2, -1), SightOrigin.FullArena));
    }

    [Fact]
    public void OuterRimWallsBlockSight()
    {
        Assert.True(WallSight.HasLineOfSight(0, 0, 4, 0));
        Assert.False(WallSight.HasLineOfSight(ArenaMap.HalfWidthMeters - 1.2, 0, ArenaMap.HalfWidthMeters + 1.2, 0));
    }

    [Fact]
    public void CollisionStillBlocksTheSameKilnWall()
    {
        Assert.True(CombatGeometry.CoverBetween(-3.8, -1, -1.2, -1));
        Assert.True(ArenaMap.IsBodyBlocked(-2.5, -1));
        var stopped = ArenaMap.ResolveMove(-3.8, -1, -2.5, -1);
        Assert.Equal(-3.8, stopped.X);
        Assert.Equal(-1, stopped.Y);
    }

    [Fact]
    public void OnlyTheWallBetweenTheCameraAndTheLocalCharacterFades()
    {
        var localFeet = new Vector3(-2.2f, 0f, -1f);
        var camera = localFeet + new Vector3(8f, 16f, 8f);
        var blocking = new Vector3(-1.4f, 1.8f, -1f);
        var blockingSize = new Vector3(0.6f, 3.6f, 4f);
        var beside = new Vector3(-2.2f, 1.8f, 4f);
        var besideSize = new Vector3(4f, 3.6f, 0.6f);
        var behind = new Vector3(-4.5f, 1.8f, -1f);
        var behindSize = new Vector3(0.6f, 3.6f, 4f);

        Assert.True(WallSightDraw.WallSitsBetweenCameraAndLocal(camera, localFeet, blocking, blockingSize));
        Assert.False(WallSightDraw.WallSitsBetweenCameraAndLocal(camera, localFeet, beside, besideSize));
        Assert.False(WallSightDraw.WallSitsBetweenCameraAndLocal(camera, localFeet, behind, behindSize));
        Assert.Equal(0.25f, WallSightDraw.FadeAlpha);
        Assert.InRange(WallSightDraw.FadeAlpha, 0.15f, 0.35f);
    }

    [Fact]
    public void CameraWallShaderFadesAndDoesNotCutAHole()
    {
        var root = FindRepoRoot();
        var shader = File.ReadAllText(Path.Combine(root, "client", "shaders", "wall_fade.gdshader"));
        Assert.False(File.Exists(Path.Combine(root, "client", "shaders", "wall_cutaway.gdshader")));
        Assert.Contains("uniform bool fade = false;", shader, StringComparison.Ordinal);
        Assert.Contains("uniform float fade_alpha = 0.25;", shader, StringComparison.Ordinal);
        Assert.Contains("ALPHA = fade ? fade_alpha : 1.0;", shader, StringComparison.Ordinal);
        Assert.Contains("blend_mix", shader, StringComparison.Ordinal);
        Assert.DoesNotContain("discard", shader, StringComparison.Ordinal);
        Assert.DoesNotContain("hole_radius", shader, StringComparison.Ordinal);
        Assert.DoesNotContain("cutaway", shader, StringComparison.Ordinal);
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Antrax.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Could not find the Antrax repo root.");
    }

    private static (double FromX, double FromY, double BodyX, double BodyY, double Fraction) FindPartialPeek()
    {
        for (var y = -4.0; y <= 4.0; y += 0.1)
        {
            for (var x = -5.0; x <= 0.0; x += 0.1)
            {
                if (ArenaMap.IsBodyBlocked(x, y) || ArenaMap.IsBodyBlocked(x + 2.4, y))
                {
                    continue;
                }

                var fraction = WallSight.BodyVisibleFraction(x, y, x + 2.4, y);
                if (fraction is > 0.05 and < 0.95)
                {
                    return (x, y, x + 2.4, y, fraction);
                }
            }
        }

        Assert.Fail("No Kiln peek produced a partly visible body.");
        return default;
    }

    private static ProtocolMessage Arena(params SessionPlayer[] players)
    {
        return new ProtocolMessage
        {
            Type = MessageTypes.Arena,
            Phase = MatchPhases.RoundLive,
            Players = [.. players],
        };
    }

    private static SessionPlayer Player(int id, double x, double y, bool alive)
    {
        return new SessionPlayer
        {
            PlayerId = id,
            Name = "p" + id,
            Side = id == 1 ? LobbySides.Conquer : LobbySides.Protect,
            OnMap = true,
            X = x,
            Y = y,
            Alive = alive,
        };
    }

    private static ProtocolMessage Bomb(string state, double x, double y)
    {
        return new ProtocolMessage
        {
            Type = MessageTypes.Bomb,
            BombState = state,
            X = x,
            Y = y,
        };
    }
}
