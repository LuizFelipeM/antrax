namespace Antrax.Protocol;

public enum AttackKind
{
    Melee,
    Projectile,
}

/// <summary>
/// One playable character and its LMB basic attack. RMB is the second basic
/// attack and keeps its settled numbers in the skill catalog.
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
/// Settled combat roster, shared by the server and the client.
/// Values come from <see cref="PlaytestNumbers"/> so they can change without a rebuild.
/// </summary>
public static class Characters
{
    public static double HitboxRadiusMeters => PlaytestNumbers.Current.HitboxRadiusMeters;

    public static Character Brakk => From("brakk", "Brakk", "Breaker", AttackKind.Melee);

    public static Character Vexa => From("vexa", "Vexa", "Skirmisher", AttackKind.Projectile);

    public static Character Oryn => From("oryn", "Oryn", "Marksman", AttackKind.Projectile);

    /// <summary>Pick order shown to players: keys 1, 2, and 3.</summary>
    public static IReadOnlyList<Character> All => [Brakk, Vexa, Oryn];

    /// <summary>Order the server uses when it assigns a free character.</summary>
    public static IReadOnlyList<Character> FallbackOrder => [Vexa, Brakk, Oryn];

    public static IReadOnlyList<string> SkillSlots { get; } = ["rmb", "q", "e", "space", "f"];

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

    private static Character From(string id, string name, string role, AttackKind attack)
    {
        var numbers = PlaytestNumbers.Current.Character(id);
        return new Character(
            id,
            name,
            role,
            numbers.Health,
            numbers.SpeedMetersPerSecond,
            numbers.AttackName,
            attack,
            numbers.Damage,
            numbers.CooldownSeconds,
            numbers.RangeMeters,
            numbers.ArcDegrees,
            numbers.ProjectileSpeedMetersPerSecond,
            numbers.ProjectileRadiusMeters);
    }
}
