using Antrax.Protocol;

namespace Antrax.Server;

/// <summary>
/// One arena occupant. Movement and combat stay here. Feature modules keep
/// their own state objects on the body instead of adding fields to this type.
/// </summary>
internal sealed class ArenaBody
{
    public bool OnMap { get; set; }

    public double X { get; set; }

    public double Y { get; set; }

    public double AimX { get; set; }

    public double AimY { get; set; }

    public bool W { get; set; }

    public bool A { get; set; }

    public bool S { get; set; }

    public bool D { get; set; }

    public string Side { get; set; } = "";

    public Character? Character { get; set; }

    public int Health { get; set; }

    public bool Alive { get; set; } = true;

    public DateTime ReadyAt { get; set; }

    public int AttackCount { get; set; }

    public double FacingX { get; set; } = 1;

    public double FacingY { get; set; }

    public ItemLoadout Loadout { get; set; } = ItemLoadout.Empty;

    public ArenaSkillState SkillState { get; } = new();

    public bool BlocksMove(DateTime now) => SkillState.BlocksMove(now);

    public double MoveScale(DateTime now) => SkillState.MoveScale(now);

    public bool Untargetable(DateTime now) => SkillState.Untargetable(now);

    public void ClearSkillEffects() => SkillState.ClearSkillEffects();

    public void ResetSkills() => SkillState.Reset();
}
