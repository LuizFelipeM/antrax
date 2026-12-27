using Antrax.Protocol;

namespace Antrax.Server;

/// <summary>
/// Server-owned shared map. Clients send WASD and mouse intent.
/// Positions, spawns, and who may stand on the map stay on the server.
/// </summary>
internal sealed class ArenaSimulation
{
    private readonly Dictionary<int, ArenaBody> _bodies = [];

    public void Clear()
    {
        _bodies.Clear();
    }

    public void Remove(int playerId)
    {
        _bodies.Remove(playerId);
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

        body.W = w;
        body.A = a;
        body.S = s;
        body.D = d;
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

        if (!double.IsFinite(aimX) || !double.IsFinite(aimY))
        {
            error = "aim must be a finite mouse point";
            return false;
        }

        body.AimX = aimX;
        body.AimY = aimY;
        error = "";
        return true;
    }

    public void Tick(double deltaSeconds, string phase)
    {
        if (!MatchPhases.AllowsMovement(phase) || deltaSeconds <= 0)
        {
            return;
        }

        var step = ArenaMap.TemporaryMoveSpeedMetersPerSecond * deltaSeconds;
        foreach (var body in _bodies.Values)
        {
            if (!body.OnMap)
            {
                continue;
            }

            var dx = 0d;
            var dy = 0d;
            if (body.W)
            {
                dy += 1;
            }

            if (body.S)
            {
                dy -= 1;
            }

            if (body.A)
            {
                dx -= 1;
            }

            if (body.D)
            {
                dx += 1;
            }

            if (dx == 0 && dy == 0)
            {
                continue;
            }

            var length = Math.Sqrt((dx * dx) + (dy * dy));
            var nextX = body.X + ((dx / length) * step);
            var nextY = body.Y + ((dy / length) * step);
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
    }
}
