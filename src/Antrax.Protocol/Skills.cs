namespace Antrax.Protocol;

/// <summary>
/// Settled skill lookup shared by the server HUD text and the client.
/// </summary>
public static class Skills
{
    public static SkillNumbers For(string? characterId, string slot)
    {
        return PlaytestNumbers.Current.Skill(characterId ?? "", slot);
    }

    public static string Hover(string? characterId, string slot)
    {
        var skill = For(characterId, slot);
        return string.IsNullOrWhiteSpace(skill.Hover) ? skill.Name : skill.Hover;
    }

    public static string PassiveName(string? characterId)
    {
        return characterId switch
        {
            "brakk" => "Weapon charges",
            "vexa" => "Ignite",
            "oryn" => "Seeker's Mark",
            _ => "Passive",
        };
    }

    public static string PassiveHover(string? characterId)
    {
        return characterId switch
        {
            "brakk" => "Weapon charges: LMB hits boost the next Blood Sword.",
            "vexa" => "Ignite. Fireball, Fire Storm, and Infernal Scorch burn over time. Ignite cannot kill.",
            "oryn" => "Seeker's Mark. A marked hit heals Oryn.",
            _ => "",
        };
    }

    public static bool IsRecastSlot(string? characterId, string slot)
    {
        return characterId == "oryn" && slot is "rmb" or "q" or "space";
    }
}
