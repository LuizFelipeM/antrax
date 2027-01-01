using Antrax.Client;
using Antrax.Protocol;

namespace Antrax.UnitTests;

public sealed class RangeMarkTests
{
    [Fact]
    public void ImmediateBasicAttacksShowNoRangeMarks()
    {
        Assert.False(RangeMarkRules.ShowsMarks("brakk", RangeMarkRules.LmbSlot));
        Assert.False(RangeMarkRules.ShowsMarks("vexa", RangeMarkRules.LmbSlot));
        Assert.False(RangeMarkRules.ShowsMarks("oryn", RangeMarkRules.LmbSlot));
        Assert.True(Characters.Brakk.RangeMeters > 0);
        Assert.True(Characters.Brakk.ArcDegrees > 0);
    }

    [Fact]
    public void CastsWithRangeShowMarksOnlyForTheCaster()
    {
        Assert.True(RangeMarkRules.ShowsMarksForViewer(localCaster: true, "brakk", "rmb"));
        Assert.False(RangeMarkRules.ShowsMarksForViewer(localCaster: false, "brakk", "rmb"));
        Assert.False(RangeMarkRules.ShowsMarksForViewer(localCaster: true, "brakk", RangeMarkRules.LmbSlot));

        foreach (var character in Characters.All)
        {
            foreach (var slot in Characters.SkillSlots)
            {
                var skill = Skills.For(character.Id, slot);
                var shows = RangeMarkRules.ShowsMarks(character.Id, slot);
                var hasCast = skill.CastSeconds > 0;
                var hasReach = skill.RangeMeters > 0 || skill.RadiusMeters > 0 || skill.MinRangeMeters > 0;
                Assert.Equal(hasCast && hasReach, shows);
            }
        }
    }

    [Fact]
    public void SettledCastMarksKeepListedCastTimesAndShapes()
    {
        var blood = RangeMarkRules.Spec("brakk", "rmb");
        Assert.Equal(RangeMarkShape.Line, blood.Shape);
        Assert.Equal(0.5, blood.CastSeconds);
        Assert.Equal(18, blood.RangeMeters);

        var bulwark = RangeMarkRules.Spec("brakk", "q");
        Assert.Equal(RangeMarkShape.Cone, bulwark.Shape);
        Assert.Equal(0.1, bulwark.CastSeconds);
        Assert.Equal(3.75, bulwark.RangeMeters);
        Assert.Equal(120, bulwark.ArcDegrees);

        var shout = RangeMarkRules.Spec("brakk", "e");
        Assert.Equal(RangeMarkShape.Circle, shout.Shape);
        Assert.Equal(0.15, shout.CastSeconds);
        Assert.Equal(6, shout.RangeMeters);

        var flamestrike = RangeMarkRules.Spec("vexa", "q");
        Assert.Equal(RangeMarkShape.Ground, flamestrike.Shape);
        Assert.Equal(0.4, flamestrike.CastSeconds);
        Assert.Equal(12, flamestrike.RangeMeters);
        Assert.Equal(3.3, flamestrike.RadiusMeters);

        var dragon = RangeMarkRules.Spec("oryn", "f", heldSeconds: 0.8);
        Assert.Equal(RangeMarkShape.Line, dragon.Shape);
        Assert.True(dragon.HoldCharge);
        Assert.Equal(2, dragon.CastSeconds);
        Assert.Equal(12, dragon.RangeMeters);

        var dragonFull = RangeMarkRules.Spec("oryn", "f", heldSeconds: 2);
        Assert.Equal(24, dragonFull.RangeMeters);
    }

    [Fact]
    public void RangeMarksHideWhenTheCastExecutes()
    {
        var clock = new RangeMarkClock();
        var start = new DateTime(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        clock.NotePress("brakk", "rmb", start);
        Assert.True(clock.Visible);

        var live = LiveState(projectile: false);
        clock.Apply(live, localId: 1, start.AddSeconds(0.2));
        Assert.True(clock.Visible);

        clock.Apply(live, localId: 1, start.AddSeconds(0.5));
        Assert.False(clock.Visible);

        clock.NotePress("brakk", "rmb", start);
        clock.Apply(LiveState(projectile: true), localId: 1, start.AddSeconds(0.2));
        Assert.False(clock.Visible);

        clock.NotePress("brakk", RangeMarkRules.LmbSlot, start);
        Assert.False(clock.Visible);

        clock.NotePress("oryn", "f", start);
        clock.NoteRelease("f", start.AddSeconds(1));
        Assert.False(clock.Visible);

        clock.NotePress("brakk", "f", start);
        clock.NoteRelease("f", start.AddSeconds(0.05));
        Assert.True(clock.Visible);
    }

    [Fact]
    public void ItemRangeExtendsTheDrawnReach()
    {
        var boosted = RangeMarkRules.Spec("brakk", "rmb", itemRange: 1.5);
        Assert.Equal(19.5, boosted.RangeMeters);
        Assert.Equal(1.5, RangeMarkRules.ItemRange(["long-sight"]));
    }

    private static ProtocolMessage LiveState(bool projectile)
    {
        return new ProtocolMessage
        {
            Type = MessageTypes.Arena,
            Phase = MatchPhases.RoundLive,
            Players =
            [
                new SessionPlayer
                {
                    PlayerId = 1,
                    Character = "brakk",
                    OnMap = true,
                    Alive = true,
                    X = 0,
                    Y = 0,
                },
            ],
            Projectiles = projectile
                ?
                [
                    new ProjectileState { ProjectileId = 7, OwnerId = 1, Character = "brakk", X = 1, Y = 0 },
                ]
                : [],
        };
    }
}
