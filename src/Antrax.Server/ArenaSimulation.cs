using Antrax.Protocol;

namespace Antrax.Server;

/// <summary>
/// Server-owned shared map. Clients send WASD and mouse intent.
/// Positions, spawns, and who may stand on the map stay on the server.
/// </summary>
internal sealed partial class ArenaSimulation
{
    private readonly Dictionary<int, ArenaBody> _bodies = [];

    public void Clear()
    {
        _bodies.Clear();
        ClearAttacks();
        ClearBomb();
    }

    public void Remove(int playerId)
    {
        RemoveFromBomb(playerId);
        _bodies.Remove(playerId);
        _projectiles.RemoveAll(projectile => projectile.OwnerId == playerId);
        _pendingAttacks.RemoveAll(attack => attack.OwnerId == playerId);
    }

    /// <summary>
    /// A match disconnect is a death in the round. The bomb drops, a held plant
    /// or defuse is interrupted, and the body stays dead. Projectiles keep flying.
    /// </summary>
    public void MarkDisconnectDeath(int playerId)
    {
        RemoveFromBomb(playerId);
        if (!_bodies.TryGetValue(playerId, out var body))
        {
            return;
        }

        body.Alive = false;
        body.Health = 0;
        body.W = false;
        body.A = false;
        body.S = false;
        body.D = false;
    }

    public void TakeOffMap(int playerId)
    {
        RemoveFromBomb(playerId);
        if (_bodies.TryGetValue(playerId, out var body))
        {
            body.OnMap = false;
            body.W = false;
            body.A = false;
            body.S = false;
            body.D = false;
        }
    }

    public void MarkWaiting(int playerId)
    {
        _bodies[playerId] = new ArenaBody();
    }

    public void PlacePlayingPlayers(IReadOnlyList<(int PlayerId, string Side)> playing)
    {
        var keep = playing.Select(player => player.PlayerId).ToHashSet();
        foreach (var playerId in _bodies.Keys.Where(id => !keep.Contains(id)).ToArray())
        {
            _bodies.Remove(playerId);
        }

        foreach (var side in new[] { LobbySides.Conquer, LobbySides.Protect })
        {
            var ids = playing
                .Where(player => player.Side == side)
                .Select(player => player.PlayerId)
                .OrderBy(id => id)
                .ToArray();
            for (var slot = 0; slot < ids.Length; slot++)
            {
                var body = GetOrAdd(ids[slot]);
                body.OnMap = true;
                body.Side = side;
                body.FacingX = side == LobbySides.Protect ? -1 : 1;
                body.FacingY = 0;
                body.X = ArenaMap.SpawnXForSide(side);
                body.Y = ArenaMap.SlotY[Math.Min(slot, ArenaMap.SlotY.Length - 1)];
                body.AimX = body.X;
                body.AimY = body.Y;
                body.W = false;
                body.A = false;
                body.S = false;
                body.D = false;
            }
        }
    }

    public bool TrySetMove(int playerId, bool w, bool a, bool s, bool d, string phase, out string error)
    {
        if (!_bodies.TryGetValue(playerId, out var body) || !body.OnMap)
        {
            error = "cannot play until the next round";
            return false;
        }

        if (!MatchPhases.AllowsMovement(phase))
        {
            error = "cannot move in this phase";
            return false;
        }

        if (phase == MatchPhases.RoundLive && !body.Alive)
        {
            error = "cannot move while dead";
            return false;
        }

        body.W = w;
        body.A = a;
        body.S = s;
        body.D = d;
        if (IsMoving(body))
        {
            InterruptBombAction(playerId);
        }

        error = "";
        return true;
    }

    public bool TrySetAim(int playerId, double aimX, double aimY, string phase, out string error)
    {
        if (!_bodies.TryGetValue(playerId, out var body) || !body.OnMap)
        {
            error = "cannot play until the next round";
            return false;
        }

        if (!MatchPhases.AllowsMovement(phase))
        {
            error = "cannot aim in this phase";
            return false;
        }

        if (phase == MatchPhases.RoundLive && !body.Alive)
        {
            error = "cannot aim while dead";
            return false;
        }

        if (!double.IsFinite(aimX) || !double.IsFinite(aimY))
        {
            error = "aim must be a finite mouse point";
            return false;
        }

        body.AimX = aimX;
        body.AimY = aimY;
        UpdateFacing(body);
        error = "";
        return true;
    }

    public void Tick(double deltaSeconds, string phase)
    {
        if (!MatchPhases.AllowsMovement(phase) || deltaSeconds <= 0)
        {
            return;
        }

        foreach (var body in _bodies.Values)
        {
            if (!body.OnMap || (phase == MatchPhases.RoundLive && !body.Alive))
            {
                continue;
            }

            if (body.BlocksMove(_now))
            {
                continue;
            }

            var step = (Characters.SpeedFor(body.Character?.Id) + body.Loadout.Speed) * body.MoveScale(_now) * deltaSeconds;

            var (dx, dy) = ArenaMap.ScreenRelativeMove(body.W, body.A, body.S, body.D);
            if (dx == 0 && dy == 0)
            {
                continue;
            }

            var nextX = body.X + (dx * step);
            var nextY = body.Y + (dy * step);
            var resolved = ArenaMap.ResolveMove(body.X, body.Y, nextX, nextY);
            body.X = resolved.X;
            body.Y = resolved.Y;
        }
    }

    public List<SessionPlayer> Snapshot(IReadOnlyDictionary<int, string> names)
    {
        return _bodies
            .Select(pair =>
            {
                names.TryGetValue(pair.Key, out var name);
                var body = pair.Value;
                return new SessionPlayer
                {
                    PlayerId = pair.Key,
                    Name = name,
                    OnMap = body.OnMap,
                    X = body.OnMap ? body.X : null,
                    Y = body.OnMap ? body.Y : null,
                    AimX = body.OnMap ? body.AimX : null,
                    AimY = body.OnMap ? body.AimY : null,
                    Character = body.Character?.Id,
                    Health = body.OnMap && body.Character is not null ? body.Health : null,
                    MaxHealth = body.OnMap && body.Character is not null ? body.Character.Health + body.Loadout.Health : null,
                    Alive = body.OnMap ? body.Alive : null,
                    Cooldown = body.OnMap && body.Character is not null ? CooldownLeft(body) : null,
                    AttackCount = body.OnMap && body.Character is not null ? body.AttackCount : null,
                    SkillRmb = body.OnMap && body.Character is not null ? SkillCooldownLeft(body, "rmb") : null,
                    SkillQ = body.OnMap && body.Character is not null ? SkillCooldownLeft(body, "q") : null,
                    SkillE = body.OnMap && body.Character is not null ? SkillCooldownLeft(body, "e") : null,
                    SkillSpace = body.OnMap && body.Character is not null ? SkillCooldownLeft(body, "space") : null,
                    SkillF = body.OnMap && body.Character is not null ? SkillCooldownLeft(body, "f") : null,
                    Charges = body.OnMap && body.Character is not null ? body.Charges : null,
                    Shield = body.OnMap && body.Character is not null ? body.Shield : null,
                };
            })
            .OrderBy(player => player.PlayerId)
            .ToList();
    }

    private ArenaBody GetOrAdd(int playerId)
    {
        if (_bodies.TryGetValue(playerId, out var body))
        {
            return body;
        }

        body = new ArenaBody();
        _bodies[playerId] = body;
        return body;
    }

    private sealed class ArenaBody
    {
        public bool OnMap { get; set; }

        public double X { get; set; }

        public double Y { get; set; }

        public double AimX { get; set; }

        public double AimY { get; set; }

        public bool W { get; set; }

        public bool A { get; set; }

        public bool S { get; set; }

        public bool D { get; set; }

        public string Side { get; set; } = "";

        public Character? Character { get; set; }

        public int Health { get; set; }

        public bool Alive { get; set; } = true;

        public DateTime ReadyAt { get; set; }

        public int AttackCount { get; set; }

        public double FacingX { get; set; } = 1;

        public double FacingY { get; set; }

        public ItemLoadout Loadout { get; set; } = ItemLoadout.Empty;

        public Dictionary<string, DateTime> SkillReadyAt { get; } = new(StringComparer.Ordinal);

        public int Charges { get; set; }

        public int Shield { get; set; }

        public DateTime ShieldUntil { get; set; }

        public DateTime StunUntil { get; set; }

        public DateTime RootUntil { get; set; }

        public DateTime SnareUntil { get; set; }

        public double SnareScale { get; set; } = 1;

        public DateTime ImmaterialUntil { get; set; }

        public DateTime JumpUntil { get; set; }

        public DateTime BulwarkUntil { get; set; }

        public DateTime IgniteUntil { get; set; }

        public DateTime IgniteStarted { get; set; }

        public int IgniteTicksDone { get; set; }

        public int? IgniteOwnerId { get; set; }

        public DateTime MarkUntil { get; set; }

        public int? MarkOwnerId { get; set; }

        public CastState? Cast { get; set; }

        public DashState? Dash { get; set; }

        public JumpState? Jump { get; set; }

        public PullState? Pull { get; set; }

        public bool BlocksMove(DateTime now)
        {
            return now < StunUntil
                || now < RootUntil
                || Dash is not null
                || Jump is not null
                || Pull is not null
                || Cast is { LocksMove: true };
        }

        public double MoveScale(DateTime now)
        {
            return now < SnareUntil ? SnareScale : 1;
        }

        public bool Untargetable(DateTime now)
        {
            return now < ImmaterialUntil || now < JumpUntil;
        }

        public void ClearSkillEffects()
        {
            Shield = 0;
            ShieldUntil = DateTime.MinValue;
            StunUntil = DateTime.MinValue;
            RootUntil = DateTime.MinValue;
            SnareUntil = DateTime.MinValue;
            SnareScale = 1;
            ImmaterialUntil = DateTime.MinValue;
            JumpUntil = DateTime.MinValue;
            BulwarkUntil = DateTime.MinValue;
            IgniteUntil = DateTime.MinValue;
            IgniteStarted = DateTime.MinValue;
            IgniteTicksDone = 0;
            IgniteOwnerId = null;
            MarkUntil = DateTime.MinValue;
            MarkOwnerId = null;
            Cast = null;
            Dash = null;
            Jump = null;
            Pull = null;
        }

        public void ResetSkills()
        {
            SkillReadyAt.Clear();
            Charges = 0;
            ClearSkillEffects();
        }
    }
}
