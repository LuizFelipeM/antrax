using Antrax.Protocol;

namespace Antrax.Server;

/// <summary>
/// Server-owned health, attacks, and projectiles on the shared map.
/// Accepted attacks resolve on the next arena tick, after that tick's movement.
/// A projectile launches from the owner's center on that resolve tick. Range stays
/// measured from that launch point and does not follow the moving shooter.
/// Every hit on that tick applies together.
/// </summary>
internal sealed partial class ArenaSimulation
{
    private readonly List<Projectile> _projectiles = [];
    private readonly List<PendingAttack> _pendingAttacks = [];
    private int _nextProjectileId;
    private DateTime _now = DateTime.UtcNow;

    public Character? CharacterOf(int playerId)
    {
        return _bodies.TryGetValue(playerId, out var body) ? body.Character : null;
    }

    public void SetCharacter(int playerId, Character character)
    {
        var body = GetOrAdd(playerId);
        body.Character = character;
        body.Health = character.Health;
    }

    public void StartRound(DateTime utcNow)
    {
        AdvanceClock(utcNow);
        ClearAttacks();
        foreach (var body in _bodies.Values)
        {
            body.Alive = true;
            body.Health = body.Character?.Health ?? 0;
            body.ReadyAt = DateTime.MinValue;
            body.AttackCount = 0;
            body.ResetSkills();
        }

        ClearSkillWorld();
    }

    public void ClearAttacks()
    {
        _projectiles.Clear();
        _pendingAttacks.Clear();
        ClearSkillWorld();
    }

    public bool TryAttack(int playerId, double? aimX, double? aimY, string phase, DateTime utcNow, out string error)
    {
        if (!MatchPhases.AllowsFighting(phase))
        {
            error = "cannot fight in this phase";
            return false;
        }

        if (!_bodies.TryGetValue(playerId, out var body) || !body.OnMap || body.Character is null)
        {
            error = "cannot play until the next round";
            return false;
        }

        if (!body.Alive)
        {
            error = "cannot fight while dead";
            return false;
        }

        if ((aimX is null) != (aimY is null))
        {
            error = "attack aim requires aimX and aimY";
            return false;
        }

        if (aimX is not null && (!double.IsFinite(aimX.Value) || !double.IsFinite(aimY!.Value)))
        {
            error = "aim must be a finite mouse point";
            return false;
        }

        AdvanceClock(utcNow);
        if (_now < body.ReadyAt)
        {
            error = "attack on cooldown";
            return false;
        }

        if (_now < body.StunUntil)
        {
            error = "cannot fight while stunned";
            return false;
        }

        if (aimX is not null)
        {
            body.AimX = aimX.Value;
            body.AimY = aimY!.Value;
        }

        UpdateFacing(body);
        body.ReadyAt = _now.AddSeconds(body.Character.CooldownSeconds);
        body.AttackCount++;
        InterruptBombAction(playerId);
        _pendingAttacks.Add(new PendingAttack(playerId, body.Side, body.Character, body.X, body.Y, body.FacingX, body.FacingY));
        error = "";
        return true;
    }

    public void TickCombat(double deltaSeconds, DateTime utcNow)
    {
        AdvanceClock(utcNow);
        var damage = new Dictionary<int, int>();
        TickSkills(deltaSeconds, damage);

        for (var i = _projectiles.Count - 1; i >= 0; i--)
        {
            var projectile = _projectiles[i];
            if (projectile.Spent)
            {
                // The finishing tick already published this pose. Drop it on the next snapshot.
                _projectiles.RemoveAt(i);
                continue;
            }

            if (!AdvanceProjectile(projectile, deltaSeconds, damage))
            {
                projectile.Spent = true;
            }
        }

        foreach (var attack in _pendingAttacks)
        {
            if (attack.Character.Attack == AttackKind.Melee)
            {
                SwingMelee(attack, damage);
                continue;
            }

            if (!_bodies.TryGetValue(attack.OwnerId, out var owner) || !owner.OnMap)
            {
                continue;
            }

            // Launch from the pose after this tick's movement, not from accept time.
            _projectiles.Add(BasicProjectile(attack, owner));
        }

        _pendingAttacks.Clear();

        ApplyQueuedDamage(damage);
        TickDots();
    }

    public bool AnyAlive(string side)
    {
        return _bodies.Values.Any(body => body.OnMap && body.Alive && body.Side == side);
    }

    public List<ProjectileState> ProjectileSnapshot()
    {
        return _projectiles
            .Select(projectile => new ProjectileState
            {
                ProjectileId = projectile.Id,
                OwnerId = projectile.OwnerId,
                Character = projectile.CharacterId,
                X = projectile.X,
                Y = projectile.Y,
            })
            .ToList();
    }

    private static void UpdateFacing(ArenaBody body)
    {
        var dx = body.AimX - body.X;
        var dy = body.AimY - body.Y;
        var scale = Math.Max(Math.Abs(dx), Math.Abs(dy));
        if (!double.IsFinite(scale) || scale < 1e-6)
        {
            return;
        }

        dx /= scale;
        dy /= scale;
        var length = Math.Sqrt((dx * dx) + (dy * dy));
        body.FacingX = dx / length;
        body.FacingY = dy / length;
    }

    private static void AddDamage(Dictionary<int, int> damage, int targetId, int amount)
    {
        damage[targetId] = damage.GetValueOrDefault(targetId) + amount;
    }

    private IEnumerable<KeyValuePair<int, ArenaBody>> Enemies(string side)
    {
        return _bodies.Where(pair => pair.Value.OnMap && pair.Value.Alive && pair.Value.Side != side);
    }

    private void SwingMelee(PendingAttack attack, Dictionary<int, int> damage)
    {
        foreach (var (targetId, target) in Enemies(attack.Side))
        {
            if (CombatGeometry.InMeleeArc(
                    attack.X,
                    attack.Y,
                    attack.DirX,
                    attack.DirY,
                    attack.Character.RangeMeters,
                    attack.Character.ArcDegrees,
                    target.X,
                    target.Y)
                && !CombatGeometry.CoverBetween(attack.X, attack.Y, target.X, target.Y)
                && !target.Untargetable(_now))
            {
                if (TryBulwarkMelee(attack, targetId, target))
                {
                    continue;
                }

                AddDamage(damage, targetId, attack.Character.Damage);
                OnBasicHit(attack.OwnerId, targetId);
            }
        }
    }

    private bool AdvanceProjectile(Projectile projectile, double deltaSeconds, Dictionary<int, int> damage)
    {
        var step = Math.Min(
            projectile.Speed * deltaSeconds,
            projectile.RangeMeters - projectile.Traveled);
        var obstacle = CombatGeometry.ObstacleDistance(
            projectile.X,
            projectile.Y,
            projectile.DirX,
            projectile.DirY,
            step,
            projectile.Radius,
            projectile.LaunchX,
            projectile.LaunchY);

        int? hitId = null;
        var hitAt = obstacle ?? step;
        foreach (var (targetId, target) in Enemies(projectile.Side))
        {
            if (target.Untargetable(_now))
            {
                continue;
            }

            var entry = CombatGeometry.CircleDistance(
                projectile.X,
                projectile.Y,
                projectile.DirX,
                projectile.DirY,
                step,
                target.X,
                target.Y,
                projectile.Radius + Characters.HitboxRadiusMeters);
            if (entry is null || entry > hitAt || (obstacle is not null && entry >= obstacle))
            {
                continue;
            }

            hitAt = entry.Value;
            hitId = targetId;
        }

        if (hitId is not null)
        {
            MoveProjectile(projectile, hitAt);
            if (TryBulwarkProjectile(projectile, hitId.Value))
            {
                return true;
            }

            OnProjectileHit(projectile, hitId.Value, damage);
            return false;
        }

        if (obstacle is not null)
        {
            MoveProjectile(projectile, obstacle.Value);
            return false;
        }

        MoveProjectile(projectile, step);
        return projectile.Traveled < projectile.RangeMeters - 1e-9;
    }

    private static void MoveProjectile(Projectile projectile, double distance)
    {
        projectile.X += projectile.DirX * distance;
        projectile.Y += projectile.DirY * distance;
        projectile.Traveled += distance;
    }

    private void AdvanceClock(DateTime utcNow)
    {
        // A tick can sample the clock before it takes the session lock.
        if (utcNow > _now)
        {
            _now = utcNow;
        }
    }

    private double CooldownLeft(ArenaBody body)
    {
        return Math.Max(0, (body.ReadyAt - _now).TotalSeconds);
    }

    private sealed record PendingAttack(
        int OwnerId,
        string Side,
        Character Character,
        double X,
        double Y,
        double DirX,
        double DirY);

    private sealed class Projectile
    {
        public required int Id { get; init; }

        public required int OwnerId { get; set; }

        public required string Side { get; set; }

        public required string CharacterId { get; init; }

        public required double LaunchX { get; set; }

        public required double LaunchY { get; set; }

        public required double DirX { get; set; }

        public required double DirY { get; set; }

        public double X { get; set; }

        public double Y { get; set; }

        public double Traveled { get; set; }

        public bool Spent { get; set; }

        public double Speed { get; init; }

        public double RangeMeters { get; init; }

        public double Radius { get; init; }

        public int Damage { get; set; }

        public string Kind { get; init; } = "basic";

        public bool ConsumeMark { get; init; }

        public bool ApplyIgnite { get; init; }

        public double KnockbackMeters { get; init; }

        public bool Pull { get; init; }

        public int WallDamage { get; init; }

        public double StunSeconds { get; init; }
    }
}
