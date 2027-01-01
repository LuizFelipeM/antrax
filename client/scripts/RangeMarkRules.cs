using Antrax.Protocol;

namespace Antrax.Client;

internal enum RangeMarkShape
{
    None,
    Cone,
    Line,
    Circle,
    Ground,
}

/// <summary>
/// Which attacks and skills show a range mark, and the settled size of that mark.
/// LMB has no windup. A skill or RMB shows a mark only when it has cast time and a reach.
/// </summary>
internal readonly record struct RangeMarkSpec(
    RangeMarkShape Shape,
    double RangeMeters,
    double RadiusMeters,
    double ArcDegrees,
    double CastSeconds,
    bool HoldCharge);

internal static class RangeMarkRules
{
    public const string LmbSlot = "lmb";

    /// <summary>
    /// Ground-target skills place a circle at the aim point. The settled radii
    /// for those skills are at least 2 m. Smaller radii are projectile widths.
    /// </summary>
    internal const double GroundRadiusMeters = 2;

    public static bool ShowsMarks(string? characterId, string? slot)
    {
        return Spec(characterId, slot).Shape != RangeMarkShape.None;
    }

    public static bool ShowsMarksForViewer(bool localCaster, string? characterId, string? slot)
    {
        return localCaster && ShowsMarks(characterId, slot);
    }

    public static RangeMarkSpec Spec(string? characterId, string? slot, double itemRange = 0, double heldSeconds = 0)
    {
        if (string.IsNullOrEmpty(characterId) || string.IsNullOrEmpty(slot) || slot == LmbSlot)
        {
            return default;
        }

        if (!Characters.SkillSlots.Contains(slot))
        {
            return default;
        }

        var skill = Skills.For(characterId, slot);
        var castSeconds = CastSecondsOf(skill);
        if (castSeconds <= 0)
        {
            return default;
        }

        var range = ReachMeters(skill, heldSeconds);
        if (range <= 0)
        {
            return default;
        }

        range += Math.Max(0, itemRange);
        var shape = ShapeOf(skill);
        var radius = skill.RadiusMeters;
        if (shape == RangeMarkShape.Circle)
        {
            radius = range;
        }

        return new RangeMarkSpec(shape, range, radius, skill.ArcDegrees, castSeconds, skill.MinCastSeconds > 0);
    }

    public static double ItemRange(IEnumerable<string>? itemIds)
    {
        if (itemIds is null)
        {
            return 0;
        }

        var items = itemIds
            .Select(PlaytestNumbers.FindItem)
            .Where(item => item is not null)
            .Cast<PlaytestItem>();
        return ItemLoadout.FromItems(items).Range;
    }

    internal static double CastSecondsOf(SkillNumbers skill)
    {
        return skill.CastSeconds;
    }

    private static double ReachMeters(SkillNumbers skill, double heldSeconds)
    {
        if (skill.MinRangeMeters > 0)
        {
            var span = Math.Max(0.001, skill.CastSeconds - skill.MinCastSeconds);
            var t = Math.Clamp((heldSeconds - skill.MinCastSeconds) / span, 0, 1);
            return skill.MinRangeMeters + ((skill.RangeMeters - skill.MinRangeMeters) * t);
        }

        if (skill.RangeMeters > 0)
        {
            return skill.RangeMeters;
        }

        return skill.RadiusMeters;
    }

    private static RangeMarkShape ShapeOf(SkillNumbers skill)
    {
        if (skill.ArcDegrees > 0)
        {
            return RangeMarkShape.Cone;
        }

        if (skill.RangeMeters <= 0 && skill.RadiusMeters > 0)
        {
            return RangeMarkShape.Circle;
        }

        if (skill.RadiusMeters >= GroundRadiusMeters)
        {
            return RangeMarkShape.Ground;
        }

        return RangeMarkShape.Line;
    }
}
