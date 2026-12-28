using Antrax.Protocol;
using Antrax.Server;

namespace Antrax.UnitTests;

/// <summary>
/// Drives a <see cref="GameSession"/> without a TCP server or Godot.
/// </summary>
internal sealed class SessionDriver
{
    public SessionDriver(int phaseScale = 20)
    {
        Clock = ServerClock.ForTests(phaseScale);
        Session = new GameSession(Clock);
        ArenaNow = DateTime.UtcNow;
        PhaseNow = Clock.PhaseNow();
        Session.TickArena(ArenaNow);
    }

    public ServerClock Clock { get; }

    public GameSession Session { get; }

    public DateTime ArenaNow { get; private set; }

    public DateTime PhaseNow { get; private set; }

    public void Join(params (int Id, string Name)[] players)
    {
        foreach (var (id, name) in players)
        {
            Assert.Equal(JoinAttempt.Joined, Session.TryJoin(id, name));
        }
    }

    public void ReadyAll()
    {
        foreach (var player in Session.Snapshot())
        {
            Assert.True(Session.TrySetReady(player.PlayerId, true, out var error, out _), error);
        }
    }

    public void StartMatch(params (int Id, string Name)[] players)
    {
        Join(players);
        ReadyAll();
        PhaseNow = Clock.PhaseNow();
        Assert.Equal(MatchPhases.MatchStart, Session.PhaseSnapshot().Phase);
    }

    public void EnterLiveRound()
    {
        WaitUntilPhase(MatchPhases.RoundLive, TimeSpan.FromSeconds(5));
    }

    public void WaitUntilPhase(string phase, TimeSpan timeout)
    {
        var limit = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < limit)
        {
            if (Clock.PhaseNow() > PhaseNow)
            {
                PhaseNow = Clock.PhaseNow();
            }

            Session.Advance(PhaseNow);
            Tick();
            if (Session.PhaseSnapshot().Phase == phase)
            {
                return;
            }

            Thread.Sleep(20);
        }

        Assert.Equal(phase, Session.PhaseSnapshot().Phase);
    }

    public void JumpPhase(double seconds)
    {
        if (Clock.PhaseNow() > PhaseNow)
        {
            PhaseNow = Clock.PhaseNow();
        }

        PhaseNow = PhaseNow.AddSeconds(seconds + 0.05);
        Session.Advance(PhaseNow);
        Tick();
    }

    public void Tick(int steps = 1, double stepSeconds = 0.05)
    {
        for (var i = 0; i < steps; i++)
        {
            ArenaNow = ArenaNow.AddSeconds(stepSeconds);
            Session.TickArena(ArenaNow);
        }
    }

    public void WaitPhase(double seconds)
    {
        var until = Clock.PhaseNow().AddSeconds(seconds);
        while (Clock.PhaseNow() < until)
        {
            Thread.Sleep(15);
            Tick();
            if (Clock.PhaseNow() > PhaseNow)
            {
                PhaseNow = Clock.PhaseNow();
            }

            Session.Advance(PhaseNow);
        }

        if (Clock.PhaseNow() > PhaseNow)
        {
            PhaseNow = Clock.PhaseNow();
        }

        Session.Advance(PhaseNow);
        Tick();
    }

    public SessionPlayer Body(int playerId)
    {
        return Session.ArenaSnapshot().Players.Single(player => player.PlayerId == playerId);
    }

    public int IdOnSide(string side)
    {
        return Session.SidesSnapshot().Players.Single(player => player.Side == side).PlayerId;
    }

    public void Stop(int playerId)
    {
        Assert.True(Session.TryMove(playerId, false, false, false, false, out var error), error);
    }

    public void WalkToward(int playerId, double targetX, double targetY, double arriveMeters, int maxSteps = 400)
    {
        for (var step = 0; step < maxSteps; step++)
        {
            var body = Body(playerId);
            var x = body.X ?? 0;
            var y = body.Y ?? 0;
            var dx = targetX - x;
            var dy = targetY - y;
            var distance = Math.Sqrt((dx * dx) + (dy * dy));
            if (distance <= arriveMeters)
            {
                Stop(playerId);
                Tick();
                return;
            }

            if (distance <= arriveMeters + 0.6)
            {
                StepToward(playerId, dx, dy, Math.Min(0.02, distance));
                continue;
            }

            var best = BestKeys(dx, dy);
            Assert.True(Session.TryMove(playerId, best.W, best.A, best.S, best.D, out var error), error);
            Tick();
        }

        var last = Body(playerId);
        Assert.Fail($"player {playerId} did not reach ({targetX}, {targetY}) from ({last.X}, {last.Y})");
    }

    private static (bool W, bool A, bool S, bool D) BestKeys(double dx, double dy)
    {
        var bestDot = double.NegativeInfinity;
        var best = (W: false, A: false, S: false, D: false);
        foreach (var w in new[] { false, true })
        {
            foreach (var a in new[] { false, true })
            {
                foreach (var s in new[] { false, true })
                {
                    foreach (var d in new[] { false, true })
                    {
                        if (w == s && a == d)
                        {
                            continue;
                        }

                        var (mx, my) = ArenaMap.ScreenRelativeMove(w, a, s, d);
                        var dot = (mx * dx) + (my * dy);
                        if (dot > bestDot)
                        {
                            bestDot = dot;
                            best = (w, a, s, d);
                        }
                    }
                }
            }
        }

        return best;
    }

    private void StepToward(int playerId, double dx, double dy, double stepSeconds)
    {
        var best = BestKeys(dx, dy);
        Assert.True(Session.TryMove(playerId, best.W, best.A, best.S, best.D, out var error), error);
        Tick(1, stepSeconds);
    }
}
