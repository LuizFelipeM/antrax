namespace Antrax.Protocol;

public enum AttackKind
{
    Melee,
    Projectile,
}

/// <summary>
/// One playable character and its single basic attack.
/// </summary>
public sealed record Character(
    string Id,
    string Name,
    string Role,
    int Health,
    double SpeedMetersPerSecond,
    string AttackName,
    AttackKind Attack,
    int Damage,
    double CooldownSeconds,
    double RangeMeters,
    double ArcDegrees = 0,
    double ProjectileSpeedMetersPerSecond = 0,
    double ProjectileRadiusMeters = 0,
    string Passive = "");

/// <summary>
/// Approved first combat roster, shared by the server and the client.
/// Playtest numbers can replace health, damage, speed, cooldown, range, and passive text.
/// </summary>
public static class Characters
{
    public const double HitboxRadiusMeters = 0.4;

    private static readonly Character BrakkTemplate = new(
        "brakk", "Brakk", "Breaker", 160, 6.8, "Drill-hammer swing", AttackKind.Melee, 24, 0.6, 2.0, ArcDegrees: 100);

    private static readonly Character VexaTemplate = new(
        "vexa", "Vexa", "Skirmisher", 120, 6.0, "Carbine bolt", AttackKind.Projectile, 15, 0.5, 8,
        ProjectileSpeedMetersPerSecond: 20, ProjectileRadiusMeters: 0.2);

    private static readonly Character OrynTemplate = new(
        "oryn", "Oryn", "Marksman", 100, 5.4, "Shard shot", AttackKind.Projectile, 28, 1.0, 12,
        ProjectileSpeedMetersPerSecond: 30, ProjectileRadiusMeters: 0.15);

    private static Character _brakk = BrakkTemplate;
    private static Character _vexa = VexaTemplate;
    private static Character _oryn = OrynTemplate;

    public static Character Brakk => _brakk;

    public static Character Vexa => _vexa;

    public static Character Oryn => _oryn;

    /// <summary>Pick order shown to players: keys 1, 2, and 3.</summary>
    public static IReadOnlyList<Character> All => [Brakk, Vexa, Oryn];

    /// <summary>Order the server uses when it assigns a free character.</summary>
    public static IReadOnlyList<Character> FallbackOrder => [Vexa, Brakk, Oryn];

    public static IReadOnlyList<string> SkillSlots { get; } = ["rmb", "q", "e", "r", "f"];

    public static Character? Find(string? id)
    {
        return All.FirstOrDefault(character => string.Equals(character.Id, id, StringComparison.Ordinal));
    }

    /// <summary>
    /// Movement speed for a player. Before a pick during match start, the first fallback speed applies.
    /// </summary>
    public static double SpeedFor(string? id)
    {
        return (Find(id) ?? FallbackOrder[0]).SpeedMetersPerSecond;
    }

    internal static void ApplyPlaytest(PlaytestFile file)
    {
        _brakk = Overlay(BrakkTemplate, file);
        _vexa = Overlay(VexaTemplate, file);
        _oryn = Overlay(OrynTemplate, file);
    }

    private static Character Overlay(Character template, PlaytestFile file)
    {
        var numbers = file.Characters.FirstOrDefault(character => string.Equals(character.Id, template.Id, StringComparison.Ordinal));
        if (numbers is null)
        {
            return template;
        }

        return template with
        {
            Health = numbers.Health > 0 ? numbers.Health : template.Health,
            SpeedMetersPerSecond = numbers.Speed > 0 ? numbers.Speed : template.SpeedMetersPerSecond,
            Damage = numbers.Damage > 0 ? numbers.Damage : template.Damage,
            CooldownSeconds = numbers.Cooldown > 0 ? numbers.Cooldown : template.CooldownSeconds,
            RangeMeters = numbers.Range > 0 ? numbers.Range : template.RangeMeters,
            Passive = numbers.Passive ?? "",
        };
    }
}
