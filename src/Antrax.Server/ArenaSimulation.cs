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

            if (BlocksMovement(body, _now))
            {
                continue;
            }

            var step = ComposedMoveSpeed(body, _now) * deltaSeconds;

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
                var player = FillArenaSnapshotCore(pair.Key, name, pair.Value);
                FillCombatSnapshot(player, pair.Value);
                FillSkillSnapshot(player, pair.Value);
                FillItemSnapshot(player, pair.Value);
                return player;
            })
            .OrderBy(player => player.PlayerId)
            .ToList();
    }

    /// <summary>
    /// Closed movement pipeline. Feature modules contribute through the named
    /// speed, block, and scale hooks. They do not rewrite this step.
    /// </summary>
    private static double ComposedMoveSpeed(ArenaBody body, DateTime now)
    {
        return (CharacterMoveSpeed(body) + ItemMoveSpeed(body)) * SkillMoveScale(body, now);
    }

    private static bool BlocksMovement(ArenaBody body, DateTime now)
    {
        return SkillBlocksMove(body, now);
    }

    private static double CharacterMoveSpeed(ArenaBody body)
    {
        return Characters.SpeedFor(body.Character?.Id);
    }

    private static double ItemMoveSpeed(ArenaBody body)
    {
        return body.Loadout.Speed;
    }

    private static double SkillMoveScale(ArenaBody body, DateTime now)
    {
        return body.MoveScale(now);
    }

    private static bool SkillBlocksMove(ArenaBody body, DateTime now)
    {
        return body.BlocksMove(now);
    }

    private static SessionPlayer FillArenaSnapshotCore(int playerId, string? name, ArenaBody body)
    {
        return new SessionPlayer
        {
            PlayerId = playerId,
            Name = name,
            OnMap = body.OnMap,
            X = body.OnMap ? body.X : null,
            Y = body.OnMap ? body.Y : null,
            AimX = body.OnMap ? body.AimX : null,
            AimY = body.OnMap ? body.AimY : null,
        };
    }

    private void FillCombatSnapshot(SessionPlayer player, ArenaBody body)
    {
        player.Character = body.Character?.Id;
        player.Health = body.OnMap && body.Character is not null ? body.Health : null;
        player.MaxHealth = body.OnMap && body.Character is not null ? body.Character.Health + body.Loadout.Health : null;
        player.Alive = body.OnMap ? body.Alive : null;
        player.Cooldown = body.OnMap && body.Character is not null ? CooldownLeft(body) : null;
        player.AttackCount = body.OnMap && body.Character is not null ? body.AttackCount : null;
    }

    /// <summary>
    /// Item ids stay on the store snapshot. This hook is the arena fill point
    /// for a later item field. Current match behavior leaves arena items unset.
    /// </summary>
    private static void FillItemSnapshot(SessionPlayer player, ArenaBody body)
    {
        _ = player;
        _ = body;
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
}
