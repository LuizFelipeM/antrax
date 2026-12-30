using Antrax.Protocol;

namespace Antrax.Server;

/// <summary>
/// Closed damage-apply and death pipelines. Feature modules implement the
/// named incoming, defense, shield, and death-clear hooks. They do not rewrite
/// this apply loop.
/// </summary>
internal sealed partial class ArenaSimulation
{
    private void ApplyQueuedDamage(Dictionary<int, int> damage)
    {
        _ = damage;
        foreach (var hit in _queuedHits)
        {
            ApplyDamageNow(hit.TargetId, hit.AttackerId, hit.Amount, hit.Skill);
        }

        _queuedHits.Clear();
    }

    private void ApplyDamageNow(int targetId, int attackerId, int amount, bool skill, bool abilityPower = true)
    {
        if (!_bodies.TryGetValue(targetId, out var target) || !target.Alive || target.Untargetable(_now) || amount <= 0)
        {
            return;
        }

        var incoming = ModifyIncomingDamage(attackerId, amount, skill, abilityPower);
        var remaining = ApplyItemDefense(target, incoming, skill);
        if (remaining <= 0)
        {
            return;
        }

        var dealt = remaining;
        remaining = AbsorbSkillShield(target, remaining);
        RecordAssistCredit(targetId, attackerId, dealt);
        if (remaining <= 0)
        {
            return;
        }

        target.Health = Math.Max(0, target.Health - remaining);
        if (target.Health == 0)
        {
            ApplyDeath(targetId, target);
        }
    }

    private int ModifyIncomingDamage(int attackerId, int amount, bool skill, bool abilityPower)
    {
        var incoming = amount;
        if (skill && abilityPower && attackerId != 0 && _bodies.TryGetValue(attackerId, out var attacker))
        {
            incoming += SkillAbilityPower(attacker);
        }

        return incoming;
    }

    private static int SkillAbilityPower(ArenaBody attacker)
    {
        return attacker.Loadout.AbilityPower;
    }

    private static int ApplyItemDefense(ArenaBody target, int incoming, bool skill)
    {
        var defense = skill ? target.Loadout.DefenseSkill : target.Loadout.DefenseBasic;
        return EconomyMath.DamageTaken(incoming, defense);
    }

    private int AbsorbSkillShield(ArenaBody target, int remaining)
    {
        if (target.SkillState.Shield > 0 && _now < target.SkillState.ShieldUntil)
        {
            var absorbed = Math.Min(target.SkillState.Shield, remaining);
            target.SkillState.Shield -= absorbed;
            remaining -= absorbed;
        }

        return remaining;
    }

    private void RecordAssistCredit(int targetId, int attackerId, int dealt)
    {
        NoteDamage(targetId, attackerId, dealt);
    }

    private void ApplyDeath(int targetId, ArenaBody target)
    {
        target.Alive = false;
        target.W = false;
        target.A = false;
        target.S = false;
        target.D = false;
        OnDeathClearFeatureEffects(target);
        InterruptBombAction(targetId);
        if (_carrierId == targetId)
        {
            DropBomb();
        }

        var death = KillCredit(targetId);
        _deaths.Add(death);
        _roundDeaths.Add(death);
    }

    private static void OnDeathClearFeatureEffects(ArenaBody target)
    {
        target.ClearSkillEffects();
    }
}
