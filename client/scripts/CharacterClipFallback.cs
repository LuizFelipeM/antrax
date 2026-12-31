namespace Antrax.Client;

/// <summary>
/// Missing body and clip stand-ins. This file does not load pack scenes,
/// draw the arena, or apply combat. A missing clip never selects a capsule.
/// </summary>
internal static class CharacterClipFallback
{
    public const string IdleClip = "Idle_Weapon";
    public const string WalkClip = "Walk";
    public const string DeathClip = "Death";
    public const string DeathHoldClip = "Death_Pose";

    public static string BodyPath(string? characterId, bool fallback)
    {
        if (fallback)
        {
            return "res://assets/character-fallback/Rogue.fbx";
        }

        return characterId switch
        {
            "brakk" => "res://assets/characters/bodies/Warrior.fbx",
            "oryn" => "res://assets/characters/bodies/Ranger.fbx",
            _ => "res://assets/characters/bodies/Wizard.fbx",
        };
    }

    public static IReadOnlyList<string> WeaponPaths(string? characterId)
    {
        _ = characterId;
        return [];
    }

    /// <summary>
    /// Texture file for an imported material. Bow uses the pack bow texture.
    /// </summary>
    public static string TextureFile(string materialName)
    {
        return materialName == "Bow_Texture" ? "Ranger_Bow_Texture.png" : materialName + ".png";
    }

    /// <summary>
    /// Basic-attack clip for that character. Brakk holds a one-handed sword.
    /// </summary>
    public static string AttackClip(string? characterId)
    {
        return characterId switch
        {
            "brakk" => "Sword_Attack",
            "oryn" => "Bow_Attack_Shoot",
            _ => "Spell1",
        };
    }

    public static bool ShouldLoop(string clip)
    {
        return clip is IdleClip or "Idle" or "Idle_Attacking" or WalkClip;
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
        _ = playedDeath;
        return DeathHoldClip;
    }

    /// <summary>
    /// Imported clips may be named CharacterArmature|Idle_Weapon. Gameplay uses the short name.
    /// </summary>
    public static string ShortClipName(string animationName)
    {
        var split = animationName.LastIndexOf('|');
        return split >= 0 && split < animationName.Length - 1
            ? animationName[(split + 1)..]
            : animationName;
    }

    /// <summary>
    /// Picks a loaded clip. Missing idle holds the rest pose. Missing walk keeps idle.
    /// A missing attack clip uses that character's stand-in. A missing death clip holds the last pose.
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
            return ResolveClip(IdleClip, available);
        }

        if (requested == IdleClip)
        {
            return available.Contains("Idle") ? "Idle" : null;
        }

        if (requested == DeathClip || requested == DeathHoldClip)
        {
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
        return requested is "Sword_Attack"
            or "Sword_AttackFast"
            or "Punch"
            or "Spell1"
            or "Spell2"
            or "Staff_Attack"
            or "Bow_Attack_Shoot"
            or "Bow_Attack_Draw"
            or "Dagger_Attack";
    }

    private static IReadOnlyList<string> AttackStandIns(string? characterId)
    {
        return characterId switch
        {
            "brakk" => ["Sword_Attack", "Sword_AttackFast", "Punch"],
            "oryn" => ["Bow_Attack_Shoot", "Bow_Attack_Draw", "Punch"],
            _ => ["Spell1", "Spell2", "Staff_Attack"],
        };
    }
}
