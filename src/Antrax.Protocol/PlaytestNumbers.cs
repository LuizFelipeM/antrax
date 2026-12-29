using System.Text.Json;

namespace Antrax.Protocol;

/// <summary>
/// Settled roster, skill, and passive numbers. Loaded from playtest-numbers.json
/// so a playtest can change them without a full rebuild.
/// </summary>
public static class PlaytestNumbers
{
    public const string FileName = "playtest-numbers.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static PlaytestCatalog _current = PlaytestCatalog.Settled();

    public static PlaytestCatalog Current => _current;

    static PlaytestNumbers()
    {
        Reload();
    }

    public static void Reload(string? path = null)
    {
        var resolved = path ?? FindFile();
        if (resolved is null || !File.Exists(resolved))
        {
            _current = PlaytestCatalog.Settled();
            return;
        }

        var loaded = JsonSerializer.Deserialize<PlaytestCatalog>(File.ReadAllText(resolved), JsonOptions);
        _current = loaded ?? PlaytestCatalog.Settled();
        _current.FillMissing();
    }

    public static string? FindFile()
    {
        var env = Environment.GetEnvironmentVariable("ANTRAX_PLAYTEST_NUMBERS");
        if (!string.IsNullOrWhiteSpace(env) && File.Exists(env))
        {
            return env;
        }

        var starts = new[]
        {
            Directory.GetCurrentDirectory(),
            AppContext.BaseDirectory,
        };
        foreach (var start in starts)
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                var candidate = Path.Combine(dir.FullName, FileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                dir = dir.Parent;
            }
        }

        var beside = Path.Combine(AppContext.BaseDirectory, FileName);
        return File.Exists(beside) ? beside : null;
    }
}

public sealed class PlaytestCatalog
{
    public double HitboxRadiusMeters { get; set; } = 0.4;

    public Dictionary<string, CharacterNumbers> Characters { get; set; } = new(StringComparer.Ordinal);

    public PassiveNumbers Passives { get; set; } = new();

    public NeededDefaults NeededDefaults { get; set; } = new();

    public Dictionary<string, Dictionary<string, SkillNumbers>> Skills { get; set; } = new(StringComparer.Ordinal);

    public CharacterNumbers Character(string id)
    {
        return Characters.TryGetValue(id, out var numbers) ? numbers : new CharacterNumbers();
    }

    public SkillNumbers Skill(string characterId, string slot)
    {
        if (Skills.TryGetValue(characterId, out var slots) && slots.TryGetValue(slot, out var skill))
        {
            return skill;
        }

        return new SkillNumbers();
    }

    public void FillMissing()
    {
        Characters ??= new Dictionary<string, CharacterNumbers>(StringComparer.Ordinal);
        Passives ??= new PassiveNumbers();
        NeededDefaults ??= new NeededDefaults();
        Skills ??= new Dictionary<string, Dictionary<string, SkillNumbers>>(StringComparer.Ordinal);
        var settled = Settled();
        foreach (var (id, numbers) in settled.Characters)
        {
            Characters.TryAdd(id, numbers);
        }

        foreach (var (id, slots) in settled.Skills)
        {
            if (!Skills.TryGetValue(id, out var existing))
            {
                Skills[id] = slots;
                continue;
            }

            foreach (var (slot, skill) in slots)
            {
                existing.TryAdd(slot, skill);
            }
        }
    }

    public static PlaytestCatalog Settled()
    {
        return new PlaytestCatalog
        {
            HitboxRadiusMeters = 0.4,
            Characters = new Dictionary<string, CharacterNumbers>(StringComparer.Ordinal)
            {
                ["brakk"] = new()
                {
                    Health = 260,
                    SpeedMetersPerSecond = 6.8,
                    AttackName = "Drill-hammer swing",
                    Damage = 24,
                    CooldownSeconds = 0.6,
                    RangeMeters = 2.0,
                    ArcDegrees = 100,
                },
                ["vexa"] = new()
                {
                    Health = 210,
                    SpeedMetersPerSecond = 6.0,
                    AttackName = "Fireball",
                    Damage = 15,
                    CooldownSeconds = 0.3,
                    RangeMeters = 8,
                    ProjectileSpeedMetersPerSecond = 20,
                    ProjectileRadiusMeters = 0.2,
                    CastWhileMoving = true,
                },
                ["oryn"] = new()
                {
                    Health = 210,
                    SpeedMetersPerSecond = 5.4,
                    AttackName = "Hunting Arrow",
                    Damage = 16,
                    CooldownSeconds = 0.25,
                    RangeMeters = 9,
                    ProjectileSpeedMetersPerSecond = 30,
                    ProjectileRadiusMeters = 0.25,
                },
            },
            Skills = SettledSkills(),
        };
    }

    private static Dictionary<string, Dictionary<string, SkillNumbers>> SettledSkills()
    {
        return new Dictionary<string, Dictionary<string, SkillNumbers>>(StringComparer.Ordinal)
        {
            ["brakk"] = new(StringComparer.Ordinal)
            {
                ["rmb"] = new() { Name = "Blood Axe", Damage = 16, CooldownSeconds = 3.5, CastSeconds = 0.5, RangeMeters = 12, RadiusMeters = 0.35, Hover = "Throw an axe that deals 16 damage. Deals 4 bonus damage per weapon charge." },
                ["q"] = new() { Name = "Bulwark", CooldownSeconds = 8, CastSeconds = 0.1, DurationSeconds = 1.5, RangeMeters = 2.5, ArcDegrees = 120, StunSeconds = 1.5, Hover = "Put up a shield and block projectile and melee attacks in front. Reflects enemy projectiles and inflicts Stun for 1.5s on enemy melee attackers." },
                ["e"] = new() { Name = "War Shout", CooldownSeconds = 15, CastSeconds = 0.15, RadiusMeters = 4, ShieldAmount = 40, ShieldSeconds = 2.5, Hover = "Let loose a war shout that grants a Shield to nearby allies, absorbing up to 40 damage for 2.5s." },
                ["space"] = new() { Name = "Shield Dash", CooldownSeconds = 8, CastSeconds = 0.2, RangeMeters = 6, WallDamage = 12, StunSeconds = 0.45, Hover = "Dash forward and grab an enemy, pushing them in front. Pushing an enemy into a wall deals 12 damage and inflicts Stun." },
                ["f"] = new() { Name = "Heroic Charge", Damage = 35, AreaDamage = 28, CooldownSeconds = 1, CastSeconds = 0.8, RangeMeters = 9, TravelSeconds = 0.75, StunSeconds = 0.25, Hover = "Rush forward and grab an enemy, dealing 35 damage and pushing them in front. Deals 28 area damage and inflicts Stun when reaching max range or when colliding with a wall or another enemy." },
            },
            ["vexa"] = new(StringComparer.Ordinal)
            {
                ["rmb"] = new() { Name = "Fire Storm", Damage = 16, Bolts = 3, CooldownSeconds = 7, CastSeconds = 1, ChannelSeconds = 1, RangeMeters = 10, RadiusMeters = 0.25, Hover = "Fire a series of 3 flame bolts. Each bolt deals 16 damage and inflicts Ignite." },
                ["q"] = new() { Name = "Flamestrike", Damage = 20, CooldownSeconds = 8, CastSeconds = 0.4, DelaySeconds = 1, RangeMeters = 8, RadiusMeters = 2.2, StunSeconds = 0.6, Hover = "Engulf target location in flames, dealing 20 damage and inflicting Stun to enemies in the area." },
                ["e"] = new() { Name = "Molten Fist", CooldownSeconds = 9, CastSeconds = 0.2, RangeMeters = 6.5, KnockbackMeters = 1, SnarePercent = 25, SnareSeconds = 1.5, Hover = "Turn into a fist of magma and dash forward. Inflicts Snare and knocks the enemy back." },
                ["space"] = new() { Name = "Searing Flight", Damage = 10, CooldownSeconds = 9, CastSeconds = 0.1, AirSeconds = 0.75, RangeMeters = 8, RadiusMeters = 2.2, Hover = "Transform into fire and travel to target location, dealing 10 damage to nearby enemies." },
                ["f"] = new() { Name = "Infernal Scorch", Damage = 36, TrailDamage = 24, CooldownSeconds = 1, CastSeconds = 0.7, RangeMeters = 8, RadiusMeters = 1.1, StunSeconds = 0.65, TrailSeconds = 4, Hover = "Turn into a fire elemental and dash forward to deal 36 damage and inflict Stun. Leaves a trail of scorched earth, dealing 24 damage and inflicting Ignite to enemies in the area over 4s." },
            },
            ["oryn"] = new(StringComparer.Ordinal)
            {
                ["rmb"] = new() { Name = "Steady Shot", Damage = 28, CooldownSeconds = 6, CastSeconds = 1, RangeMeters = 14, RadiusMeters = 0.3, Hover = "Fire a powerful arrow that deals 28 damage." },
                ["q"] = new() { Name = "Rain of Arrows", Damage = 20, CooldownSeconds = 9, CastSeconds = 0.3, DelaySeconds = 0.7, DurationSeconds = 1.8, RangeMeters = 12, RadiusMeters = 3, SnarePercent = 20, SnareSeconds = 1, Hover = "Fire arrows that rain down at target location. Deals 20 damage over 1.8s and inflicts Snare. The first salvo inflicts Seeker's Mark." },
                ["e"] = new() { Name = "Bear Trap", CooldownSeconds = 8, CastSeconds = 0.25, RangeMeters = 7.5, RadiusMeters = 1.5, RootSeconds = 1.8, DurationSeconds = 5, Hover = "Place a trap at target location. When the trap is triggered, it inflicts Root on nearby enemies." },
                ["space"] = new() { Name = "Black Arrow", Damage = 8, CooldownSeconds = 8, CastSeconds = 0.2, DashMeters = 4, RangeMeters = 10, RadiusMeters = 0.25, Hover = "Dash towards move direction and fire an arrow that deals 8 damage." },
                ["f"] = new() { Name = "Dragon Slayer", MinDamage = 45, MaxDamage = 60, WallDamage = 30, CooldownSeconds = 1, MinCastSeconds = 0.8, CastSeconds = 2, MinRangeMeters = 8, RangeMeters = 16, RadiusMeters = 0.6, StunSeconds = 1.2, Hover = "Hold to charge an arrow to increase its damage and range. The arrow deals 45-60 damage and pulls the enemy with it." },
            },
        };
    }
}

public sealed class CharacterNumbers
{
    public int Health { get; set; }

    public double SpeedMetersPerSecond { get; set; }

    public string AttackName { get; set; } = "";

    public int Damage { get; set; }

    public double CooldownSeconds { get; set; }

    public double RangeMeters { get; set; }

    public double ArcDegrees { get; set; }

    public double ProjectileSpeedMetersPerSecond { get; set; }

    public double ProjectileRadiusMeters { get; set; }

    public bool CastWhileMoving { get; set; }
}

public sealed class PassiveNumbers
{
    public int BrakkMaxWeaponCharges { get; set; } = 3;

    public int BrakkBloodAxeBonusPerCharge { get; set; } = 4;

    public double BrakkBloodAxeCooldownCutSeconds { get; set; } = 0.6;

    public int IgniteDamage { get; set; } = 8;

    public double IgniteDurationSeconds { get; set; } = 4.5;

    public double[] IgniteTickSeconds { get; set; } = [0, 2, 4, 6];

    public int SeekersMarkHeal { get; set; } = 12;

    public double SeekersMarkDurationSeconds { get; set; } = 3;

    public int OrynMaxBowCharges { get; set; } = 3;
}

public sealed class NeededDefaults
{
    public double BloodAxeSpeedMetersPerSecond { get; set; } = 20;

    public double FireStormSpeedMetersPerSecond { get; set; } = 20;

    public double OrynSkillArrowSpeedMetersPerSecond { get; set; } = 30;

    public double FireStormKnockbackMeters { get; set; } = 1;

    public double DashSpeedMetersPerSecond { get; set; } = 20;

    public double PullSpeedMetersPerSecond { get; set; } = 20;

    public double KnockbackSpeedMetersPerSecond { get; set; } = 12;

    public double HeroicChargeAreaRadiusMeters { get; set; } = 2.2;
}

public sealed class SkillNumbers
{
    public string Name { get; set; } = "";

    public string Hover { get; set; } = "";

    public int Damage { get; set; }

    public int AreaDamage { get; set; }

    public int TrailDamage { get; set; }

    public int WallDamage { get; set; }

    public int MinDamage { get; set; }

    public int MaxDamage { get; set; }

    public int Bolts { get; set; }

    public int ShieldAmount { get; set; }

    public double CooldownSeconds { get; set; }

    public double CastSeconds { get; set; }

    public double MinCastSeconds { get; set; }

    public double ChannelSeconds { get; set; }

    public double DelaySeconds { get; set; }

    public double DurationSeconds { get; set; }

    public double RangeMeters { get; set; }

    public double MinRangeMeters { get; set; }

    public double RadiusMeters { get; set; }

    public double ArcDegrees { get; set; }

    public double StunSeconds { get; set; }

    public double ShieldSeconds { get; set; }

    public double SnareSeconds { get; set; }

    public double SnarePercent { get; set; }

    public double RootSeconds { get; set; }

    public double KnockbackMeters { get; set; }

    public double AirSeconds { get; set; }

    public double TrailSeconds { get; set; }

    public double DashMeters { get; set; }

    public double TravelSeconds { get; set; }
}
