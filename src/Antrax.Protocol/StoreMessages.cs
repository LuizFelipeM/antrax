using System.Text.Json.Serialization;

namespace Antrax.Protocol;

public static class PurchaseActions
{
    public const string Buy = "buy";
    public const string Sell = "sell";
    public const string Undo = "undo";
    public const string Give = "give";
}

public sealed class CatalogEntry
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("price")]
    public int Price { get; set; }

    [JsonPropertyName("sellBack")]
    public int SellBack { get; set; }

    [JsonPropertyName("health")]
    public int Health { get; set; }

    [JsonPropertyName("basicAttackDamage")]
    public int BasicAttackDamage { get; set; }

    [JsonPropertyName("speed")]
    public double Speed { get; set; }

    [JsonPropertyName("range")]
    public double Range { get; set; }

    [JsonPropertyName("defenseBasic")]
    public double DefenseBasic { get; set; }

    [JsonPropertyName("defenseSkill")]
    public double DefenseSkill { get; set; }

    [JsonPropertyName("abilityPower")]
    public int AbilityPower { get; set; }

    [JsonPropertyName("basicCooldownReduction")]
    public double BasicCooldownReduction { get; set; }

    [JsonPropertyName("skillCooldownReduction")]
    public double SkillCooldownReduction { get; set; }

    [JsonPropertyName("energyGain")]
    public int EnergyGain { get; set; }

    public static CatalogEntry From(PlaytestItem item)
    {
        return new CatalogEntry
        {
            Id = item.Id,
            Name = item.Name,
            Price = item.Price,
            SellBack = item.SellBack,
            Health = item.Health,
            BasicAttackDamage = item.BasicAttackDamage,
            Speed = item.Speed,
            Range = item.Range,
            DefenseBasic = item.DefenseBasic,
            DefenseSkill = item.DefenseSkill,
            AbilityPower = item.AbilityPower,
            BasicCooldownReduction = item.BasicCooldownReduction,
            SkillCooldownReduction = item.SkillCooldownReduction,
            EnergyGain = item.EnergyGain,
        };
    }
}

public sealed class StorePlayer
{
    [JsonPropertyName("playerId")]
    public int PlayerId { get; set; }

    [JsonPropertyName("cyberCredits")]
    public int? CyberCredits { get; set; }

    [JsonPropertyName("items")]
    public List<string>? Items { get; set; }
}
