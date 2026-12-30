using System.Text.Json;

namespace Antrax.Protocol;

public sealed class PlaytestFile
{
    public PlaytestMatch Match { get; set; } = new();

    public PlaytestEconomy Economy { get; set; } = new();

    public List<PlaytestCharacter> Characters { get; set; } = [];

    public List<PlaytestItem> Items { get; set; } = [];
}

public sealed class PlaytestMatch
{
    public int BestOf { get; set; } = 5;

    public int ItemSlots { get; set; } = 3;
}

public sealed class PlaytestEconomy
{
    public int StartingCyberCredits { get; set; } = 400;

    public int CashMaximum { get; set; } = 8000;

    public int SaveBonus { get; set; } = 100;

    public int Kill { get; set; } = 200;

    public int Assist { get; set; } = 100;

    public int RoundWin { get; set; } = 1800;

    public int FirstLoss { get; set; } = 1400;

    public int LossIncrement { get; set; } = 200;

    public int LossCap { get; set; } = 2000;

    public int Plant { get; set; } = 200;

    public int Defuse { get; set; } = 200;
}

public sealed class PlaytestCharacter
{
    public string Id { get; set; } = "";

    public int Health { get; set; }

    public double Speed { get; set; }

    public int Damage { get; set; }

    public double Cooldown { get; set; }

    public double Range { get; set; }

    public string Passive { get; set; } = "";
}

public sealed class PlaytestItem
{
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    public int Price { get; set; }

    public int Health { get; set; }

    public int BasicAttackDamage { get; set; }

    public double Speed { get; set; }

    public double Range { get; set; }

    public double DefenseBasic { get; set; }

    public double DefenseSkill { get; set; }

    public int AbilityPower { get; set; }

    public double BasicCooldownReduction { get; set; }

    public double SkillCooldownReduction { get; set; }

    public int EnergyGain { get; set; }

    public int SellBack => EconomyMath.SellBack(Price);
}

public sealed class ItemLoadout
{
    public int Health { get; init; }

    public int BasicAttackDamage { get; init; }

    public double Speed { get; init; }

    public double Range { get; init; }

    public double DefenseBasic { get; init; }

    public double DefenseSkill { get; init; }

    public int AbilityPower { get; init; }

    public double BasicCooldownReduction { get; init; }

    public double SkillCooldownReduction { get; init; }

    public int EnergyGain { get; init; }

    public static ItemLoadout Empty { get; } = new();

    public static ItemLoadout FromItems(IEnumerable<PlaytestItem> items)
    {
        var health = 0;
        var damage = 0;
        var speed = 0.0;
        var range = 0.0;
        var defenseBasic = 0.0;
        var defenseSkill = 0.0;
        var ability = 0;
        var basicCdr = 0.0;
        var skillCdr = 0.0;
        var energy = 0;
        foreach (var item in items)
        {
            health += item.Health;
            damage += item.BasicAttackDamage;
            speed += item.Speed;
            range += item.Range;
            defenseBasic += item.DefenseBasic;
            defenseSkill += item.DefenseSkill;
            ability += item.AbilityPower;
            basicCdr += item.BasicCooldownReduction;
            skillCdr += item.SkillCooldownReduction;
            energy += item.EnergyGain;
        }

        return new ItemLoadout
        {
            Health = health,
            BasicAttackDamage = damage,
            Speed = speed,
            Range = range,
            DefenseBasic = EconomyMath.ApplyDefense(defenseBasic),
            DefenseSkill = EconomyMath.ApplyDefense(defenseSkill),
            AbilityPower = ability,
            BasicCooldownReduction = EconomyMath.ApplyCooldownReduction(basicCdr),
            SkillCooldownReduction = EconomyMath.ApplyCooldownReduction(skillCdr),
            EnergyGain = energy,
        };
    }
}

/// <summary>
/// Combined view of the economy file and the skills numbers file.
/// </summary>
public sealed class PlaytestView
{
    internal PlaytestView(PlaytestFile economy, PlaytestCatalog catalog)
    {
        _economy = economy;
        _catalog = catalog;
    }

    private readonly PlaytestFile _economy;
    private readonly PlaytestCatalog _catalog;

    public PlaytestMatch Match => _economy.Match;

    public PlaytestEconomy Economy => _economy.Economy;

    public List<PlaytestItem> Items => _economy.Items;

    public double HitboxRadiusMeters => _catalog.HitboxRadiusMeters;

    public PassiveNumbers Passives => _catalog.Passives;

    public NeededDefaults NeededDefaults => _catalog.NeededDefaults;

    public CharacterNumbers Character(string id) => _catalog.Character(id);

    public SkillNumbers Skill(string characterId, string slot) => _catalog.Skill(characterId, slot);
}

/// <summary>
/// Loads playtest.json for the economy and items, and playtest-numbers.json
/// for the skills roster. A character block in playtest.json does not replace
/// the skills roster. The server reloads both files between matches.
/// </summary>
public static class PlaytestNumbers
{
    public const string FileName = "playtest-numbers.json";

    public const string EconomyFileName = "playtest.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly object Gate = new();
    private static PlaytestFile _economy = Defaults();
    private static PlaytestCatalog _catalog = PlaytestCatalog.Settled();
    private static string? _economyPath;

    public static PlaytestView Current
    {
        get
        {
            lock (Gate)
            {
                return new PlaytestView(_economy, _catalog);
            }
        }
    }

    public static string? LoadedPath
    {
        get
        {
            lock (Gate)
            {
                return _economyPath;
            }
        }
    }

    static PlaytestNumbers()
    {
        Reload();
    }

    public static PlaytestFile Defaults()
    {
        return new PlaytestFile
        {
            Match = new PlaytestMatch(),
            Economy = new PlaytestEconomy(),
            Characters =
            [
                new PlaytestCharacter { Id = "brakk", Health = 260, Speed = 10.2, Damage = 24, Cooldown = 0.6, Range = 3.0 },
                new PlaytestCharacter { Id = "vexa", Health = 210, Speed = 9.0, Damage = 15, Cooldown = 0.3, Range = 12.0 },
                new PlaytestCharacter { Id = "oryn", Health = 210, Speed = 8.1, Damage = 16, Cooldown = 0.25, Range = 13.5 },
            ],
            Items = DefaultItems(),
        };
    }

    public static void Reload(string? path = null)
    {
        if (path is null)
        {
            ReloadEconomy(FindPath());
            ReloadCatalog(FindFile());
            return;
        }

        if (!File.Exists(path))
        {
            return;
        }

        var json = File.ReadAllText(path);
        if (LooksLikeCatalog(json))
        {
            ReloadCatalog(path, json);
            return;
        }

        ReloadEconomy(path, json);
    }

    public static PlaytestFile Parse(string json)
    {
        var parsed = JsonSerializer.Deserialize<PlaytestFile>(json, JsonOptions) ?? Defaults();
        return Normalize(parsed);
    }

    public static string? FindPath()
    {
        var env = Environment.GetEnvironmentVariable("ANTRAX_PLAYTEST");
        if (!string.IsNullOrWhiteSpace(env) && File.Exists(env))
        {
            return Path.GetFullPath(env);
        }

        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            var directory = new DirectoryInfo(start);
            while (directory is not null)
            {
                var candidate = Path.Combine(directory.FullName, EconomyFileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                directory = directory.Parent;
            }
        }

        return null;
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

    public static PlaytestItem? FindItem(string? id)
    {
        return Current.Items.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.Ordinal));
    }

    public static byte ItemByte(string? id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return 0;
        }

        var index = Current.Items.FindIndex(item => string.Equals(item.Id, id, StringComparison.Ordinal));
        if (index < 0 || index >= 255)
        {
            throw new InvalidDataException("item is malformed");
        }

        return (byte)(index + 1);
    }

    public static string? ItemId(byte value)
    {
        if (value == 0)
        {
            return null;
        }

        var items = Current.Items;
        if (value > items.Count)
        {
            throw new InvalidDataException("item is malformed");
        }

        return items[value - 1].Id;
    }

    private static void ReloadEconomy(string? resolved, string? json = null)
    {
        PlaytestFile loaded;
        if (resolved is not null && File.Exists(resolved))
        {
            loaded = Parse(json ?? File.ReadAllText(resolved));
        }
        else
        {
            loaded = Defaults();
            resolved = null;
        }

        lock (Gate)
        {
            _economy = loaded;
            _economyPath = resolved;
        }
    }

    private static void ReloadCatalog(string? resolved, string? json = null)
    {
        PlaytestCatalog loaded;
        if (resolved is not null && File.Exists(resolved))
        {
            loaded = JsonSerializer.Deserialize<PlaytestCatalog>(json ?? File.ReadAllText(resolved), JsonOptions)
                ?? PlaytestCatalog.Settled();
            loaded.FillMissing();
        }
        else
        {
            loaded = PlaytestCatalog.Settled();
            resolved = null;
        }

        lock (Gate)
        {
            _catalog = loaded;
        }

        _ = resolved;
    }

    private static bool LooksLikeCatalog(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (root.TryGetProperty("skills", out _)
            || root.TryGetProperty("passives", out _)
            || root.TryGetProperty("hitboxRadiusMeters", out _)
            || root.TryGetProperty("neededDefaults", out _))
        {
            return true;
        }

        return root.TryGetProperty("characters", out var characters) && characters.ValueKind == JsonValueKind.Object;
    }

    private static PlaytestFile Normalize(PlaytestFile file)
    {
        var defaults = Defaults();
        if (!EconomyMath.IsAllowedBestOf(file.Match.BestOf))
        {
            file.Match.BestOf = defaults.Match.BestOf;
        }

        if (file.Match.ItemSlots < 1)
        {
            file.Match.ItemSlots = defaults.Match.ItemSlots;
        }

        if (file.Characters.Count == 0)
        {
            file.Characters = defaults.Characters;
        }

        if (file.Items.Count == 0)
        {
            file.Items = defaults.Items;
        }

        return file;
    }

    private static List<PlaytestItem> DefaultItems()
    {
        return
        [
            new PlaytestItem { Id = "crystal-chip", Name = "Crystal Chip", Price = 200, Health = 8 },
            new PlaytestItem { Id = "spare-battery", Name = "Spare Battery", Price = 200, EnergyGain = 1 },
            new PlaytestItem { Id = "filed-edge", Name = "Filed Edge", Price = 250, BasicAttackDamage = 2 },
            new PlaytestItem { Id = "worn-pads", Name = "Worn Pads", Price = 250, Speed = 0.225 },
            new PlaytestItem { Id = "short-lens", Name = "Short Lens", Price = 300, Range = 0.375 },
            new PlaytestItem { Id = "field-wrap", Name = "Field Wrap", Price = 400, Health = 18 },
            new PlaytestItem { Id = "charge-cell", Name = "Charge Cell", Price = 400, EnergyGain = 2 },
            new PlaytestItem { Id = "honed-bit", Name = "Honed Bit", Price = 450, BasicAttackDamage = 4 },
            new PlaytestItem { Id = "grip-soles", Name = "Grip Soles", Price = 500, Speed = 0.45 },
            new PlaytestItem { Id = "range-bead", Name = "Range Bead", Price = 550, Range = 0.75 },
            new PlaytestItem { Id = "crystal-vest", Name = "Crystal Vest", Price = 900, Health = 30, DefenseBasic = 3 },
            new PlaytestItem { Id = "strike-tuner", Name = "Strike Tuner", Price = 1000, BasicAttackDamage = 6, BasicCooldownReduction = 0.05 },
            new PlaytestItem { Id = "pulse-capacitor", Name = "Pulse Capacitor", Price = 1100, AbilityPower = 8, EnergyGain = 3 },
            new PlaytestItem { Id = "twin-plate", Name = "Twin Plate", Price = 1100, DefenseBasic = 5, DefenseSkill = 5 },
            new PlaytestItem { Id = "long-sight", Name = "Long Sight", Price = 1200, Range = 1.5 },
            new PlaytestItem { Id = "heartstone", Name = "Heartstone", Price = 1600, Health = 50 },
            new PlaytestItem { Id = "fortress-plate", Name = "Fortress Plate", Price = 1700, DefenseBasic = 10, DefenseSkill = 10 },
            new PlaytestItem { Id = "breach-core", Name = "Breach Core", Price = 1800, BasicAttackDamage = 12, Range = 1.2 },
            new PlaytestItem { Id = "overclock-matrix", Name = "Overclock Matrix", Price = 1900, SkillCooldownReduction = 0.12, EnergyGain = 5 },
            new PlaytestItem { Id = "phantom-drive", Name = "Phantom Drive", Price = 2000, Speed = 0.9, Range = 1.5 },
        ];
    }
}

public sealed class PlaytestCatalog
{
    public double HitboxRadiusMeters { get; set; } = 0.6;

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
            HitboxRadiusMeters = 0.6,
            Characters = new Dictionary<string, CharacterNumbers>(StringComparer.Ordinal)
            {
                ["brakk"] = new()
                {
                    Health = 260,
                    SpeedMetersPerSecond = 10.2,
                    AttackName = "Drill-hammer swing",
                    Damage = 24,
                    CooldownSeconds = 0.6,
                    RangeMeters = 3.0,
                    ArcDegrees = 100,
                },
                ["vexa"] = new()
                {
                    Health = 210,
                    SpeedMetersPerSecond = 9.0,
                    AttackName = "Fireball",
                    Damage = 15,
                    CooldownSeconds = 0.3,
                    RangeMeters = 12,
                    ProjectileSpeedMetersPerSecond = 30,
                    ProjectileRadiusMeters = 0.3,
                    CastWhileMoving = true,
                },
                ["oryn"] = new()
                {
                    Health = 210,
                    SpeedMetersPerSecond = 8.1,
                    AttackName = "Hunting Arrow",
                    Damage = 16,
                    CooldownSeconds = 0.25,
                    RangeMeters = 13.5,
                    ProjectileSpeedMetersPerSecond = 45,
                    ProjectileRadiusMeters = 0.375,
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
                ["rmb"] = new() { Name = "Blood Sword", Damage = 16, CooldownSeconds = 3.5, CastSeconds = 0.5, RangeMeters = 18, RadiusMeters = 0.525, Hover = "Throw a sword that deals 16 damage. Deals 4 bonus damage per weapon charge." },
                ["q"] = new() { Name = "Bulwark", CooldownSeconds = 8, CastSeconds = 0.1, DurationSeconds = 1.5, RangeMeters = 3.75, ArcDegrees = 120, StunSeconds = 1.5, Hover = "Put up a shield and block projectile and melee attacks in front. Reflects enemy projectiles and inflicts Stun for 1.5s on enemy melee attackers." },
                ["e"] = new() { Name = "War Shout", CooldownSeconds = 15, CastSeconds = 0.15, RadiusMeters = 6, ShieldAmount = 40, ShieldSeconds = 2.5, Hover = "Let loose a war shout that grants a Shield to nearby allies, absorbing up to 40 damage for 2.5s." },
                ["space"] = new() { Name = "Shield Dash", CooldownSeconds = 8, CastSeconds = 0.2, RangeMeters = 9, WallDamage = 12, StunSeconds = 0.45, Hover = "Dash forward and grab an enemy, pushing them in front. Pushing an enemy into a wall deals 12 damage and inflicts Stun." },
                ["f"] = new() { Name = "Heroic Charge", Damage = 35, AreaDamage = 28, CooldownSeconds = 1, CastSeconds = 0.8, RangeMeters = 13.5, TravelSeconds = 0.75, StunSeconds = 0.25, Hover = "Rush forward and grab an enemy, dealing 35 damage and pushing them in front. Deals 28 area damage and inflicts Stun when reaching max range or when colliding with a wall or another enemy." },
            },
            ["vexa"] = new(StringComparer.Ordinal)
            {
                ["rmb"] = new() { Name = "Fire Storm", Damage = 16, Bolts = 3, CooldownSeconds = 7, CastSeconds = 1, ChannelSeconds = 1, RangeMeters = 15, RadiusMeters = 0.375, Hover = "Fire a series of 3 flame bolts. Each bolt deals 16 damage and inflicts Ignite." },
                ["q"] = new() { Name = "Flamestrike", Damage = 20, CooldownSeconds = 8, CastSeconds = 0.4, DelaySeconds = 1, RangeMeters = 12, RadiusMeters = 3.3, StunSeconds = 0.6, Hover = "Engulf target location in flames, dealing 20 damage and inflicting Stun to enemies in the area." },
                ["e"] = new() { Name = "Molten Fist", CooldownSeconds = 9, CastSeconds = 0.2, RangeMeters = 9.75, KnockbackMeters = 1.5, SnarePercent = 25, SnareSeconds = 1.5, Hover = "Turn into a fist of magma and dash forward. Inflicts Snare and knocks the enemy back." },
                ["space"] = new() { Name = "Searing Flight", Damage = 10, CooldownSeconds = 9, CastSeconds = 0.1, AirSeconds = 0.75, RangeMeters = 12, RadiusMeters = 3.3, Hover = "Transform into fire and travel to target location, dealing 10 damage to nearby enemies." },
                ["f"] = new() { Name = "Infernal Scorch", Damage = 36, TrailDamage = 24, CooldownSeconds = 1, CastSeconds = 0.7, RangeMeters = 12, RadiusMeters = 1.65, StunSeconds = 0.65, TrailSeconds = 4, Hover = "Turn into a fire elemental and dash forward to deal 36 damage and inflict Stun. Leaves a trail of scorched earth, dealing 24 damage and inflicting Ignite to enemies in the area over 4s." },
            },
            ["oryn"] = new(StringComparer.Ordinal)
            {
                ["rmb"] = new() { Name = "Steady Shot", Damage = 28, CooldownSeconds = 6, CastSeconds = 1, RangeMeters = 21, RadiusMeters = 0.45, Hover = "Fire a powerful arrow that deals 28 damage." },
                ["q"] = new() { Name = "Rain of Arrows", Damage = 20, CooldownSeconds = 9, CastSeconds = 0.3, DelaySeconds = 0.7, DurationSeconds = 1.8, RangeMeters = 18, RadiusMeters = 4.5, SnarePercent = 20, SnareSeconds = 1, Hover = "Fire arrows that rain down at target location. Deals 20 damage over 1.8s and inflicts Snare. The first salvo inflicts Seeker's Mark." },
                ["e"] = new() { Name = "Bear Trap", CooldownSeconds = 8, CastSeconds = 0.25, RangeMeters = 11.25, RadiusMeters = 2.25, RootSeconds = 1.8, DurationSeconds = 5, Hover = "Place a trap at target location. When the trap is triggered, it inflicts Root on nearby enemies." },
                ["space"] = new() { Name = "Black Arrow", Damage = 8, CooldownSeconds = 8, CastSeconds = 0.2, DashMeters = 6, RangeMeters = 15, RadiusMeters = 0.375, Hover = "Dash towards move direction and fire an arrow that deals 8 damage." },
                ["f"] = new() { Name = "Dragon Slayer", MinDamage = 45, MaxDamage = 60, WallDamage = 30, CooldownSeconds = 1, MinCastSeconds = 0.8, CastSeconds = 2, MinRangeMeters = 12, RangeMeters = 24, RadiusMeters = 0.9, StunSeconds = 1.2, Hover = "Hold to charge an arrow to increase its damage and range. The arrow deals 45-60 damage and pulls the enemy with it." },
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

    public int BrakkBloodSwordBonusPerCharge { get; set; } = 4;

    public double BrakkBloodSwordCooldownCutSeconds { get; set; } = 0.6;

    public int IgniteDamage { get; set; } = 8;

    public double IgniteDurationSeconds { get; set; } = 4.5;

    public double[] IgniteTickSeconds { get; set; } = [0, 2, 4, 6];

    public int SeekersMarkHeal { get; set; } = 12;

    public double SeekersMarkDurationSeconds { get; set; } = 3;

    public int OrynMaxBowCharges { get; set; } = 3;
}

public sealed class NeededDefaults
{
    public double BloodSwordSpeedMetersPerSecond { get; set; } = 30;

    public double FireStormSpeedMetersPerSecond { get; set; } = 30;

    public double OrynSkillArrowSpeedMetersPerSecond { get; set; } = 45;

    public double FireStormKnockbackMeters { get; set; } = 1.5;

    public double DashSpeedMetersPerSecond { get; set; } = 30;

    public double PullSpeedMetersPerSecond { get; set; } = 30;

    public double KnockbackSpeedMetersPerSecond { get; set; } = 18;

    public double HeroicChargeAreaRadiusMeters { get; set; } = 3.3;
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
