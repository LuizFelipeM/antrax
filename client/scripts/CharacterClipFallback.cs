namespace Antrax.Client;

/// <summary>
/// Missing body and clip stand-ins. This file does not load pack scenes,
/// draw the arena, or apply combat. A missing clip never selects a capsule.
/// </summary>
internal static class CharacterClipFallback
{
    public const string IdleClip = "Idle_A";
    public const string WalkClip = "Walking_A";
    public const string DeathClip = "Death_A";
    public const string DeathHoldClip = "Death_A_Pose";

    public static string BodyPath(string? characterId, bool fallback)
    {
        if (fallback)
        {
            return "res://assets/character-fallback/Rogue.glb";
        }

        return characterId switch
        {
            "brakk" => "res://assets/characters/bodies/Knight.glb",
            "oryn" => "res://assets/characters/bodies/Ranger.glb",
            _ => "res://assets/characters/bodies/Mage.glb",
        };
    }

    public static IReadOnlyList<string> WeaponPaths(string? characterId)
    {
        return characterId switch
        {
            "brakk" =>
            [
                "res://assets/characters/weapons/sword_1handed.gltf",
                "res://assets/characters/weapons/shield_round.gltf",
            ],
            "oryn" => ["res://assets/characters/weapons/bow_withString.gltf"],
            _ => ["res://assets/characters/weapons/wand.gltf"],
        };
    }

    public static IReadOnlyList<string> WeaponBones(string? characterId)
    {
        return characterId == "brakk" ? ["handslot.r", "handslot.l"] : ["handslot.r"];
    }

    public static IReadOnlyList<string> AnimationLibraryPaths { get; } =
    [
        "res://assets/characters/animations/Rig_Medium_General.glb",
        "res://assets/characters/animations/Rig_Medium_MovementBasic.glb",
        "res://assets/characters/animations/Rig_Medium_CombatMelee.glb",
        "res://assets/characters/animations/Rig_Medium_CombatRanged.glb",
    ];

    /// <summary>
    /// Basic-attack clip for that character. Brakk holds a one-handed sword.
    /// </summary>
    public static string AttackClip(string? characterId)
    {
        return characterId switch
        {
            "brakk" => "Melee_1H_Attack_Chop",
            "oryn" => "Ranged_Bow_Release",
            _ => "Ranged_Magic_Shoot",
        };
    }

    public static bool ShouldLoop(string clip)
    {
        return clip == IdleClip
            || clip == "Idle_B"
            || clip.StartsWith("Walking_", StringComparison.Ordinal);
    }

    /// <summary>
    /// Speeds a clip that is longer than the attack window so the next attack can start.
    /// </summary>
    public static double AttackSpeed(double clipSeconds, double windowSeconds)
    {
        if (clipSeconds <= 0 || windowSeconds <= 0 || clipSeconds <= windowSeconds)
        {
            return 1;
        }

        return clipSeconds / windowSeconds;
    }

    public static string DeathHoldFor(string? playedDeath)
    {
        return playedDeath == "Death_B" ? "Death_B_Pose" : DeathHoldClip;
    }

    /// <summary>
    /// Picks a loaded clip. Missing idle holds the rest pose. Missing walk keeps idle.
    /// A missing attack clip uses that character's stand-in. A missing death clip uses Death_B.
    /// </summary>
    public static string? ResolveClip(string requested, IReadOnlyCollection<string> available)
    {
        return ResolveClip(requested, available, characterId: null);
    }

    public static string? ResolveClip(string requested, IReadOnlyCollection<string> available, string? characterId)
    {
        if (available.Contains(requested))
        {
            return requested;
        }

        if (requested == WalkClip)
        {
            foreach (var walk in new[] { "Walking_B", "Walking_C" })
            {
                if (available.Contains(walk))
                {
                    return walk;
                }
            }

            return ResolveClip(IdleClip, available);
        }

        if (requested == IdleClip)
        {
            return available.Contains("Idle_B") ? "Idle_B" : null;
        }

        if (requested == DeathClip)
        {
            return available.Contains("Death_B") ? "Death_B" : null;
        }

        if (requested == DeathHoldClip || requested == "Death_B_Pose")
        {
            if (requested == DeathHoldClip && available.Contains("Death_B_Pose"))
            {
                return "Death_B_Pose";
            }

            return null;
        }

        if (requested == AttackClip(characterId) || IsAttackStandIn(requested))
        {
            foreach (var standIn in AttackStandIns(characterId))
            {
                if (standIn != requested && available.Contains(standIn))
                {
                    return standIn;
                }
            }
        }

        return null;
    }

    private static bool IsAttackStandIn(string requested)
    {
        return requested is "Melee_1H_Attack_Chop"
            or "Melee_1H_Attack_Slice_Diagonal"
            or "Melee_2H_Attack_Chop"
            or "Ranged_Magic_Shoot"
            or "Ranged_Magic_Spellcasting"
            or "Ranged_Magic_Raise"
            or "Ranged_Bow_Release"
            or "Ranged_Bow_Draw"
            or "Ranged_Bow_Aiming_Idle";
    }

    private static IReadOnlyList<string> AttackStandIns(string? characterId)
    {
        return characterId switch
        {
            "brakk" => ["Melee_1H_Attack_Chop", "Melee_1H_Attack_Slice_Diagonal", "Melee_2H_Attack_Chop"],
            "oryn" => ["Ranged_Bow_Release", "Ranged_Bow_Draw", "Ranged_Bow_Aiming_Idle"],
            _ => ["Ranged_Magic_Shoot", "Ranged_Magic_Spellcasting", "Ranged_Magic_Raise"],
        };
    }
}
