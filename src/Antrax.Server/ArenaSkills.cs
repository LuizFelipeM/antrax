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

        if (_now < body.StunUntil)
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

        if (body.Cast is not null || body.Dash is not null || body.Jump is not null)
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
            if (_now >= body.ShieldUntil)
            {
                body.Shield = 0;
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

    private double SkillCooldownLeft(ArenaBody body, string slot)
    {
        if (!body.SkillReadyAt.TryGetValue(slot, out var ready))
        {
            return 0;
        }

        return Math.Max(0, (ready - _now).TotalSeconds);
    }

    private static bool CanRecast(ArenaBody body, string slot)
    {
        return body.Character?.Id == "oryn"
            && Skills.IsRecastSlot(body.Character.Id, slot)
            && body.Charges >= PlaytestNumbers.Current.Passives.OrynMaxBowCharges;
    }

    private void StartCast(int playerId, ArenaBody body, string slot, bool recast, DateTime utcNow)
    {
        var skill = Skills.For(body.Character!.Id, slot);
        if (recast)
        {
            body.Charges = 0;
        }
        else
        {
            body.SkillReadyAt[slot] = _now.AddSeconds(SkillCooldown(body, skill.CooldownSeconds));
        }

        InterruptBombAction(playerId);
        var point = ClampCastPoint(body, skill);
        body.Cast = new CastState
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
        if (body.Cast is null)
        {
            return;
        }

        var interruptable = !(body.Character?.Id == "vexa" && body.Cast.Slot == "f");
        if (interruptable && _now < body.StunUntil)
        {
            body.Cast = null;
            return;
        }

        if (body.Cast.Slot == "f" && body.Character!.Id == "oryn")
        {
            body.Cast.Charge += deltaSeconds;
            var dragon = Skills.For("oryn", "f");
            if (body.Cast.Charge >= dragon.CastSeconds)
            {
                FireDragonSlayer(body, dragon, dragon.CastSeconds);
                body.Cast = null;
            }

            return;
        }

        var skill = Skills.For(body.Character!.Id, body.Cast.Slot);
        if (skill.ChannelSeconds > 0 && body.Cast.BoltsLeft > 0)
        {
            body.Cast.ChannelLeft -= deltaSeconds;
            var interval = skill.ChannelSeconds / Math.Max(1, skill.Bolts);
            var fired = skill.Bolts - body.Cast.BoltsLeft;
            if (fired == 0 || body.Cast.ChannelLeft <= skill.ChannelSeconds - ((fired + 1) * interval) + 1e-9)
            {
                FireSkillBolt(body, skill, PlaytestNumbers.Current.NeededDefaults.FireStormSpeedMetersPerSecond, ignite: true, mark: false, PlaytestNumbers.Current.NeededDefaults.FireStormKnockbackMeters);
                body.Cast.BoltsLeft--;
            }
        }

        body.Cast.Remaining -= deltaSeconds;
        if (body.Cast.Remaining > 0)
        {
            return;
        }

        FinishCast(playerId, body, damage);
    }

    private void FinishCast(int playerId, ArenaBody body, Dictionary<int, int> damage)
    {
        var cast = body.Cast;
        body.Cast = null;
        if (cast is null || body.Character is null)
        {
            return;
        }

        var skill = Skills.For(body.Character.Id, cast.Slot);
        switch (body.Character.Id, cast.Slot)
        {
            case ("brakk", "rmb"):
                FireBloodAxe(body, skill);
                break;
            case ("brakk", "q"):
                body.BulwarkUntil = _now.AddSeconds(skill.DurationSeconds);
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
                FireSkillBolt(body, skill, PlaytestNumbers.Current.NeededDefaults.OrynSkillArrowSpeedMetersPerSecond, ignite: false, mark: true, knockback: 0);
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
            if (body.Cast is { Slot: "f" })
            {
                error = "";
                return true;
            }

            if (_now < body.StunUntil)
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

            body.SkillReadyAt["f"] = _now.AddSeconds(SkillCooldown(body, skill.CooldownSeconds));
            InterruptBombAction(playerId);
            body.Cast = new CastState { Slot = "f", Remaining = skill.CastSeconds, Charge = 0, LocksMove = true, TargetX = body.AimX, TargetY = body.AimY };
            error = "";
            return true;
        }

        if (body.Cast is not { Slot: "f" } cast)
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
        body.Cast = null;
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

    private void FireBloodAxe(ArenaBody body, SkillNumbers skill)
    {
        var bonus = body.Charges * PlaytestNumbers.Current.Passives.BrakkBloodAxeBonusPerCharge;
        body.Charges = 0;
        _projectiles.Add(MakeBolt(body, skill, PlaytestNumbers.Current.NeededDefaults.BloodAxeSpeedMetersPerSecond, skill.Damage + bonus, "blood"));
    }

    private void FireSkillBolt(ArenaBody body, SkillNumbers skill, double speed, bool ignite, bool mark, double knockback)
    {
        var bolt = MakeBolt(body, skill, speed, skill.Damage, "skill");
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
            ApplyIgnite = ignite,
            ConsumeMark = mark,
            KnockbackMeters = knockback,
        };
        _projectiles.Add(bolt);
    }

    private Projectile MakeBolt(ArenaBody body, SkillNumbers skill, double speed, int damage, string kind)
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
            Damage = damage,
            Kind = kind,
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
                ally.Shield = skill.ShieldAmount;
                ally.ShieldUntil = _now.AddSeconds(skill.ShieldSeconds);
            }
        }
    }

    private void StartDash(ArenaBody body, double range, bool grab, bool immaterial, bool heroic = false, bool molten = false, bool scorch = false, bool blackArrow = false)
    {
        body.Dash = new DashState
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
            body.ImmaterialUntil = _now.AddSeconds(range / PlaytestNumbers.Current.NeededDefaults.DashSpeedMetersPerSecond + 0.05);
        }

    }

    private void StartJump(ArenaBody body, double targetX, double targetY, SkillNumbers skill)
    {
        body.Jump = new JumpState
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
        body.JumpUntil = _now.AddSeconds(skill.AirSeconds);
    }

    private void TickDash(int playerId, ArenaBody body, double deltaSeconds, Dictionary<int, int> damage)
    {
        if (body.Dash is null)
        {
            return;
        }

        var speed = DashSpeed(body.Dash);
        var step = Math.Min(body.Dash.Left, speed * deltaSeconds);
        var nextX = body.X + (body.Dash.DirX * step);
        var nextY = body.Y + (body.Dash.DirY * step);
        var resolved = ArenaMap.ResolveMove(body.X, body.Y, nextX, nextY);
        var hitWall = Distance(resolved.X, resolved.Y, nextX, nextY) > 0.02;
        body.X = resolved.X;
        body.Y = resolved.Y;
        body.Dash.Left -= step;
        if (body.Dash.GrabbedId is int carrying && _bodies.TryGetValue(carrying, out var carried) && carried.Alive)
        {
            var push = ArenaMap.ResolveMove(carried.X, carried.Y, body.X + (body.Dash.DirX * 0.9), body.Y + (body.Dash.DirY * 0.9));
            carried.X = push.X;
            carried.Y = push.Y;
        }

        if (body.Dash.Scorch)
        {
            AddTrailPoint(playerId, body);
        }

        var grabbed = TryGrab(playerId, body, damage);
        if (body.Dash.Molten)
        {
            HitMolten(playerId, body);
        }

        if (body.Dash.Scorch)
        {
            HitScorch(playerId, body, damage);
        }

        if (hitWall || body.Dash.Left <= 1e-6 || grabbed && hitWall)
        {
            EndDash(playerId, body, hitWall, damage);
        }
    }

    private bool TryGrab(int playerId, ArenaBody body, Dictionary<int, int> damage)
    {
        if (body.Dash is not { Grab: true } dash || dash.GrabbedId is not null)
        {
            return false;
        }

        foreach (var (targetId, target) in Enemies(body.Side))
        {
            if (target.Untargetable(_now))
            {
                continue;
            }

            if (Distance(body.X, body.Y, target.X, target.Y) <= Characters.HitboxRadiusMeters * 2 + 0.15)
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
        var dash = body.Dash;
        body.Dash = null;
        if (dash is null)
        {
            return;
        }

        if (dash.GrabbedId is int grabbed && _bodies.TryGetValue(grabbed, out var grabbedBody) && grabbedBody.Alive)
        {
            grabbedBody.X = body.X + (dash.DirX * 0.9);
            grabbedBody.Y = body.Y + (dash.DirY * 0.9);
            var target = grabbedBody;
            var pushed = ArenaMap.ResolveMove(target.X, target.Y, target.X, target.Y);
            var intoWall = ArenaMap.IsBodyBlocked(target.X, target.Y) || hitWall;
            target.X = pushed.X;
            target.Y = pushed.Y;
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
            if (body.Dash?.HitIds.Contains(targetId) == true || target.Untargetable(_now))
            {
                continue;
            }

            if (Distance(body.X, body.Y, target.X, target.Y) <= Characters.HitboxRadiusMeters * 2 + 0.1)
            {
                body.Dash!.HitIds.Add(targetId);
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
            if (body.Dash?.HitIds.Contains(targetId) == true || target.Untargetable(_now))
            {
                continue;
            }

            if (Distance(body.X, body.Y, target.X, target.Y) <= skill.RadiusMeters + Characters.HitboxRadiusMeters)
            {
                body.Dash!.HitIds.Add(targetId);
                AddDamage(damage, targetId, playerId, skill.Damage, skill: true);
                Stun(targetId, skill.StunSeconds);
            }
        }

        _ = playerId;
    }

    private void TickJump(int playerId, ArenaBody body, double deltaSeconds, Dictionary<int, int> damage)
    {
        if (body.Jump is null)
        {
            return;
        }

        body.Jump.Left -= deltaSeconds;
        var t = 1 - Math.Clamp(body.Jump.Left / Math.Max(0.001, body.Jump.Duration), 0, 1);
        body.X = body.Jump.FromX + ((body.Jump.ToX - body.Jump.FromX) * t);
        body.Y = body.Jump.FromY + ((body.Jump.ToY - body.Jump.FromY) * t);
        if (body.Jump.Left > 0)
        {
            return;
        }

        var jump = body.Jump;
        body.Jump = null;
        body.JumpUntil = DateTime.MinValue;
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
        if (body.Pull is null)
        {
            return;
        }

        var speed = PlaytestNumbers.Current.NeededDefaults.PullSpeedMetersPerSecond;
        var dx = body.Pull.ToX - body.X;
        var dy = body.Pull.ToY - body.Y;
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

        if (dist <= 0.4)
        {
            FinishPull(body, wall: false);
        }
    }

    private void FinishPull(ArenaBody body, bool wall, ArenaBody? second = null)
    {
        var pull = body.Pull;
        body.Pull = null;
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
            var obstacle = CombatGeometry.ObstacleDistance(body.X, body.Y, dx / dist, dy / dist, dist, 0.1, body.X, body.Y);
            if (obstacle is not null)
            {
                x = body.X + (dx / dist * Math.Max(0, obstacle.Value - 0.05));
                y = body.Y + (dy / dist * Math.Max(0, obstacle.Value - 0.05));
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
        if (_now >= target.BulwarkUntil)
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
        if (!_bodies.TryGetValue(targetId, out var target) || _now >= target.BulwarkUntil)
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
            owner.Charges = Math.Min(passives.BrakkMaxWeaponCharges, owner.Charges + 1);
            if (owner.SkillReadyAt.TryGetValue("rmb", out var ready))
            {
                owner.SkillReadyAt["rmb"] = ready.AddSeconds(-passives.BrakkBloodAxeCooldownCutSeconds);
            }
        }

        if (owner.Character.Id == "oryn")
        {
            owner.Charges = Math.Min(PlaytestNumbers.Current.Passives.OrynMaxBowCharges, owner.Charges + 1);
            ConsumeMark(ownerId, targetId);
        }
    }

    private void OnProjectileHit(Projectile projectile, int targetId, Dictionary<int, int> damage)
    {
        AddDamage(damage, targetId, projectile.OwnerId, projectile.Damage, skill: projectile.Kind != "basic");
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
            pulled.Pull = new PullState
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

    private void ApplyQueuedDamage(Dictionary<int, int> damage)
    {
        _ = damage;
        foreach (var hit in _queuedHits)
        {
            ApplyDamageNow(hit.TargetId, hit.AttackerId, hit.Amount, hit.Skill);
        }

        _queuedHits.Clear();
    }

    private void ApplyDamageNow(int targetId, int attackerId, int amount, bool skill, bool abilityPower = true)
    {
        if (!_bodies.TryGetValue(targetId, out var target) || !target.Alive || target.Untargetable(_now) || amount <= 0)
        {
            return;
        }

        var incoming = amount;
        if (skill && abilityPower && attackerId != 0 && _bodies.TryGetValue(attackerId, out var attacker))
        {
            incoming += attacker.Loadout.AbilityPower;
        }

        var defense = skill ? target.Loadout.DefenseSkill : target.Loadout.DefenseBasic;
        var remaining = EconomyMath.DamageTaken(incoming, defense);
        if (remaining <= 0)
        {
            return;
        }

        var dealt = remaining;
        if (target.Shield > 0 && _now < target.ShieldUntil)
        {
            var absorbed = Math.Min(target.Shield, remaining);
            target.Shield -= absorbed;
            remaining -= absorbed;
        }

        NoteDamage(targetId, attackerId, dealt);
        if (remaining <= 0)
        {
            return;
        }

        target.Health = Math.Max(0, target.Health - remaining);
        if (target.Health == 0)
        {
            target.Alive = false;
            target.W = false;
            target.A = false;
            target.S = false;
            target.D = false;
            target.ClearSkillEffects();
            InterruptBombAction(targetId);
            if (_carrierId == targetId)
            {
                DropBomb();
            }

            var death = KillCredit(targetId);
            _deaths.Add(death);
            _roundDeaths.Add(death);
        }
    }

    private void TickDots()
    {
        var ticks = PlaytestNumbers.Current.Passives.IgniteTickSeconds;
        var total = PlaytestNumbers.Current.Passives.IgniteDamage;
        var per = Math.Max(1, total / Math.Max(1, ticks.Length));
        foreach (var (targetId, body) in _bodies)
        {
            if (!body.Alive || body.IgniteOwnerId is null)
            {
                continue;
            }

            var elapsed = (_now - body.IgniteStarted).TotalSeconds;
            while (body.IgniteTicksDone < ticks.Length && elapsed + 1e-9 >= ticks[body.IgniteTicksDone])
            {
                body.IgniteTicksDone++;
                if (body.Health - per <= 0)
                {
                    body.Health = Math.Max(1, body.Health);
                }
                else
                {
                    ApplyDamageNow(targetId, body.IgniteOwnerId ?? 0, per, skill: true, abilityPower: false);
                }
            }

            if (_now >= body.IgniteUntil)
            {
                body.IgniteOwnerId = null;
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
        body.IgniteOwnerId = ownerId;
        body.IgniteStarted = _now;
        body.IgniteUntil = _now.AddSeconds(Math.Max(PlaytestNumbers.Current.Passives.IgniteDurationSeconds, ticks[^1]));
        body.IgniteTicksDone = 0;
    }

    private void ApplyMark(int targetId, int ownerId)
    {
        if (!_bodies.TryGetValue(targetId, out var body) || !body.Alive)
        {
            return;
        }

        body.MarkOwnerId = ownerId;
        body.MarkUntil = _now.AddSeconds(PlaytestNumbers.Current.Passives.SeekersMarkDurationSeconds);
    }

    private void ConsumeMark(int ownerId, int targetId)
    {
        if (!_bodies.TryGetValue(targetId, out var target) || !_bodies.TryGetValue(ownerId, out var owner))
        {
            return;
        }

        if (target.MarkOwnerId != ownerId || _now >= target.MarkUntil)
        {
            return;
        }

        target.MarkOwnerId = null;
        owner.Health = Math.Min(MaxHealth(owner), owner.Health + PlaytestNumbers.Current.Passives.SeekersMarkHeal);
    }

    private void Stun(int playerId, double seconds)
    {
        if (!_bodies.TryGetValue(playerId, out var body) || !body.Alive)
        {
            return;
        }

        body.StunUntil = _now.AddSeconds(seconds);
        InterruptBombAction(playerId);
    }

    private void Root(int playerId, double seconds)
    {
        if (_bodies.TryGetValue(playerId, out var body) && body.Alive)
        {
            body.RootUntil = _now.AddSeconds(seconds);
        }
    }

    private void Snare(int playerId, double percent, double seconds)
    {
        if (_bodies.TryGetValue(playerId, out var body) && body.Alive)
        {
            body.SnareScale = Math.Max(0, 1 - (percent / 100.0));
            body.SnareUntil = _now.AddSeconds(seconds);
        }
    }

    private void Knockback(ArenaBody target, double dirX, double dirY, double meters)
    {
        var nextX = target.X + (dirX * meters);
        var nextY = target.Y + (dirY * meters);
        var resolved = ArenaMap.ResolveMove(target.X, target.Y, nextX, nextY);
        target.X = resolved.X;
        target.Y = resolved.Y;
        InterruptBombAction(BodyId(target));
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

    private sealed class CastState
    {
        public required string Slot { get; init; }

        public double Remaining { get; set; }

        public double ChannelLeft { get; set; }

        public int BoltsLeft { get; set; }

        public double Charge { get; set; }

        public bool LocksMove { get; init; }

        public double TargetX { get; init; }

        public double TargetY { get; init; }
    }

    private sealed class DashState
    {
        public required double DirX { get; init; }

        public required double DirY { get; init; }

        public double Left { get; set; }

        public bool Grab { get; init; }

        public bool Heroic { get; init; }

        public bool HeroicSecond { get; set; }

        public bool HeroicBurstDone { get; set; }

        public bool Molten { get; init; }

        public bool Scorch { get; init; }

        public bool BlackArrow { get; init; }

        public int? GrabbedId { get; set; }

        public HashSet<int> HitIds { get; } = [];
    }

    private sealed class JumpState
    {
        public double FromX { get; init; }

        public double FromY { get; init; }

        public double ToX { get; init; }

        public double ToY { get; init; }

        public double Left { get; set; }

        public double Duration { get; init; }

        public int Damage { get; init; }

        public double Radius { get; init; }
    }

    private sealed class PullState
    {
        public int OwnerId { get; init; }

        public double ToX { get; init; }

        public double ToY { get; init; }

        public int WallDamage { get; init; }

        public double StunSeconds { get; init; }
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
