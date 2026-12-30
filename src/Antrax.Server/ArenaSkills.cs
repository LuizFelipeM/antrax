using Antrax.Protocol;

namespace Antrax.Server;

/// <summary>
/// Server-owned skill casts, dashes, crowd control, and passives.
/// Energy is ignored. F ultimates will require energy later.
/// </summary>
internal sealed partial class ArenaSimulation
{
    private readonly List<GroundBurst> _bursts = [];
    private readonly List<RainZone> _rains = [];
    private readonly List<BearTrap> _traps = [];
    private readonly List<ScorchTrail> _trails = [];

    public bool TrySkill(int playerId, string? slot, double? aimX, double? aimY, bool? held, string phase, DateTime utcNow, out string error)
    {
        AdvanceClock(utcNow);
        if (slot is null || !Characters.SkillSlots.Contains(slot))
        {
            error = "unknown skill slot";
            InterruptBombAction(playerId);
            return false;
        }

        if (!MatchPhases.AllowsFighting(phase))
        {
            error = "cannot fight in this phase";
            InterruptBombAction(playerId);
            return false;
        }

        if (!_bodies.TryGetValue(playerId, out var body) || !body.OnMap || body.Character is null)
        {
            error = "cannot play until the next round";
            InterruptBombAction(playerId);
            return false;
        }

        if (!body.Alive)
        {
            error = "cannot fight while dead";
            InterruptBombAction(playerId);
            return false;
        }

        if ((aimX is null) != (aimY is null))
        {
            error = "skill aim requires aimX and aimY";
            InterruptBombAction(playerId);
            return false;
        }

        if (aimX is not null && (!double.IsFinite(aimX.Value) || !double.IsFinite(aimY!.Value)))
        {
            error = "aim must be a finite mouse point";
            InterruptBombAction(playerId);
            return false;
        }

        if (aimX is not null)
        {
            body.AimX = aimX.Value;
            body.AimY = aimY!.Value;
            UpdateFacing(body);
        }

        var characterId = body.Character.Id;
        if (characterId == "oryn" && slot == "f")
        {
            return TryDragonSlayer(playerId, body, held, utcNow, out error);
        }

        if (slot == "f" && held == false)
        {
            error = "";
            return true;
        }

        if (_now < body.SkillState.StunUntil)
        {
            error = "cannot fight while stunned";
            InterruptBombAction(playerId);
            return false;
        }

        var recast = CanRecast(body, slot);
        if (!recast && SkillCooldownLeft(body, slot) > 0)
        {
            error = "skill on cooldown";
            InterruptBombAction(playerId);
            return false;
        }

        if (body.SkillState.Cast is not null || body.SkillState.Dash is not null || body.SkillState.Jump is not null)
        {
            error = "skill already casting";
            InterruptBombAction(playerId);
            return false;
        }

        StartCast(playerId, body, slot, recast, utcNow);
        error = "";
        return true;
    }

    private void TickSkills(double deltaSeconds, Dictionary<int, int> damage)
    {
        foreach (var (playerId, body) in _bodies)
        {
            if (!body.OnMap || !body.Alive)
            {
                continue;
            }

            TickCast(playerId, body, deltaSeconds, damage);
            TickDash(playerId, body, deltaSeconds, damage);
            TickJump(playerId, body, deltaSeconds, damage);
            TickPull(body, deltaSeconds);
            if (_now >= body.SkillState.ShieldUntil)
            {
                body.SkillState.Shield = 0;
            }
        }

        TickBursts(damage);
        TickRains(deltaSeconds, damage);
        TickTraps();
        TickTrails(deltaSeconds, damage);
    }

    private void ClearSkillWorld()
    {
        _bursts.Clear();
        _rains.Clear();
        _traps.Clear();
        _trails.Clear();
    }

    private static double WithItemRange(ArenaBody body, double range)
    {
        return range + body.Loadout.Range;
    }

    private static double SkillCooldown(ArenaBody body, double seconds)
    {
        return EconomyMath.CooldownSeconds(seconds, body.Loadout.SkillCooldownReduction);
    }

    private static double SlotCooldown(ArenaBody body, string slot, double seconds)
    {
        return slot == "rmb"
            ? EconomyMath.CooldownSeconds(seconds, body.Loadout.BasicCooldownReduction)
            : SkillCooldown(body, seconds);
    }

    private static bool UsesBasicAttackStats(Projectile projectile)
    {
        return projectile.Kind == "basic" || projectile.BasicAttack;
    }

    private double SkillCooldownLeft(ArenaBody body, string slot)
    {
        if (!body.SkillState.SkillReadyAt.TryGetValue(slot, out var ready))
        {
            return 0;
        }

        return Math.Max(0, (ready - _now).TotalSeconds);
    }

    private void FillSkillSnapshot(SessionPlayer player, ArenaBody body)
    {
        player.SkillRmb = body.OnMap && body.Character is not null ? SkillCooldownLeft(body, "rmb") : null;
        player.SkillQ = body.OnMap && body.Character is not null ? SkillCooldownLeft(body, "q") : null;
        player.SkillE = body.OnMap && body.Character is not null ? SkillCooldownLeft(body, "e") : null;
        player.SkillSpace = body.OnMap && body.Character is not null ? SkillCooldownLeft(body, "space") : null;
        player.SkillF = body.OnMap && body.Character is not null ? SkillCooldownLeft(body, "f") : null;
        player.Charges = body.OnMap && body.Character is not null ? body.SkillState.Charges : null;
        player.Shield = body.OnMap && body.Character is not null ? body.SkillState.Shield : null;
    }

    private static bool CanRecast(ArenaBody body, string slot)
    {
        return body.Character?.Id == "oryn"
            && Skills.IsRecastSlot(body.Character.Id, slot)
            && body.SkillState.Charges >= PlaytestNumbers.Current.Passives.OrynMaxBowCharges;
    }

    private void StartCast(int playerId, ArenaBody body, string slot, bool recast, DateTime utcNow)
    {
        var skill = Skills.For(body.Character!.Id, slot);
        if (recast)
        {
            body.SkillState.Charges = 0;
        }
        else
        {
            body.SkillState.SkillReadyAt[slot] = _now.AddSeconds(SlotCooldown(body, slot, skill.CooldownSeconds));
        }

        InterruptBombAction(playerId);
        var point = ClampCastPoint(body, skill);
        body.SkillState.Cast = new CastState
        {
            Slot = slot,
            Remaining = skill.CastSeconds,
            ChannelLeft = skill.ChannelSeconds,
            BoltsLeft = skill.Bolts,
            LocksMove = skill.ChannelSeconds > 0,
            TargetX = point.X,
            TargetY = point.Y,
        };
        if (skill.CastSeconds <= 0)
        {
            FinishCast(playerId, body, new Dictionary<int, int>());
        }
    }

    private static (double X, double Y) ClampCastPoint(ArenaBody body, SkillNumbers skill)
    {
        var dx = body.AimX - body.X;
        var dy = body.AimY - body.Y;
        var distance = Math.Sqrt((dx * dx) + (dy * dy));
        var range = WithItemRange(body, skill.RangeMeters > 0 ? skill.RangeMeters : skill.DashMeters);
        if (distance <= range || distance < 1e-6)
        {
            return (body.AimX, body.AimY);
        }

        return (body.X + (dx / distance * range), body.Y + (dy / distance * range));
    }

    private void TickCast(int playerId, ArenaBody body, double deltaSeconds, Dictionary<int, int> damage)
    {
        if (body.SkillState.Cast is null)
        {
            return;
        }

        var interruptable = !(body.Character?.Id == "vexa" && body.SkillState.Cast.Slot == "f");
        if (interruptable && _now < body.SkillState.StunUntil)
        {
            body.SkillState.Cast = null;
            return;
        }

        if (body.SkillState.Cast.Slot == "f" && body.Character!.Id == "oryn")
        {
            body.SkillState.Cast.Charge += deltaSeconds;
            var dragon = Skills.For("oryn", "f");
            if (body.SkillState.Cast.Charge >= dragon.CastSeconds)
            {
                FireDragonSlayer(body, dragon, dragon.CastSeconds);
                body.SkillState.Cast = null;
            }

            return;
        }

        var skill = Skills.For(body.Character!.Id, body.SkillState.Cast.Slot);
        if (skill.ChannelSeconds > 0 && body.SkillState.Cast.BoltsLeft > 0)
        {
            body.SkillState.Cast.ChannelLeft -= deltaSeconds;
            var interval = skill.ChannelSeconds / Math.Max(1, skill.Bolts);
            var fired = skill.Bolts - body.SkillState.Cast.BoltsLeft;
            if (fired == 0 || body.SkillState.Cast.ChannelLeft <= skill.ChannelSeconds - ((fired + 1) * interval) + 1e-9)
            {
                FireSkillBolt(body, skill, PlaytestNumbers.Current.NeededDefaults.FireStormSpeedMetersPerSecond, ignite: true, mark: false, PlaytestNumbers.Current.NeededDefaults.FireStormKnockbackMeters, basicAttack: true);
                body.SkillState.Cast.BoltsLeft--;
            }
        }

        body.SkillState.Cast.Remaining -= deltaSeconds;
        if (body.SkillState.Cast.Remaining > 0)
        {
            return;
        }

        FinishCast(playerId, body, damage);
    }

    private void FinishCast(int playerId, ArenaBody body, Dictionary<int, int> damage)
    {
        var cast = body.SkillState.Cast;
        body.SkillState.Cast = null;
        if (cast is null || body.Character is null)
        {
            return;
        }

        var skill = Skills.For(body.Character.Id, cast.Slot);
        switch (body.Character.Id, cast.Slot)
        {
            case ("brakk", "rmb"):
                FireBloodSword(body, skill);
                break;
            case ("brakk", "q"):
                body.SkillState.BulwarkUntil = _now.AddSeconds(skill.DurationSeconds);
                break;
            case ("brakk", "e"):
                ApplyWarShout(body, skill);
                break;
            case ("brakk", "space"):
                StartDash(body, WithItemRange(body, skill.RangeMeters), grab: true, immaterial: false);
                break;
            case ("brakk", "f"):
                StartDash(body, WithItemRange(body, skill.RangeMeters), grab: true, immaterial: false, heroic: true);
                break;
            case ("vexa", "q"):
                _bursts.Add(new GroundBurst
                {
                    OwnerId = playerId,
                    Side = body.Side,
                    X = cast.TargetX,
                    Y = cast.TargetY,
                    Radius = skill.RadiusMeters,
                    Damage = skill.Damage,
                    StunSeconds = skill.StunSeconds,
                    ReadyAt = _now.AddSeconds(skill.DelaySeconds),
                });
                break;
            case ("vexa", "e"):
                StartDash(body, WithItemRange(body, skill.RangeMeters), grab: false, immaterial: true, molten: true);
                break;
            case ("vexa", "space"):
                StartJump(body, cast.TargetX, cast.TargetY, skill);
                break;
            case ("vexa", "f"):
                StartDash(body, WithItemRange(body, skill.RangeMeters), grab: false, immaterial: false, scorch: true);
                break;
            case ("oryn", "rmb"):
                FireSkillBolt(body, skill, PlaytestNumbers.Current.NeededDefaults.OrynSkillArrowSpeedMetersPerSecond, ignite: false, mark: true, knockback: 0, basicAttack: true);
                break;
            case ("oryn", "q"):
                _rains.Add(new RainZone
                {
                    OwnerId = playerId,
                    Side = body.Side,
                    X = cast.TargetX,
                    Y = cast.TargetY,
                    Radius = skill.RadiusMeters,
                    Damage = skill.Damage,
                    StartsAt = _now.AddSeconds(skill.DelaySeconds),
                    EndsAt = _now.AddSeconds(skill.DelaySeconds + skill.DurationSeconds),
                    SnarePercent = skill.SnarePercent,
                    SnareSeconds = skill.SnareSeconds,
                    First = true,
                });
                break;
            case ("oryn", "e"):
                PlaceTrap(playerId, body, cast, skill);
                break;
            case ("oryn", "space"):
                StartDash(body, WithItemRange(body, skill.DashMeters), grab: false, immaterial: true, blackArrow: true);
                break;
        }

        _ = damage;
    }

    private bool TryDragonSlayer(int playerId, ArenaBody body, bool? held, DateTime utcNow, out string error)
    {
        var skill = Skills.For("oryn", "f");
        if (held == true)
        {
            if (body.SkillState.Cast is { Slot: "f" })
            {
                error = "";
                return true;
            }

            if (_now < body.SkillState.StunUntil)
            {
                error = "cannot fight while stunned";
                InterruptBombAction(playerId);
                return false;
            }

            if (SkillCooldownLeft(body, "f") > 0)
            {
                error = "skill on cooldown";
                InterruptBombAction(playerId);
                return false;
            }

            body.SkillState.SkillReadyAt["f"] = _now.AddSeconds(SkillCooldown(body, skill.CooldownSeconds));
            InterruptBombAction(playerId);
            body.SkillState.Cast = new CastState { Slot = "f", Remaining = skill.CastSeconds, Charge = 0, LocksMove = true, TargetX = body.AimX, TargetY = body.AimY };
            error = "";
            return true;
        }

        if (body.SkillState.Cast is not { Slot: "f" } cast)
        {
            error = "";
            return true;
        }

        if (cast.Charge + 1e-9 < skill.MinCastSeconds)
        {
            error = "dragon slayer charge too short";
            InterruptBombAction(playerId);
            return false;
        }

        FireDragonSlayer(body, skill, cast.Charge);
        body.SkillState.Cast = null;
        error = "";
        return true;
    }

    private void FireDragonSlayer(ArenaBody body, SkillNumbers skill, double charge)
    {
        var span = Math.Max(0.001, skill.CastSeconds - skill.MinCastSeconds);
        var t = Math.Clamp((charge - skill.MinCastSeconds) / span, 0, 1);
        var damage = (int)Math.Round(skill.MinDamage + ((skill.MaxDamage - skill.MinDamage) * t));
        var range = WithItemRange(body, skill.MinRangeMeters + ((skill.RangeMeters - skill.MinRangeMeters) * t));
        _projectiles.Add(new Projectile
        {
            Id = ++_nextProjectileId,
            OwnerId = BodyId(body),
            Side = body.Side,
            CharacterId = body.Character!.Id,
            LaunchX = body.X,
            LaunchY = body.Y,
            X = body.X,
            Y = body.Y,
            DirX = body.FacingX,
            DirY = body.FacingY,
            Speed = PlaytestNumbers.Current.NeededDefaults.OrynSkillArrowSpeedMetersPerSecond,
            RangeMeters = range,
            Radius = skill.RadiusMeters,
            Damage = damage,
            Kind = "dragon",
            Pull = true,
            WallDamage = skill.WallDamage,
            StunSeconds = skill.StunSeconds,
        });
    }

    private void FireBloodSword(ArenaBody body, SkillNumbers skill)
    {
        var bonus = body.SkillState.Charges * PlaytestNumbers.Current.Passives.BrakkBloodSwordBonusPerCharge;
        body.SkillState.Charges = 0;
        _projectiles.Add(MakeBolt(body, skill, PlaytestNumbers.Current.NeededDefaults.BloodSwordSpeedMetersPerSecond, skill.Damage + bonus, "blood", basicAttack: true));
    }

    private void FireSkillBolt(ArenaBody body, SkillNumbers skill, double speed, bool ignite, bool mark, double knockback, bool basicAttack = false)
    {
        var bolt = MakeBolt(body, skill, speed, skill.Damage, "skill", basicAttack);
        bolt = new Projectile
        {
            Id = bolt.Id,
            OwnerId = bolt.OwnerId,
            Side = bolt.Side,
            CharacterId = bolt.CharacterId,
            LaunchX = bolt.LaunchX,
            LaunchY = bolt.LaunchY,
            X = bolt.X,
            Y = bolt.Y,
            DirX = bolt.DirX,
            DirY = bolt.DirY,
            Speed = bolt.Speed,
            RangeMeters = bolt.RangeMeters,
            Radius = bolt.Radius,
            Damage = bolt.Damage,
            Kind = bolt.Kind,
            BasicAttack = bolt.BasicAttack,
            ApplyIgnite = ignite,
            ConsumeMark = mark,
            KnockbackMeters = knockback,
        };
        _projectiles.Add(bolt);
    }

    private Projectile MakeBolt(ArenaBody body, SkillNumbers skill, double speed, int damage, string kind, bool basicAttack = false)
    {
        return new Projectile
        {
            Id = ++_nextProjectileId,
            OwnerId = BodyId(body),
            Side = body.Side,
            CharacterId = body.Character!.Id,
            LaunchX = body.X,
            LaunchY = body.Y,
            X = body.X,
            Y = body.Y,
            DirX = body.FacingX,
            DirY = body.FacingY,
            Speed = speed,
            RangeMeters = WithItemRange(body, skill.RangeMeters),
            Radius = skill.RadiusMeters,
            Damage = damage + (basicAttack ? body.Loadout.BasicAttackDamage : 0),
            Kind = kind,
            BasicAttack = basicAttack,
        };
    }

    private Projectile BasicProjectile(PendingAttack attack, ArenaBody owner)
    {
        var ignite = attack.Character.Id == "vexa";
        var mark = attack.Character.Id == "oryn";
        return new Projectile
        {
            Id = ++_nextProjectileId,
            OwnerId = attack.OwnerId,
            Side = attack.Side,
            CharacterId = attack.Character.Id,
            LaunchX = owner.X,
            LaunchY = owner.Y,
            X = owner.X,
            Y = owner.Y,
            DirX = attack.DirX,
            DirY = attack.DirY,
            Speed = attack.Character.ProjectileSpeedMetersPerSecond,
            RangeMeters = attack.Character.RangeMeters + owner.Loadout.Range,
            Radius = attack.Character.ProjectileRadiusMeters,
            Damage = attack.Character.Damage + owner.Loadout.BasicAttackDamage,
            Kind = "basic",
            BasicAttack = true,
            ApplyIgnite = ignite,
            ConsumeMark = mark,
        };
    }

    private void ApplyWarShout(ArenaBody caster, SkillNumbers skill)
    {
        foreach (var ally in _bodies.Values.Where(body => body.OnMap && body.Alive && body.Side == caster.Side))
        {
            var dx = ally.X - caster.X;
            var dy = ally.Y - caster.Y;
            if ((dx * dx) + (dy * dy) <= skill.RadiusMeters * skill.RadiusMeters)
            {
                ally.SkillState.Shield = skill.ShieldAmount;
                ally.SkillState.ShieldUntil = _now.AddSeconds(skill.ShieldSeconds);
            }
        }
    }

    private void StartDash(ArenaBody body, double range, bool grab, bool immaterial, bool heroic = false, bool molten = false, bool scorch = false, bool blackArrow = false)
    {
        body.SkillState.Dash = new DashState
        {
            DirX = blackArrow ? MoveDirX(body) : body.FacingX,
            DirY = blackArrow ? MoveDirY(body) : body.FacingY,
            Left = range,
            Grab = grab,
            Heroic = heroic,
            Molten = molten,
            Scorch = scorch,
            BlackArrow = blackArrow,
        };
        if (immaterial)
        {
            body.SkillState.ImmaterialUntil = _now.AddSeconds(range / PlaytestNumbers.Current.NeededDefaults.DashSpeedMetersPerSecond + 0.05);
        }

    }

    private void StartJump(ArenaBody body, double targetX, double targetY, SkillNumbers skill)
    {
        body.SkillState.Jump = new JumpState
        {
            FromX = body.X,
            FromY = body.Y,
            ToX = targetX,
            ToY = targetY,
            Left = skill.AirSeconds,
            Duration = skill.AirSeconds,
            Damage = skill.Damage,
            Radius = skill.RadiusMeters,
        };
        body.SkillState.JumpUntil = _now.AddSeconds(skill.AirSeconds);
    }

    private void TickDash(int playerId, ArenaBody body, double deltaSeconds, Dictionary<int, int> damage)
    {
        if (body.SkillState.Dash is null)
        {
            return;
        }

        var speed = DashSpeed(body.SkillState.Dash);
        var step = Math.Min(body.SkillState.Dash.Left, speed * deltaSeconds);
        var nextX = body.X + (body.SkillState.Dash.DirX * step);
        var nextY = body.Y + (body.SkillState.Dash.DirY * step);
        var resolved = ArenaMap.ResolveMove(body.X, body.Y, nextX, nextY);
        var hitWall = Distance(resolved.X, resolved.Y, nextX, nextY) > 0.02;
        body.X = resolved.X;
        body.Y = resolved.Y;
        body.SkillState.Dash.Left -= step;
        if (body.SkillState.Dash.GrabbedId is int carrying && _bodies.TryGetValue(carrying, out var carried) && carried.Alive)
        {
            PlaceGrabbedInFront(carried, body, body.SkillState.Dash.DirX, body.SkillState.Dash.DirY);
        }

        if (body.SkillState.Dash.Scorch)
        {
            AddTrailPoint(playerId, body);
        }

        var grabbed = TryGrab(playerId, body, damage);
        if (body.SkillState.Dash.Molten)
        {
            HitMolten(playerId, body);
        }

        if (body.SkillState.Dash.Scorch)
        {
            HitScorch(playerId, body, damage);
        }

        if (hitWall || body.SkillState.Dash.Left <= 1e-6 || grabbed && hitWall)
        {
            EndDash(playerId, body, hitWall, damage);
        }
    }

    private bool TryGrab(int playerId, ArenaBody body, Dictionary<int, int> damage)
    {
        if (body.SkillState.Dash is not { Grab: true } dash || dash.GrabbedId is not null)
        {
            return false;
        }

        foreach (var (targetId, target) in Enemies(body.Side))
        {
            if (target.Untargetable(_now))
            {
                continue;
            }

            if (Distance(body.X, body.Y, target.X, target.Y) <= Characters.HitboxRadiusMeters * 2 + 0.225)
            {
                dash.GrabbedId = targetId;
                if (dash.Heroic)
                {
                    ApplyDamageNow(targetId, playerId, Skills.For("brakk", "f").Damage, skill: true);
                    HeroicBurst(playerId, body, damage);
                    dash.HeroicBurstDone = true;
                    if (!target.Alive)
                    {
                        dash.GrabbedId = null;
                        dash.HeroicSecond = true;
                    }
                }

                return true;
            }
        }

        _ = playerId;
        return false;
    }

    private void EndDash(int playerId, ArenaBody body, bool hitWall, Dictionary<int, int> damage)
    {
        var dash = body.SkillState.Dash;
        body.SkillState.Dash = null;
        if (dash is null)
        {
            return;
        }

        if (dash.GrabbedId is int grabbed && _bodies.TryGetValue(grabbed, out var grabbedBody) && grabbedBody.Alive)
        {
            var desiredX = body.X + (dash.DirX * 1.35);
            var desiredY = body.Y + (dash.DirY * 1.35);
            var intoWall = ArenaMap.IsBodyBlocked(desiredX, desiredY) || hitWall;
            PlaceGrabbedInFront(grabbedBody, body, dash.DirX, dash.DirY);
            if (dash.Heroic && !dash.HeroicBurstDone && (intoWall || dash.Left <= 1e-6))
            {
                HeroicBurst(playerId, body, damage);
            }
            else if (intoWall)
            {
                ApplyDamageNow(grabbed, playerId, Skills.For("brakk", "space").WallDamage, skill: true);
                Stun(grabbed, Skills.For("brakk", "space").StunSeconds);
            }
            else
            {
                InterruptBombAction(grabbed);
            }
        }
        else if (dash.Heroic && !dash.HeroicBurstDone && (hitWall || dash.Left <= 1e-6))
        {
            HeroicBurst(playerId, body, damage);
        }

        if (dash.Scorch && _trails.LastOrDefault(trail => trail.OwnerId == playerId && trail.Open) is { } trail)
        {
            trail.Open = false;
        }

        if (dash.BlackArrow)
        {
            var skill = Skills.For("oryn", "space");
            FireSkillBolt(body, skill, PlaytestNumbers.Current.NeededDefaults.OrynSkillArrowSpeedMetersPerSecond, ignite: false, mark: true, knockback: 0);
        }
    }

    private void HeroicBurst(int playerId, ArenaBody body, Dictionary<int, int> damage)
    {
        var skill = Skills.For("brakk", "f");
        foreach (var (targetId, target) in Enemies(body.Side))
        {
            if (Distance(body.X, body.Y, target.X, target.Y) <= PlaytestNumbers.Current.NeededDefaults.HeroicChargeAreaRadiusMeters + Characters.HitboxRadiusMeters)
            {
                AddDamage(damage, targetId, playerId, skill.AreaDamage, skill: true);
                Stun(targetId, skill.StunSeconds);
            }
        }

        _ = playerId;
    }

    private void HitMolten(int playerId, ArenaBody body)
    {
        var skill = Skills.For("vexa", "e");
        foreach (var (targetId, target) in Enemies(body.Side))
        {
            if (body.SkillState.Dash?.HitIds.Contains(targetId) == true || target.Untargetable(_now))
            {
                continue;
            }

            if (Distance(body.X, body.Y, target.X, target.Y) <= Characters.HitboxRadiusMeters * 2 + 0.15)
            {
                body.SkillState.Dash!.HitIds.Add(targetId);
                Knockback(target, body.FacingX, body.FacingY, skill.KnockbackMeters);
                Snare(targetId, skill.SnarePercent, skill.SnareSeconds);
            }
        }

        _ = playerId;
    }

    private void HitScorch(int playerId, ArenaBody body, Dictionary<int, int> damage)
    {
        var skill = Skills.For("vexa", "f");
        foreach (var (targetId, target) in Enemies(body.Side))
        {
            if (body.SkillState.Dash?.HitIds.Contains(targetId) == true || target.Untargetable(_now))
            {
                continue;
            }

            if (Distance(body.X, body.Y, target.X, target.Y) <= skill.RadiusMeters + Characters.HitboxRadiusMeters)
            {
                body.SkillState.Dash!.HitIds.Add(targetId);
                AddDamage(damage, targetId, playerId, skill.Damage, skill: true);
                Stun(targetId, skill.StunSeconds);
            }
        }

        _ = playerId;
    }

    private void TickJump(int playerId, ArenaBody body, double deltaSeconds, Dictionary<int, int> damage)
    {
        if (body.SkillState.Jump is null)
        {
            return;
        }

        body.SkillState.Jump.Left -= deltaSeconds;
        var t = 1 - Math.Clamp(body.SkillState.Jump.Left / Math.Max(0.001, body.SkillState.Jump.Duration), 0, 1);
        body.X = body.SkillState.Jump.FromX + ((body.SkillState.Jump.ToX - body.SkillState.Jump.FromX) * t);
        body.Y = body.SkillState.Jump.FromY + ((body.SkillState.Jump.ToY - body.SkillState.Jump.FromY) * t);
        if (body.SkillState.Jump.Left > 0)
        {
            return;
        }

        var jump = body.SkillState.Jump;
        body.SkillState.Jump = null;
        body.SkillState.JumpUntil = DateTime.MinValue;
        if (ArenaMap.IsBodyBlocked(body.X, body.Y))
        {
            LandJump(body, jump);
        }

        foreach (var (targetId, target) in Enemies(body.Side))
        {
            if (Distance(body.X, body.Y, target.X, target.Y) <= jump.Radius + Characters.HitboxRadiusMeters)
            {
                AddDamage(damage, targetId, playerId, jump.Damage, skill: true);
            }
        }

        _ = playerId;
    }

    private void TickPull(ArenaBody body, double deltaSeconds)
    {
        if (body.SkillState.Pull is null)
        {
            return;
        }

        var speed = PlaytestNumbers.Current.NeededDefaults.PullSpeedMetersPerSecond;
        var dx = body.SkillState.Pull.ToX - body.X;
        var dy = body.SkillState.Pull.ToY - body.Y;
        var dist = Math.Sqrt((dx * dx) + (dy * dy));
        var step = Math.Min(dist, speed * deltaSeconds);
        if (dist > 1e-6)
        {
            var nextX = body.X + (dx / dist * step);
            var nextY = body.Y + (dy / dist * step);
            var blocked = ArenaMap.IsBodyBlocked(nextX, nextY);
            var resolved = ArenaMap.ResolveMove(body.X, body.Y, nextX, nextY);
            body.X = resolved.X;
            body.Y = resolved.Y;
            if (blocked)
            {
                FinishPull(body, wall: true);
                return;
            }
        }

        foreach (var other in _bodies.Values.Where(other => other.OnMap && other.Alive && other != body))
        {
            if (Distance(body.X, body.Y, other.X, other.Y) <= Characters.HitboxRadiusMeters * 2)
            {
                FinishPull(body, wall: true, second: other);
                return;
            }
        }

        if (dist <= 0.6)
        {
            FinishPull(body, wall: false);
        }
    }

    private void FinishPull(ArenaBody body, bool wall, ArenaBody? second = null)
    {
        var pull = body.SkillState.Pull;
        body.SkillState.Pull = null;
        if (pull is null)
        {
            return;
        }

        if (wall)
        {
            if (second is not null && second.Side != body.Side)
            {
                ApplyDamageNow(BodyId(second), pull.OwnerId, pull.WallDamage, skill: true);
                Stun(BodyId(second), pull.StunSeconds);
            }

            Stun(BodyId(body), pull.StunSeconds);
        }
    }

    private void TickBursts(Dictionary<int, int> damage)
    {
        for (var i = _bursts.Count - 1; i >= 0; i--)
        {
            var burst = _bursts[i];
            if (_now < burst.ReadyAt)
            {
                continue;
            }

            foreach (var (targetId, target) in Enemies(burst.Side))
            {
                if (Distance(burst.X, burst.Y, target.X, target.Y) <= burst.Radius + Characters.HitboxRadiusMeters && !target.Untargetable(_now))
                {
                    AddDamage(damage, targetId, burst.OwnerId, burst.Damage, skill: true);
                    Stun(targetId, burst.StunSeconds);
                }
            }

            _bursts.RemoveAt(i);
        }
    }

    private void TickRains(double deltaSeconds, Dictionary<int, int> damage)
    {
        foreach (var rain in _rains)
        {
            if (_now < rain.StartsAt)
            {
                continue;
            }

            var window = Math.Max(0.001, (rain.EndsAt - rain.StartsAt).TotalSeconds);
            var slice = rain.Damage * (deltaSeconds / window);
            var marked = false;
            foreach (var (targetId, target) in Enemies(rain.Side))
            {
                if (Distance(rain.X, rain.Y, target.X, target.Y) > rain.Radius + Characters.HitboxRadiusMeters || target.Untargetable(_now))
                {
                    continue;
                }

                rain.Accumulated[targetId] = rain.Accumulated.GetValueOrDefault(targetId) + slice;
                var dealt = rain.Dealt.GetValueOrDefault(targetId);
                var whole = Math.Min(rain.Damage - dealt, (int)Math.Floor(rain.Accumulated[targetId] - dealt + 1e-9));
                if (whole > 0)
                {
                    AddDamage(damage, targetId, rain.OwnerId, whole, skill: true);
                    rain.Dealt[targetId] = dealt + whole;
                }

                Snare(targetId, rain.SnarePercent, rain.SnareSeconds);
                if (rain.First)
                {
                    ApplyMark(targetId, rain.OwnerId);
                    marked = true;
                }
            }

            if (marked)
            {
                rain.First = false;
            }
        }

        for (var i = _rains.Count - 1; i >= 0; i--)
        {
            var rain = _rains[i];
            if (_now < rain.EndsAt)
            {
                continue;
            }

            foreach (var (targetId, target) in Enemies(rain.Side))
            {
                if (Distance(rain.X, rain.Y, target.X, target.Y) > rain.Radius + Characters.HitboxRadiusMeters || target.Untargetable(_now))
                {
                    continue;
                }

                var left = rain.Damage - rain.Dealt.GetValueOrDefault(targetId);
                if (left > 0 && rain.Accumulated.GetValueOrDefault(targetId) > 0)
                {
                    AddDamage(damage, targetId, rain.OwnerId, left, skill: true);
                }
            }

            _rains.RemoveAt(i);
        }
    }

    private void TickTraps()
    {
        for (var i = _traps.Count - 1; i >= 0; i--)
        {
            var trap = _traps[i];
            if (_now >= trap.EndsAt)
            {
                _traps.RemoveAt(i);
                continue;
            }

            foreach (var (targetId, target) in Enemies(trap.Side))
            {
                if (Distance(trap.X, trap.Y, target.X, target.Y) <= trap.Radius + Characters.HitboxRadiusMeters)
                {
                    Root(targetId, Skills.For("oryn", "e").RootSeconds);
                    ApplyMark(targetId, trap.OwnerId);
                    _traps.RemoveAt(i);
                    break;
                }
            }
        }
    }

    private void TickTrails(double deltaSeconds, Dictionary<int, int> damage)
    {
        var skill = Skills.For("vexa", "f");
        foreach (var trail in _trails)
        {
            var slice = skill.TrailDamage * (deltaSeconds / Math.Max(0.001, skill.TrailSeconds));
            foreach (var (targetId, target) in Enemies(trail.Side))
            {
                if (target.Untargetable(_now) || !TrailContains(trail, target.X, target.Y))
                {
                    continue;
                }

                trail.Accumulated[targetId] = trail.Accumulated.GetValueOrDefault(targetId) + slice;
                var dealt = trail.Dealt.GetValueOrDefault(targetId);
                var whole = Math.Min(skill.TrailDamage - dealt, (int)Math.Floor(trail.Accumulated[targetId] - dealt + 1e-9));
                if (whole > 0)
                {
                    AddDamage(damage, targetId, trail.OwnerId, whole, skill: true);
                    trail.Dealt[targetId] = dealt + whole;
                    ApplyIgnite(targetId, trail.OwnerId);
                }
            }
        }

        for (var i = _trails.Count - 1; i >= 0; i--)
        {
            var trail = _trails[i];
            if (_now < trail.EndsAt)
            {
                continue;
            }

            foreach (var (targetId, target) in Enemies(trail.Side))
            {
                if (target.Untargetable(_now) || !TrailContains(trail, target.X, target.Y))
                {
                    continue;
                }

                var left = skill.TrailDamage - trail.Dealt.GetValueOrDefault(targetId);
                if (left > 0 && trail.Accumulated.GetValueOrDefault(targetId) > 0)
                {
                    AddDamage(damage, targetId, trail.OwnerId, left, skill: true);
                    ApplyIgnite(targetId, trail.OwnerId);
                }
            }

            _trails.RemoveAt(i);
        }
    }

    private void AddTrailPoint(int playerId, ArenaBody body)
    {
        var trail = _trails.LastOrDefault(existing => existing.OwnerId == playerId && existing.Open);
        if (trail is null)
        {
            trail = new ScorchTrail
            {
                OwnerId = playerId,
                Side = body.Side,
                Radius = Skills.For("vexa", "f").RadiusMeters,
                EndsAt = _now.AddSeconds(Skills.For("vexa", "f").TrailSeconds),
                Open = true,
            };
            _trails.Add(trail);
        }

        trail.Points.Add((body.X, body.Y));
        trail.EndsAt = _now.AddSeconds(Skills.For("vexa", "f").TrailSeconds);
    }

    private static bool TrailContains(ScorchTrail trail, double x, double y)
    {
        foreach (var point in trail.Points)
        {
            if (Distance(point.X, point.Y, x, y) <= trail.Radius + Characters.HitboxRadiusMeters)
            {
                return true;
            }
        }

        return false;
    }

    private static double DashSpeed(DashState? dash)
    {
        if (dash is { Heroic: true })
        {
            var skill = Skills.For("brakk", "f");
            if (skill.TravelSeconds > 0)
            {
                return skill.RangeMeters / skill.TravelSeconds;
            }
        }

        return PlaytestNumbers.Current.NeededDefaults.DashSpeedMetersPerSecond;
    }

    private static void LandJump(ArenaBody body, JumpState jump)
    {
        for (var step = 20; step >= 0; step--)
        {
            var t = step / 20.0;
            var x = jump.FromX + ((jump.ToX - jump.FromX) * t);
            var y = jump.FromY + ((jump.ToY - jump.FromY) * t);
            if (!ArenaMap.IsBodyBlocked(x, y))
            {
                body.X = x;
                body.Y = y;
                return;
            }
        }

        body.X = jump.FromX;
        body.Y = jump.FromY;
    }

    private void PlaceTrap(int playerId, ArenaBody body, CastState cast, SkillNumbers skill)
    {
        var x = cast.TargetX;
        var y = cast.TargetY;
        var dx = x - body.X;
        var dy = y - body.Y;
        var dist = Math.Sqrt((dx * dx) + (dy * dy));
        if (dist > 1e-6)
        {
            var obstacle = CombatGeometry.ObstacleDistance(body.X, body.Y, dx / dist, dy / dist, dist, 0.15, body.X, body.Y);
            if (obstacle is not null)
            {
                x = body.X + (dx / dist * Math.Max(0, obstacle.Value - 0.075));
                y = body.Y + (dy / dist * Math.Max(0, obstacle.Value - 0.075));
            }
        }

        _traps.Add(new BearTrap
        {
            OwnerId = playerId,
            Side = body.Side,
            X = x,
            Y = y,
            Radius = skill.RadiusMeters,
            EndsAt = _now.AddSeconds(skill.DurationSeconds),
        });
    }

    private bool TryBulwarkMelee(PendingAttack attack, int targetId, ArenaBody target)
    {
        if (_now >= target.SkillState.BulwarkUntil)
        {
            return false;
        }

        if (!CombatGeometry.InMeleeArc(target.X, target.Y, target.FacingX, target.FacingY, WithItemRange(target, Skills.For("brakk", "q").RangeMeters), Skills.For("brakk", "q").ArcDegrees, attack.X, attack.Y))
        {
            return false;
        }

        Stun(attack.OwnerId, Skills.For("brakk", "q").StunSeconds);
        _ = targetId;
        return true;
    }

    private bool TryBulwarkProjectile(Projectile projectile, int targetId)
    {
        if (!_bodies.TryGetValue(targetId, out var target) || _now >= target.SkillState.BulwarkUntil)
        {
            return false;
        }

        var incomingX = -projectile.DirX;
        var incomingY = -projectile.DirY;
        var facingDot = (target.FacingX * incomingX) + (target.FacingY * incomingY);
        if (facingDot < Math.Cos(Skills.For("brakk", "q").ArcDegrees * Math.PI / 360))
        {
            return false;
        }

        projectile.DirX = -projectile.DirX;
        projectile.DirY = -projectile.DirY;
        projectile.Side = target.Side;
        projectile.OwnerId = targetId;
        projectile.LaunchX = projectile.X;
        projectile.LaunchY = projectile.Y;
        projectile.Traveled = 0;
        return true;
    }

    private void OnBasicHit(int ownerId, int targetId)
    {
        if (!_bodies.TryGetValue(ownerId, out var owner) || owner.Character is null)
        {
            return;
        }

        if (owner.Character.Id == "brakk")
        {
            var passives = PlaytestNumbers.Current.Passives;
            owner.SkillState.Charges = Math.Min(passives.BrakkMaxWeaponCharges, owner.SkillState.Charges + 1);
            if (owner.SkillState.SkillReadyAt.TryGetValue("rmb", out var ready))
            {
                owner.SkillState.SkillReadyAt["rmb"] = ready.AddSeconds(-passives.BrakkBloodSwordCooldownCutSeconds);
            }
        }

        if (owner.Character.Id == "oryn")
        {
            owner.SkillState.Charges = Math.Min(PlaytestNumbers.Current.Passives.OrynMaxBowCharges, owner.SkillState.Charges + 1);
            ConsumeMark(ownerId, targetId);
        }
    }

    private void OnProjectileHit(Projectile projectile, int targetId, Dictionary<int, int> damage)
    {
        AddDamage(damage, targetId, projectile.OwnerId, projectile.Damage, skill: !UsesBasicAttackStats(projectile));
        if (projectile.Kind == "basic")
        {
            OnBasicHit(projectile.OwnerId, targetId);
        }

        if (projectile.ApplyIgnite)
        {
            ApplyIgnite(targetId, projectile.OwnerId);
        }

        if (projectile.ConsumeMark && projectile.Kind != "basic")
        {
            ConsumeMark(projectile.OwnerId, targetId);
        }

        if (projectile.KnockbackMeters > 0 && _bodies.TryGetValue(targetId, out var target))
        {
            Knockback(target, projectile.DirX, projectile.DirY, projectile.KnockbackMeters);
        }

        if (projectile.Pull && _bodies.TryGetValue(projectile.OwnerId, out var owner) && _bodies.TryGetValue(targetId, out var pulled))
        {
            pulled.SkillState.Pull = new PullState
            {
                OwnerId = projectile.OwnerId,
                ToX = owner.X,
                ToY = owner.Y,
                WallDamage = projectile.WallDamage,
                StunSeconds = projectile.StunSeconds,
            };
            InterruptBombAction(targetId);
        }
    }

    private void TickDots()
    {
        var ticks = PlaytestNumbers.Current.Passives.IgniteTickSeconds;
        var total = PlaytestNumbers.Current.Passives.IgniteDamage;
        var per = Math.Max(1, total / Math.Max(1, ticks.Length));
        foreach (var (targetId, body) in _bodies)
        {
            if (!body.Alive || body.SkillState.IgniteOwnerId is null)
            {
                continue;
            }

            var elapsed = (_now - body.SkillState.IgniteStarted).TotalSeconds;
            while (body.SkillState.IgniteTicksDone < ticks.Length && elapsed + 1e-9 >= ticks[body.SkillState.IgniteTicksDone])
            {
                body.SkillState.IgniteTicksDone++;
                if (body.Health - per <= 0)
                {
                    body.Health = Math.Max(1, body.Health);
                }
                else
                {
                    ApplyDamageNow(targetId, body.SkillState.IgniteOwnerId ?? 0, per, skill: true, abilityPower: false);
                }
            }

            if (_now >= body.SkillState.IgniteUntil)
            {
                body.SkillState.IgniteOwnerId = null;
            }
        }
    }

    private void ApplyIgnite(int targetId, int ownerId)
    {
        if (!_bodies.TryGetValue(targetId, out var body) || !body.Alive)
        {
            return;
        }

        var ticks = PlaytestNumbers.Current.Passives.IgniteTickSeconds;
        body.SkillState.IgniteOwnerId = ownerId;
        body.SkillState.IgniteStarted = _now;
        body.SkillState.IgniteUntil = _now.AddSeconds(Math.Max(PlaytestNumbers.Current.Passives.IgniteDurationSeconds, ticks[^1]));
        body.SkillState.IgniteTicksDone = 0;
    }

    private void ApplyMark(int targetId, int ownerId)
    {
        if (!_bodies.TryGetValue(targetId, out var body) || !body.Alive)
        {
            return;
        }

        body.SkillState.MarkOwnerId = ownerId;
        body.SkillState.MarkUntil = _now.AddSeconds(PlaytestNumbers.Current.Passives.SeekersMarkDurationSeconds);
    }

    private void ConsumeMark(int ownerId, int targetId)
    {
        if (!_bodies.TryGetValue(targetId, out var target) || !_bodies.TryGetValue(ownerId, out var owner))
        {
            return;
        }

        if (target.SkillState.MarkOwnerId != ownerId || _now >= target.SkillState.MarkUntil)
        {
            return;
        }

        target.SkillState.MarkOwnerId = null;
        owner.Health = Math.Min(MaxHealth(owner), owner.Health + PlaytestNumbers.Current.Passives.SeekersMarkHeal);
    }

    private void Stun(int playerId, double seconds)
    {
        if (!_bodies.TryGetValue(playerId, out var body) || !body.Alive)
        {
            return;
        }

        body.SkillState.StunUntil = _now.AddSeconds(seconds);
        InterruptBombAction(playerId);
    }

    private void Root(int playerId, double seconds)
    {
        if (_bodies.TryGetValue(playerId, out var body) && body.Alive)
        {
            body.SkillState.RootUntil = _now.AddSeconds(seconds);
        }
    }

    private void Snare(int playerId, double percent, double seconds)
    {
        if (_bodies.TryGetValue(playerId, out var body) && body.Alive)
        {
            body.SkillState.SnareScale = Math.Max(0, 1 - (percent / 100.0));
            body.SkillState.SnareUntil = _now.AddSeconds(seconds);
        }
    }

    private void Knockback(ArenaBody target, double dirX, double dirY, double meters)
    {
        PlaceBodyOutsideWalls(target, target.X + (dirX * meters), target.Y + (dirY * meters));
        InterruptBombAction(BodyId(target));
    }

    /// <summary>
    /// Places a grabbed body in front of the charger. Cover and outer walls stop
    /// that pose, so the pushed circle stays outside and can still move.
    /// </summary>
    private static void PlaceGrabbedInFront(ArenaBody grabbed, ArenaBody charger, double dirX, double dirY)
    {
        PlaceBodyOutsideWalls(grabbed, charger.X + (dirX * 1.35), charger.Y + (dirY * 1.35));
    }

    /// <summary>
    /// Moves a skill-displaced body toward a pose without letting the 0.6 m
    /// circle enter cover or an outer wall.
    /// </summary>
    private static void PlaceBodyOutsideWalls(ArenaBody body, double desiredX, double desiredY)
    {
        var placed = ArenaMap.ResolveMove(body.X, body.Y, desiredX, desiredY);
        body.X = placed.X;
        body.Y = placed.Y;
    }

    private static double MoveDirX(ArenaBody body)
    {
        var (x, _) = ArenaMap.ScreenRelativeMove(body.W, body.A, body.S, body.D);
        return x == 0 && MoveDirY(body) == 0 ? body.FacingX : x;
    }

    private static double MoveDirY(ArenaBody body)
    {
        var (_, y) = ArenaMap.ScreenRelativeMove(body.W, body.A, body.S, body.D);
        var (x, _) = ArenaMap.ScreenRelativeMove(body.W, body.A, body.S, body.D);
        return x == 0 && y == 0 ? body.FacingY : y;
    }

    private int BodyId(ArenaBody body)
    {
        return _bodies.First(pair => pair.Value == body).Key;
    }

    private static double Distance(double fromX, double fromY, double toX, double toY)
    {
        var dx = toX - fromX;
        var dy = toY - fromY;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    private sealed class GroundBurst
    {
        public int OwnerId { get; init; }

        public required string Side { get; init; }

        public double X { get; init; }

        public double Y { get; init; }

        public double Radius { get; init; }

        public int Damage { get; init; }

        public double StunSeconds { get; init; }

        public DateTime ReadyAt { get; init; }
    }

    private sealed class RainZone
    {
        public int OwnerId { get; init; }

        public required string Side { get; init; }

        public double X { get; init; }

        public double Y { get; init; }

        public double Radius { get; init; }

        public int Damage { get; init; }

        public Dictionary<int, double> Accumulated { get; } = [];

        public Dictionary<int, int> Dealt { get; } = [];

        public DateTime StartsAt { get; init; }

        public DateTime EndsAt { get; init; }

        public double SnarePercent { get; init; }

        public double SnareSeconds { get; init; }

        public bool First { get; set; }
    }

    private sealed class BearTrap
    {
        public int OwnerId { get; init; }

        public required string Side { get; init; }

        public double X { get; init; }

        public double Y { get; init; }

        public double Radius { get; init; }

        public DateTime EndsAt { get; init; }
    }

    private sealed class ScorchTrail
    {
        public int OwnerId { get; init; }

        public required string Side { get; init; }

        public List<(double X, double Y)> Points { get; } = [];

        public double Radius { get; init; }

        public DateTime EndsAt { get; set; }

        public bool Open { get; set; }

        public Dictionary<int, double> Accumulated { get; } = [];

        public Dictionary<int, int> Dealt { get; } = [];
    }
}
