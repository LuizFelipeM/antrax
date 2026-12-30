namespace Antrax.Client;

/// <summary>
/// Missing body and clip stand-ins. This file does not load pack scenes,
/// draw the arena, or apply combat. A missing clip never selects a capsule.
/// </summary>
internal static class CharacterClipFallback
{
    public const string IdleClip = "Idle_A";
    public const string WalkClip = "Walking_A";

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
    ];

    /// <summary>
    /// Picks a loaded clip. Missing idle holds the rest pose. Missing walk keeps idle.
    /// </summary>
    public static string? ResolveClip(string requested, IReadOnlyCollection<string> available)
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

        return null;
    }
}
