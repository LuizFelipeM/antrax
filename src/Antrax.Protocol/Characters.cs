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
    double ProjectileRadiusMeters = 0);

/// <summary>
/// Approved first combat roster, shared by the server and the client.
/// </summary>
public static class Characters
{
    public const double HitboxRadiusMeters = 0.4;

    public static readonly Character Brakk = new(
        "brakk", "Brakk", "Breaker", 160, 6.8, "Drill-hammer swing", AttackKind.Melee, 24, 0.6, 2.0, ArcDegrees: 100);

    public static readonly Character Vexa = new(
        "vexa", "Vexa", "Skirmisher", 120, 6.0, "Carbine bolt", AttackKind.Projectile, 15, 0.5, 8,
        ProjectileSpeedMetersPerSecond: 20, ProjectileRadiusMeters: 0.2);

    public static readonly Character Oryn = new(
        "oryn", "Oryn", "Marksman", 100, 5.4, "Shard shot", AttackKind.Projectile, 28, 1.0, 12,
        ProjectileSpeedMetersPerSecond: 30, ProjectileRadiusMeters: 0.15);

    /// <summary>Pick order shown to players: keys 1, 2, and 3.</summary>
    public static IReadOnlyList<Character> All { get; } = [Brakk, Vexa, Oryn];

    /// <summary>Order the server uses when it assigns a free character.</summary>
    public static IReadOnlyList<Character> FallbackOrder { get; } = [Vexa, Brakk, Oryn];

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
}
