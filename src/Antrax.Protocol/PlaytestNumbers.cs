using System.Text.Json;
using System.Text.Json.Serialization;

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
/// One playtest JSON file. The server reloads it between matches.
/// </summary>
public static class PlaytestNumbers
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
    };

    private static readonly object Gate = new();
    private static PlaytestFile _current = Defaults();
    private static string? _path;

    public static PlaytestFile Current
    {
        get
        {
            lock (Gate)
            {
                return _current;
            }
        }
    }

    public static string? LoadedPath
    {
        get
        {
            lock (Gate)
            {
                return _path;
            }
        }
    }

    public static PlaytestFile Defaults()
    {
        return new PlaytestFile
        {
            Match = new PlaytestMatch(),
            Economy = new PlaytestEconomy(),
            Characters =
            [
                new PlaytestCharacter { Id = "brakk", Health = 160, Speed = 6.8, Damage = 24, Cooldown = 0.6, Range = 2.0 },
                new PlaytestCharacter { Id = "vexa", Health = 120, Speed = 6.0, Damage = 15, Cooldown = 0.5, Range = 8.0 },
                new PlaytestCharacter { Id = "oryn", Health = 100, Speed = 5.4, Damage = 28, Cooldown = 1.0, Range = 12.0 },
            ],
            Items = DefaultItems(),
        };
    }

    public static void Reload(string? path = null)
    {
        var resolved = path ?? FindPath();
        PlaytestFile loaded;
        if (resolved is not null && File.Exists(resolved))
        {
            loaded = Parse(File.ReadAllText(resolved));
        }
        else
        {
            loaded = Defaults();
            resolved = null;
        }

        lock (Gate)
        {
            _current = loaded;
            _path = resolved;
        }

        Characters.ApplyPlaytest(loaded);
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
                var candidate = Path.Combine(directory.FullName, "playtest.json");
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                directory = directory.Parent;
            }
        }

        return null;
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
            new PlaytestItem { Id = "worn-pads", Name = "Worn Pads", Price = 250, Speed = 0.15 },
            new PlaytestItem { Id = "short-lens", Name = "Short Lens", Price = 300, Range = 0.25 },
            new PlaytestItem { Id = "field-wrap", Name = "Field Wrap", Price = 400, Health = 18 },
            new PlaytestItem { Id = "charge-cell", Name = "Charge Cell", Price = 400, EnergyGain = 2 },
            new PlaytestItem { Id = "honed-bit", Name = "Honed Bit", Price = 450, BasicAttackDamage = 4 },
            new PlaytestItem { Id = "grip-soles", Name = "Grip Soles", Price = 500, Speed = 0.3 },
            new PlaytestItem { Id = "range-bead", Name = "Range Bead", Price = 550, Range = 0.5 },
            new PlaytestItem { Id = "crystal-vest", Name = "Crystal Vest", Price = 900, Health = 30, DefenseBasic = 3 },
            new PlaytestItem { Id = "strike-tuner", Name = "Strike Tuner", Price = 1000, BasicAttackDamage = 6, BasicCooldownReduction = 0.05 },
            new PlaytestItem { Id = "pulse-capacitor", Name = "Pulse Capacitor", Price = 1100, AbilityPower = 8, EnergyGain = 3 },
            new PlaytestItem { Id = "twin-plate", Name = "Twin Plate", Price = 1100, DefenseBasic = 5, DefenseSkill = 5 },
            new PlaytestItem { Id = "long-sight", Name = "Long Sight", Price = 1200, Range = 1.0 },
            new PlaytestItem { Id = "heartstone", Name = "Heartstone", Price = 1600, Health = 50 },
            new PlaytestItem { Id = "fortress-plate", Name = "Fortress Plate", Price = 1700, DefenseBasic = 10, DefenseSkill = 10 },
            new PlaytestItem { Id = "breach-core", Name = "Breach Core", Price = 1800, BasicAttackDamage = 12, Range = 0.8 },
            new PlaytestItem { Id = "overclock-matrix", Name = "Overclock Matrix", Price = 1900, SkillCooldownReduction = 0.12, EnergyGain = 5 },
            new PlaytestItem { Id = "phantom-drive", Name = "Phantom Drive", Price = 2000, Speed = 0.6, Range = 1.0 },
        ];
    }
}
