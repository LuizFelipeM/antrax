using Antrax.Protocol;

namespace Antrax.Client;

/// <summary>
/// Local cast timing for range marks. The button press shows the mark.
/// The mark hides when the listed cast finishes, when the skill executes,
/// or when the cast is refused.
/// </summary>
internal sealed class RangeMarkClock
{
    public bool Visible { get; private set; }

    public string? CharacterId { get; private set; }

    public string? Slot { get; private set; }

    public DateTime StartedAt { get; private set; }

    private readonly HashSet<int> _projectilesAtPress = [];

    public double HeldSeconds(DateTime utcNow)
    {
        return Visible ? Math.Max(0, (utcNow - StartedAt).TotalSeconds) : 0;
    }

    public void NotePress(string? characterId, string slot, DateTime utcNow, IEnumerable<int>? liveProjectileIds = null)
    {
        if (!RangeMarkRules.ShowsMarks(characterId, slot))
        {
            return;
        }

        CharacterId = characterId;
        Slot = slot;
        StartedAt = utcNow;
        Visible = true;
        _projectilesAtPress.Clear();
        foreach (var id in liveProjectileIds ?? [])
        {
            _projectilesAtPress.Add(id);
        }
    }

    public void NoteRelease(string slot, DateTime utcNow)
    {
        _ = utcNow;
        if (Visible && Slot == slot && RangeMarkRules.Spec(CharacterId, slot).HoldCharge)
        {
            Hide();
        }
    }

    public void NoteRefusal()
    {
        Hide();
    }

    public void Apply(ProtocolMessage state, int localId, DateTime utcNow)
    {
        if (!Visible)
        {
            return;
        }

        if (state.Phase != MatchPhases.RoundLive)
        {
            Hide();
            return;
        }

        var self = state.Players?.FirstOrDefault(player => player.PlayerId == localId);
        if (self is null || self.OnMap != true || self.Alive != true)
        {
            Hide();
            return;
        }

        if ((state.Projectiles ?? []).Any(projectile =>
                projectile.OwnerId == localId && !_projectilesAtPress.Contains(projectile.ProjectileId)))
        {
            Hide();
            return;
        }

        var spec = RangeMarkRules.Spec(CharacterId, Slot, RangeMarkRules.ItemRange(self.Items), HeldSeconds(utcNow));
        if (spec.Shape == RangeMarkShape.None)
        {
            Hide();
            return;
        }

        if (!spec.HoldCharge && HeldSeconds(utcNow) + 1e-9 >= spec.CastSeconds)
        {
            Hide();
            return;
        }

        if (spec.HoldCharge && HeldSeconds(utcNow) + 1e-9 >= spec.CastSeconds)
        {
            Hide();
        }
    }

    private void Hide()
    {
        Visible = false;
    }
}
