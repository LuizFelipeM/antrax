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
        body.Health = MaxHealth(body);
    }

    public void SetLoadout(int playerId, ItemLoadout loadout)
    {
        GetOrAdd(playerId).Loadout = loadout;
    }

    public ItemLoadout LoadoutOf(int playerId)
    {
        return _bodies.TryGetValue(playerId, out var body) ? body.Loadout : ItemLoadout.Empty;
    }

    public void StartRound(DateTime utcNow)
    {
        AdvanceClock(utcNow);
        ClearAttacks();
        _deaths.Clear();
        _roundDeaths.Clear();
        _damageByVictim.Clear();
        foreach (var body in _bodies.Values)
        {
            body.Alive = true;
            body.Health = MaxHealth(body);
            body.ReadyAt = DateTime.MinValue;
            body.AttackCount = 0;
        }
    }

    public void ClearAttacks()
    {
        _projectiles.Clear();
        _pendingAttacks.Clear();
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

        if (utcNow < body.ReadyAt)
        {
            error = "attack on cooldown";
            return false;
        }

        if (aimX is not null)
        {
            body.AimX = aimX.Value;
            body.AimY = aimY!.Value;
        }

        UpdateFacing(body);
        body.ReadyAt = utcNow.AddSeconds(EconomyMath.CooldownSeconds(body.Character.CooldownSeconds, body.Loadout.BasicCooldownReduction));
        body.AttackCount++;
        InterruptBombAction(playerId);
        AdvanceClock(utcNow);
        _pendingAttacks.Add(new PendingAttack(
            playerId,
            body.Side,
            body.Character,
            body.X,
            body.Y,
            body.FacingX,
            body.FacingY,
            body.Character.Damage + body.Loadout.BasicAttackDamage,
            body.Character.RangeMeters + body.Loadout.Range));
        error = "";
        return true;
    }

    public IReadOnlyList<CombatDeath> DeathsThisTick => _deaths;

    public IReadOnlyList<CombatDeath> RoundDeaths => _roundDeaths;

    public void TickCombat(double deltaSeconds, DateTime utcNow)
    {
        AdvanceClock(utcNow);
        _deaths.Clear();
        var damage = new Dictionary<int, Dictionary<int, int>>();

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
            _projectiles.Add(new Projectile
            {
                Id = ++_nextProjectileId,
                OwnerId = attack.OwnerId,
                Side = attack.Side,
                Character = attack.Character,
                LaunchX = owner.X,
                LaunchY = owner.Y,
                X = owner.X,
                Y = owner.Y,
                DirX = attack.DirX,
                DirY = attack.DirY,
                Damage = attack.Damage,
                RangeMeters = attack.RangeMeters,
            });
        }

        _pendingAttacks.Clear();

        foreach (var (targetId, hits) in damage)
        {
            var target = _bodies[targetId];
            var log = DamageLog(targetId);
            foreach (var (attackerId, dealt) in hits)
            {
                var amount = EconomyMath.DamageTaken(dealt, target.Loadout.DefenseBasic);
                target.Health = Math.Max(0, target.Health - amount);
                log[attackerId] = log.GetValueOrDefault(attackerId) + dealt;
            }

            if (target.Health == 0)
            {
                target.Alive = false;
                target.W = false;
                target.A = false;
                target.S = false;
                target.D = false;
                InterruptBombAction(targetId);
                if (_carrierId == targetId)
                {
                    DropBomb();
                }

                var death = KillCredit(targetId, hits);
                _deaths.Add(death);
                _roundDeaths.Add(death);
                _damageByVictim.Remove(targetId);
            }
        }
    }

    public bool AnyAlive(string side)
    {
        return _bodies.Values.Any(body => body.OnMap && body.Alive && body.Side == side);
    }

    public bool IsAlive(int playerId)
    {
        return _bodies.TryGetValue(playerId, out var body) && body.OnMap && body.Alive;
    }

    public bool IsDead(int playerId)
    {
        return _bodies.TryGetValue(playerId, out var body) && body.OnMap && !body.Alive;
    }

    public List<ProjectileState> ProjectileSnapshot()
    {
        return _projectiles
            .Select(projectile => new ProjectileState
            {
                ProjectileId = projectile.Id,
                OwnerId = projectile.OwnerId,
                Character = projectile.Character.Id,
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

    private static void AddDamage(Dictionary<int, Dictionary<int, int>> damage, int targetId, int attackerId, int amount)
    {
        if (!damage.TryGetValue(targetId, out var hits))
        {
            hits = [];
            damage[targetId] = hits;
        }

        hits[attackerId] = hits.GetValueOrDefault(attackerId) + amount;
    }

    private Dictionary<int, int> DamageLog(int victimId)
    {
        if (!_damageByVictim.TryGetValue(victimId, out var log))
        {
            log = [];
            _damageByVictim[victimId] = log;
        }

        return log;
    }

    private CombatDeath KillCredit(int victimId, Dictionary<int, int> killingHits)
    {
        var killer = killingHits
            .OrderByDescending(pair => pair.Value)
            .ThenBy(pair => pair.Key)
            .Select(pair => pair.Key)
            .First();
        var assists = DamageLog(victimId).Keys.Where(id => id != killer).OrderBy(id => id).ToArray();
        return new CombatDeath(victimId, killer, assists);
    }

    private static int MaxHealth(ArenaBody body)
    {
        return (body.Character?.Health ?? 0) + body.Loadout.Health;
    }

    private IEnumerable<KeyValuePair<int, ArenaBody>> Enemies(string side)
    {
        return _bodies.Where(pair => pair.Value.OnMap && pair.Value.Alive && pair.Value.Side != side);
    }

    private void SwingMelee(PendingAttack attack, Dictionary<int, Dictionary<int, int>> damage)
    {
        foreach (var (targetId, target) in Enemies(attack.Side))
        {
            if (CombatGeometry.InMeleeArc(
                    attack.X,
                    attack.Y,
                    attack.DirX,
                    attack.DirY,
                    attack.RangeMeters,
                    attack.Character.ArcDegrees,
                    target.X,
                    target.Y)
                && !CombatGeometry.CoverBetween(attack.X, attack.Y, target.X, target.Y))
            {
                AddDamage(damage, targetId, attack.OwnerId, attack.Damage);
            }
        }
    }

    private bool AdvanceProjectile(Projectile projectile, double deltaSeconds, Dictionary<int, Dictionary<int, int>> damage)
    {
        var character = projectile.Character;
        var step = Math.Min(
            character.ProjectileSpeedMetersPerSecond * deltaSeconds,
            projectile.RangeMeters - projectile.Traveled);
        var obstacle = CombatGeometry.ObstacleDistance(
            projectile.X,
            projectile.Y,
            projectile.DirX,
            projectile.DirY,
            step,
            character.ProjectileRadiusMeters,
            projectile.LaunchX,
            projectile.LaunchY);

        int? hitId = null;
        var hitAt = obstacle ?? step;
        foreach (var (targetId, target) in Enemies(projectile.Side))
        {
            var entry = CombatGeometry.CircleDistance(
                projectile.X,
                projectile.Y,
                projectile.DirX,
                projectile.DirY,
                step,
                target.X,
                target.Y,
                character.ProjectileRadiusMeters + Characters.HitboxRadiusMeters);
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
            AddDamage(damage, hitId.Value, projectile.OwnerId, projectile.Damage);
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

    private readonly Dictionary<int, Dictionary<int, int>> _damageByVictim = [];
    private readonly List<CombatDeath> _deaths = [];
    private readonly List<CombatDeath> _roundDeaths = [];

    private sealed record PendingAttack(
        int OwnerId,
        string Side,
        Character Character,
        double X,
        double Y,
        double DirX,
        double DirY,
        int Damage,
        double RangeMeters);

    private sealed class Projectile
    {
        public required int Id { get; init; }

        public required int OwnerId { get; init; }

        public required string Side { get; init; }

        public required Character Character { get; init; }

        public required double LaunchX { get; init; }

        public required double LaunchY { get; init; }

        public required double DirX { get; init; }

        public required double DirY { get; init; }

        public double X { get; set; }

        public double Y { get; set; }

        public double Traveled { get; set; }

        public bool Spent { get; set; }

        public int Damage { get; init; }

        public double RangeMeters { get; init; }
    }
}
