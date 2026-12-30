namespace Antrax.Server;

/// <summary>
/// Skill timers, crowd control, and in-flight skill motion for one body.
/// New skill timers belong here, not on the shared <see cref="ArenaBody"/>.
/// </summary>
internal sealed class ArenaSkillState
{
    public Dictionary<string, DateTime> SkillReadyAt { get; } = new(StringComparer.Ordinal);

    public int Charges { get; set; }

    public int Shield { get; set; }

    public DateTime ShieldUntil { get; set; }

    public DateTime StunUntil { get; set; }

    public DateTime RootUntil { get; set; }

    public DateTime SnareUntil { get; set; }

    public double SnareScale { get; set; } = 1;

    public DateTime ImmaterialUntil { get; set; }

    public DateTime JumpUntil { get; set; }

    public DateTime BulwarkUntil { get; set; }

    public DateTime IgniteUntil { get; set; }

    public DateTime IgniteStarted { get; set; }

    public int IgniteTicksDone { get; set; }

    public int? IgniteOwnerId { get; set; }

    public DateTime MarkUntil { get; set; }

    public int? MarkOwnerId { get; set; }

    public CastState? Cast { get; set; }

    public DashState? Dash { get; set; }

    public JumpState? Jump { get; set; }

    public PullState? Pull { get; set; }

    public bool BlocksMove(DateTime now)
    {
        return now < StunUntil
            || now < RootUntil
            || Dash is not null
            || Jump is not null
            || Pull is not null
            || Cast is { LocksMove: true };
    }

    public double MoveScale(DateTime now)
    {
        return now < SnareUntil ? SnareScale : 1;
    }

    public bool Untargetable(DateTime now)
    {
        return now < ImmaterialUntil || now < JumpUntil;
    }

    public void ClearSkillEffects()
    {
        Shield = 0;
        ShieldUntil = DateTime.MinValue;
        StunUntil = DateTime.MinValue;
        RootUntil = DateTime.MinValue;
        SnareUntil = DateTime.MinValue;
        SnareScale = 1;
        ImmaterialUntil = DateTime.MinValue;
        JumpUntil = DateTime.MinValue;
        BulwarkUntil = DateTime.MinValue;
        IgniteUntil = DateTime.MinValue;
        IgniteStarted = DateTime.MinValue;
        IgniteTicksDone = 0;
        IgniteOwnerId = null;
        MarkUntil = DateTime.MinValue;
        MarkOwnerId = null;
        Cast = null;
        Dash = null;
        Jump = null;
        Pull = null;
    }

    public void Reset()
    {
        SkillReadyAt.Clear();
        Charges = 0;
        ClearSkillEffects();
    }
}

internal sealed class CastState
{
    public required string Slot { get; init; }

    public double Remaining { get; set; }

    public double ChannelLeft { get; set; }

    public int BoltsLeft { get; set; }

    public double Charge { get; set; }

    public bool LocksMove { get; init; }

    public double TargetX { get; init; }

    public double TargetY { get; init; }
}

internal sealed class DashState
{
    public required double DirX { get; init; }

    public required double DirY { get; init; }

    public double Left { get; set; }

    public bool Grab { get; init; }

    public bool Heroic { get; init; }

    public bool HeroicSecond { get; set; }

    public bool HeroicBurstDone { get; set; }

    public bool Molten { get; init; }

    public bool Scorch { get; init; }

    public bool BlackArrow { get; init; }

    public int? GrabbedId { get; set; }

    public HashSet<int> HitIds { get; } = [];
}

internal sealed class JumpState
{
    public double FromX { get; init; }

    public double FromY { get; init; }

    public double ToX { get; init; }

    public double ToY { get; init; }

    public double Left { get; set; }

    public double Duration { get; init; }

    public int Damage { get; init; }

    public double Radius { get; init; }
}

internal sealed class PullState
{
    public int OwnerId { get; init; }

    public double ToX { get; init; }

    public double ToY { get; init; }

    public int WallDamage { get; init; }

    public double StunSeconds { get; init; }
}
