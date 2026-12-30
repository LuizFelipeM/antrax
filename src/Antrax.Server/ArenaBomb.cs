using Antrax.Protocol;

namespace Antrax.Server;

/// <summary>
/// Server-owned bomb on the shared map. Clients send throw, plant, and defuse intent.
/// Plant, defuse, and secure run on the phase clock. The throw flight runs in real time with movement.
/// </summary>
internal sealed partial class ArenaSimulation
{
    private const double LandingClearanceMeters = 0.01;

    private string _bombState = BombStates.None;
    private double _bombX;
    private double _bombY;
    private int? _carrierId;
    private BombSite? _site;
    private DateTime _secureEndsAt;
    private DateTime _bombNow;
    private BombHold? _hold;
    private readonly HashSet<int> _heldKeys = [];

    private double _throwFromX;
    private double _throwFromY;
    private double _throwDirX;
    private double _throwDirY;
    private double _throwLength;
    private double _throwTraveled;
    private int? _throwerId;
    private DateTime _throwerLockedUntil;

    public bool BombPlanted => _bombState == BombStates.Planted;

    public int LastPlanterId { get; private set; }

    public int LastDefuserId { get; private set; }

    public void SpawnBomb(DateTime phaseNow)
    {
        ClearBomb();
        LastPlanterId = 0;
        LastDefuserId = 0;
        _bombNow = phaseNow;
        _bombState = BombStates.Floor;
        _bombX = BombRules.SpawnX;
        _bombY = BombRules.SpawnY;
    }

    public void ClearBomb()
    {
        _bombState = BombStates.None;
        _carrierId = null;
        _site = null;
        _hold = null;
        _heldKeys.Clear();
        _throwerId = null;
    }

    public bool TryThrowBomb(int playerId, string phase, DateTime utcNow, out string error)
    {
        if (!TryBombActor(playerId, phase, out var body, out error))
        {
            return false;
        }

        if (_carrierId != playerId)
        {
            error = "only the carrier can throw the bomb";
            return false;
        }

        InterruptBombAction(playerId);
        AdvanceClock(utcNow);
        _carrierId = null;
        _throwerId = playerId;
        _bombX = body.X;
        _bombY = body.Y;
        _throwFromX = body.X;
        _throwFromY = body.Y;
        _throwTraveled = 0;
        _throwLength = ThrowLength(body, out _throwDirX, out _throwDirY);
        if (_throwLength <= 0)
        {
            LandBomb();
        }
        else
        {
            _bombState = BombStates.Thrown;
        }

        error = "";
        return true;
    }

    public bool TryHoldBomb(int playerId, string action, bool? held, string phase, DateTime phaseNow, out string error)
    {
        if (held is null)
        {
            error = "bomb hold requires held";
            return false;
        }

        if (phase != MatchPhases.RoundLive || _bombState == BombStates.None)
        {
            error = "cannot use the bomb in this phase";
            return false;
        }

        if (!held.Value)
        {
            if (_hold?.PlayerId == playerId && _hold.Action != action)
            {
                error = $"not holding {action}";
                return false;
            }

            _heldKeys.Remove(playerId);
            InterruptBombAction(playerId);

            error = "";
            return true;
        }

        if (!TryBombActor(playerId, phase, out var body, out error))
        {
            return false;
        }

        if (_heldKeys.Contains(playerId))
        {
            if (_hold?.PlayerId == playerId && _hold.Action == action)
            {
                error = "";
                return true;
            }

            error = "release before restarting";
            return false;
        }

        if (IsMoving(body))
        {
            error = "cannot plant or defuse while moving";
            return false;
        }

        BombSite? site;
        if (action == BombActions.Plant)
        {
            if (_carrierId != playerId)
            {
                error = "only the carrier can plant";
                return false;
            }

            site = BombRules.SiteAt(body.X, body.Y);
            if (site is null)
            {
                error = "not on a bomb site";
                return false;
            }
        }
        else
        {
            if (body.Side != LobbySides.Protect)
            {
                error = "only protect can defuse";
                return false;
            }

            if (_bombState != BombStates.Planted)
            {
                error = "bomb is not planted";
                return false;
            }

            if (!BombRules.InReach(body.X, body.Y, _bombX, _bombY, BombRules.DefuseRangeMeters))
            {
                error = "too far from the bomb";
                return false;
            }

            if (_hold is not null)
            {
                error = "someone is already defusing";
                return false;
            }

            site = _site;
        }

        AdvanceBombClock(phaseNow);
        _heldKeys.Add(playerId);
        _hold = new BombHold(playerId, action, site!, body.X, body.Y, _bombNow);
        error = "";
        return true;
    }

    /// <summary>
    /// Resets the plant or defuse this player is holding. Returns true when one was interrupted.
    /// Crowd-control effects and skills with an effect call this once they exist.
    /// </summary>
    public bool InterruptBombAction(int playerId)
    {
        if (_hold?.PlayerId != playerId)
        {
            return false;
        }

        _hold = null;
        return true;
    }

    /// <summary>
    /// True when a plant in progress finishes at or before the given time.
    /// </summary>
    public bool PlantFinishesBy(DateTime deadline)
    {
        return _hold is { Action: BombActions.Plant } hold && hold.EndsAt <= deadline;
    }

    /// <summary>
    /// Advances the bomb after movement and combat on the same tick, so a death on this tick
    /// interrupts before a plant or defuse can finish. Returns the objective winner, if any.
    /// </summary>
    public string? TickBomb(double deltaSeconds, DateTime phaseNow, DateTime? roundEndsAt)
    {
        if (_bombState == BombStates.None)
        {
            return null;
        }

        AdvanceBombClock(phaseNow);
        var now = _bombNow;

        if (_carrierId is { } carrierId)
        {
            if (_bodies.TryGetValue(carrierId, out var carrier) && carrier.OnMap && carrier.Alive)
            {
                _bombX = carrier.X;
                _bombY = carrier.Y;
            }
            else
            {
                DropBomb();
            }
        }

        if (_bombState == BombStates.Thrown)
        {
            _throwTraveled = Math.Min(_throwLength, _throwTraveled + (BombRules.ThrowSpeedMetersPerSecond * deltaSeconds));
            _bombX = _throwFromX + (_throwDirX * _throwTraveled);
            _bombY = _throwFromY + (_throwDirY * _throwTraveled);
            if (_throwTraveled >= _throwLength)
            {
                LandBomb();
            }
        }

        if (_bombState == BombStates.Floor)
        {
            PickUpBomb();
        }

        if (_hold is { } hold && !StillHolding(hold))
        {
            _hold = null;
        }

        if (_hold is { Action: BombActions.Plant } plant && now >= plant.EndsAt)
        {
            if (roundEndsAt is null || plant.EndsAt <= roundEndsAt.Value)
            {
                _bombState = BombStates.Planted;
                _bombX = plant.X;
                _bombY = plant.Y;
                _carrierId = null;
                _site = plant.Site;
                _secureEndsAt = plant.EndsAt.AddMilliseconds(BombRules.SecureMilliseconds);
                _hold = null;
                _heldKeys.Remove(plant.PlayerId);
                LastPlanterId = plant.PlayerId;
            }
        }

        if (_bombState != BombStates.Planted)
        {
            return null;
        }

        if (_hold is { Action: BombActions.Defuse } defuse && now >= defuse.EndsAt && defuse.EndsAt < _secureEndsAt)
        {
            LastDefuserId = defuse.PlayerId;
            return LobbySides.Protect;
        }

        return now >= _secureEndsAt ? LobbySides.Conquer : null;
    }

    public ProtocolMessage BombSnapshot(DateTime phaseNow)
    {
        AdvanceBombClock(phaseNow);
        var message = new ProtocolMessage
        {
            Type = MessageTypes.Bomb,
            BombState = _bombState,
            BombAction = _hold?.Action ?? BombActions.None,
        };
        if (_bombState == BombStates.None)
        {
            return message;
        }

        message.X = _bombX;
        message.Y = _bombY;
        message.CarrierId = _carrierId;
        message.SiteId = (_site ?? _hold?.Site)?.Id;
        if (_hold is { } hold)
        {
            message.ActorId = hold.PlayerId;
            message.ProgressMs = (int)Math.Clamp((_bombNow - hold.StartedAt).TotalMilliseconds, 0, hold.DurationMs);
        }

        if (_bombState == BombStates.Planted)
        {
            message.SecureMs = (int)Math.Ceiling(Math.Clamp((_secureEndsAt - _bombNow).TotalMilliseconds, 0, BombRules.SecureMilliseconds));
        }

        return message;
    }

    private static bool IsMoving(ArenaBody body)
    {
        return body.W || body.A || body.S || body.D;
    }

    private static double ThrowLength(ArenaBody body, out double dirX, out double dirY)
    {
        dirX = 0;
        dirY = 0;
        var dx = body.AimX - body.X;
        var dy = body.AimY - body.Y;
        var scale = Math.Max(Math.Abs(dx), Math.Abs(dy));
        if (!double.IsFinite(scale) || scale < 1e-6)
        {
            return 0;
        }

        var nx = dx / scale;
        var ny = dy / scale;
        var unit = Math.Sqrt((nx * nx) + (ny * ny));
        dirX = nx / unit;
        dirY = ny / unit;
        var length = scale >= BombRules.ThrowRangeMeters
            ? BombRules.ThrowRangeMeters
            : Math.Min(BombRules.ThrowRangeMeters, unit * scale);

        var obstacle = CombatGeometry.ObstacleDistance(body.X, body.Y, dirX, dirY, length, 0, body.X, body.Y);
        if (obstacle is null)
        {
            return length;
        }

        return Math.Max(0, obstacle.Value - LandingClearanceMeters);
    }

    private bool TryBombActor(int playerId, string phase, out ArenaBody body, out string error)
    {
        body = null!;
        if (phase != MatchPhases.RoundLive || _bombState == BombStates.None)
        {
            error = "cannot use the bomb in this phase";
            return false;
        }

        if (!_bodies.TryGetValue(playerId, out var found) || !found.OnMap)
        {
            error = "cannot play until the next round";
            return false;
        }

        if (!found.Alive)
        {
            error = "cannot use the bomb while dead";
            return false;
        }

        body = found;
        error = "";
        return true;
    }

    private bool StillHolding(BombHold hold)
    {
        if (!_bodies.TryGetValue(hold.PlayerId, out var body) || !body.OnMap || !body.Alive || IsMoving(body))
        {
            return false;
        }

        if (body.X != hold.X || body.Y != hold.Y)
        {
            return false;
        }

        return hold.Action == BombActions.Plant
            ? _carrierId == hold.PlayerId && BombRules.SiteAt(body.X, body.Y) == hold.Site
            : BombRules.InReach(body.X, body.Y, _bombX, _bombY, BombRules.DefuseRangeMeters);
    }

    private void PickUpBomb()
    {
        int? best = null;
        var bestDistance = double.MaxValue;
        foreach (var (playerId, body) in _bodies)
        {
            if (!body.OnMap || !body.Alive || body.Side != LobbySides.Conquer)
            {
                continue;
            }

            if (playerId == _throwerId && _now < _throwerLockedUntil)
            {
                continue;
            }

            if (!BombRules.InReach(body.X, body.Y, _bombX, _bombY, BombRules.PickupRadiusMeters))
            {
                continue;
            }

            var distance = BombRules.Distance(body.X, body.Y, _bombX, _bombY);
            if (distance < bestDistance || (distance == bestDistance && playerId < best))
            {
                best = playerId;
                bestDistance = distance;
            }
        }

        if (best is { } id)
        {
            var carrier = _bodies[id];
            _carrierId = id;
            _bombState = BombStates.Carried;
            _bombX = carrier.X;
            _bombY = carrier.Y;
            _throwerId = null;
        }
    }

    private void LandBomb()
    {
        _bombState = BombStates.Floor;
        _throwerLockedUntil = _now.AddSeconds(BombRules.ThrowerRepickupSeconds);
    }

    private void DropBomb()
    {
        if (_carrierId is { } id)
        {
            if (_bodies.TryGetValue(id, out var carrier))
            {
                _bombX = carrier.X;
                _bombY = carrier.Y;
            }

            InterruptBombAction(id);
        }

        _carrierId = null;
        _bombState = BombStates.Floor;
    }

    private void RemoveFromBomb(int playerId)
    {
        if (_carrierId == playerId)
        {
            DropBomb();
        }

        InterruptBombAction(playerId);
        _heldKeys.Remove(playerId);
    }

    private void AdvanceBombClock(DateTime phaseNow)
    {
        if (phaseNow > _bombNow)
        {
            _bombNow = phaseNow;
        }
    }

    private sealed record BombHold(int PlayerId, string Action, BombSite Site, double X, double Y, DateTime StartedAt)
    {
        public int DurationMs => Action == BombActions.Plant ? BombRules.PlantMilliseconds : BombRules.DefuseMilliseconds;

        public DateTime EndsAt => StartedAt.AddMilliseconds(DurationMs);
    }
}
