namespace Antrax.Client;

/// <summary>
/// Maps the skill-bar displayed names onto copied champion icon files.
/// The HUD looks up the current attack, skill, or passive name.
/// </summary>
internal static class SkillBarIcons
{
    public const string ResourceRoot = "res://assets/skill-icons/";

    public static string? PathFor(string? displayedName)
    {
        return displayedName switch
        {
            "Drill-hammer swing" => ResourceRoot + "brakk/War_Axe.webp",
            "Blood Sword" => ResourceRoot + "brakk/Blood_Axe.webp",
            "Bulwark" => ResourceRoot + "brakk/Bulwark.webp",
            "War Shout" => ResourceRoot + "brakk/War_Shout.webp",
            "Shield Dash" => ResourceRoot + "brakk/Shield_Dash.webp",
            "Heroic Charge" => ResourceRoot + "brakk/Heroic_Charge.webp",
            "Weapon charges" => ResourceRoot + "brakk/War_Axe.webp",
            "Fireball" => ResourceRoot + "vexa/Fireball.webp",
            "Fire Storm" => ResourceRoot + "vexa/Fire_Storm.webp",
            "Flamestrike" => ResourceRoot + "vexa/Flamestrike.webp",
            "Molten Fist" => ResourceRoot + "vexa/Molten_Fist.webp",
            "Searing Flight" => ResourceRoot + "vexa/Searing_Flight.webp",
            "Infernal Scorch" => ResourceRoot + "vexa/Infernal_Scorch.webp",
            "Ignite" => ResourceRoot + "vexa/Ignite.webp",
            "Hunting Arrow" => ResourceRoot + "oryn/Hunting_Arrow.webp",
            "Steady Shot" => ResourceRoot + "oryn/Steady_Shot.webp",
            "Rain of Arrows" => ResourceRoot + "oryn/Rain_of_Arrows.webp",
            "Bear Trap" => ResourceRoot + "oryn/Bear_Trap.webp",
            "Black Arrow" => ResourceRoot + "oryn/Black_Arrow.webp",
            "Dragon Slayer" => ResourceRoot + "oryn/Dragon_Slayer.webp",
            "Seeker's Mark" => ResourceRoot + "oryn/Seekers_Mark.webp",
            _ => null,
        };
    }

    public static string? DiskRelativePath(string? displayedName)
    {
        var resource = PathFor(displayedName);
        if (resource is null || !resource.StartsWith("res://", StringComparison.Ordinal))
        {
            return null;
        }

        return Path.Combine("client", resource["res://".Length..].Replace('/', Path.DirectorySeparatorChar));
    }
}
