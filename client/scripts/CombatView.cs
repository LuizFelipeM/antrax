using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

/// <summary>
/// Draws the combat state the server reports: health bars, projectiles, local range marks, and dead markers.
/// </summary>
public partial class CombatView : Node3D
{
    private const float BarWidth = 1.8f;
    internal const float SwingHeight = 0.15f;
    internal static readonly Color RangeMarkBlue = new(0.3f, 0.6f, 1f, 0.45f);
    internal const float AimRingHeight = 0.045f;
    internal const float FallbackProjectileRadius = 0.3f;

    // TorusMesh already lies on the XZ floor. The ring sits just outside the body.
    internal const float AimRingInnerRadius = 0.69f;
    internal const float AimRingOuterRadius = 0.87f;

    // Floor rings depth-test so the body hides the far arc. Overlays stay on top.
    internal const bool AimRingNoDepthTest = false;
    internal const bool OverlayNoDepthTest = true;

    private readonly Dictionary<int, Marker> _markers = [];
    private readonly Dictionary<int, MeshInstance3D> _projectiles = [];
    private readonly RangeMarkClock _rangeMarks = new();
    private MeshInstance3D? _rangeMark;
    private MeshInstance3D? _rangeMarkTarget;
    private ProgressBar? _cooldown;
    private readonly Dictionary<int, MeshInstance3D> _aimRings = [];
    private readonly Dictionary<int, Label3D> _names = [];
    private readonly Dictionary<int, Label3D> _characters = [];
    private MatchHudModel? _hud;

    public bool ShowScreenChrome { get; set; } = true;

    public int ProjectileCount => _projectiles.Count;

    public int SwingCount => RangeMarkCount;

    public int RangeMarkCount => _rangeMark is null ? 0 : 1;

    internal RangeMarkClock RangeMarks => _rangeMarks;

    public double CooldownShown => _cooldown?.Value ?? 0;

    /// <summary>
    /// World pose of a range mark, or any other effect that stays on the caster.
    /// </summary>
    internal static Vector3 AttachedEffectPosition(double x, double y)
    {
        return ArenaCamera.WorldFromMap(x, y, SwingHeight);
    }

    /// <summary>
    /// Next world pose for an effect that stays on the caster. A missing caster drops the effect.
    /// </summary>
    internal static Vector3? AttachedEffectFollow(bool ownerOnMap, double? x, double? y)
    {
        if (!ownerOnMap || x is not { } mapX || y is not { } mapY)
        {
            return null;
        }

        return AttachedEffectPosition(mapX, mapY);
    }

    /// <summary>
    /// Drawn radius for a snapshot projectile. A melee character has no LMB bolt
    /// radius, so Blood Sword uses that character's RMB radius instead of zero.
    /// </summary>
    internal static float DrawnProjectileRadius(string? characterId)
    {
        var characterRadius = Characters.Find(characterId)?.ProjectileRadiusMeters ?? 0;
        if (characterRadius > 0)
        {
            return (float)characterRadius;
        }

        if (!string.IsNullOrEmpty(characterId))
        {
            var rmbRadius = PlaytestNumbers.Current.Skill(characterId, "rmb").RadiusMeters;
            if (rmbRadius > 0)
            {
                return (float)rmbRadius;
            }
        }

        return FallbackProjectileRadius;
    }

    /// <summary>
    /// Color of the floor ring under a living player. The local player stays white.
    /// </summary>
    internal static Color AimRingColor(bool local, Color teamColor)
    {
        return local ? Colors.White : teamColor;
    }

    /// <summary>
    /// Unshaded floor-ring material. Depth testing lets the body hide the far arc.
    /// </summary>
    internal static ShaderMaterial FloorRingMaterial(Color color)
    {
        return WallSightDraw.ClipMaterial(color, AimRingNoDepthTest, transparent: false);
    }

    public override void _Ready()
    {
        var layer = new CanvasLayer();
        _cooldown = new ProgressBar
        {
            MinValue = 0,
            MaxValue = 1,
            Value = 1,
            ShowPercentage = false,
            Position = new Vector2(12, 140),
            Size = new Vector2(180, 12),
            Visible = false,
        };
        layer.AddChild(_cooldown);
        AddChild(layer);
    }

    public void NoteLocalPress(string? characterId, string slot, DateTime utcNow)
    {
        _rangeMarks.NotePress(characterId, slot, utcNow, _projectiles.Keys);
    }

    public void NoteLocalRelease(string slot, DateTime utcNow)
    {
        _rangeMarks.NoteRelease(slot, utcNow);
        if (!_rangeMarks.Visible)
        {
            ClearRangeMarks();
        }
    }

    public void NoteLocalRefusal()
    {
        _rangeMarks.NoteRefusal();
        ClearRangeMarks();
    }

    public static bool IsDead(ProtocolMessage state, SessionPlayer player)
    {
        return state.Phase == MatchPhases.RoundLive && player.Alive == false;
    }

    /// <summary>
    /// Drawn projectile ids that the latest arena snapshot no longer lists.
    /// </summary>
    public static IReadOnlyList<int> OmittedProjectileIds(IEnumerable<int> drawn, ProtocolMessage latest)
    {
        var live = new HashSet<int>();
        foreach (var projectile in latest.Projectiles ?? [])
        {
            live.Add(projectile.ProjectileId);
        }

        return drawn.Where(id => !live.Contains(id)).ToArray();
    }

    public static Color SideColor(string? side)
    {
        return side == LobbySides.Protect ? new Color(0.3f, 0.6f, 1f) : new Color(1f, 0.55f, 0.2f);
    }

    public static string StatusFor(ProtocolMessage state, int playerId)
    {
        var players = state.Players ?? [];
        var self = players.FirstOrDefault(player => player.PlayerId == playerId);
        if (self is null)
        {
            return $"Joined playerId={playerId}. Ready with Enter.";
        }

        var lines = new List<string> { $"Phase: {state.Phase}  Side: {self.Side}" };
        if (state.Phase == MatchPhases.MatchStart && self.Character is null)
        {
            var taken = players
                .Where(player => player.Side == self.Side && player.Character is not null)
                .Select(player => player.Character)
                .ToHashSet();
            var options = Characters.All.Select((character, index) =>
                $"{index + 1} {character.Name} ({character.Role}){(taken.Contains(character.Id) ? " [taken]" : "")}");
            lines.Add("Pick: " + string.Join("   ", options));
        }

        if (state.Phase == MatchPhases.MatchStart)
        {
            var team = players
                .Where(player => player.Side == self.Side)
                .Select(player => $"{player.Name}: {Characters.Find(player.Character)?.Name ?? "picking"}");
            lines.Add("Team: " + string.Join(", ", team));
        }

        if (self.OnMap != true)
        {
            lines.Add("Waiting for the next round.");
        }
        else if (IsDead(state, self))
        {
            lines.Add("Dead until next round");
        }
        else if (Characters.Find(self.Character) is { } character)
        {
            lines.Add($"{character.Name}  {self.Health}/{self.MaxHealth}  LMB {character.AttackName}");
        }

        return string.Join("\n", lines);
    }

    public float HealthFraction(int playerId)
    {
        return _markers.TryGetValue(playerId, out var marker) ? marker.Fraction : 0;
    }

    /// <summary>
    /// Max health for an overhead bar. Snapshot max wins so item health matches the HUD.
    /// A missing snapshot max falls back to that character's catalog health.
    /// </summary>
    internal static int OverheadMaxHealth(int? snapshotMax, int catalogHealth)
    {
        return snapshotMax is { } max && max > 0 ? max : Math.Max(1, catalogHealth);
    }

    /// <summary>
    /// Overhead fill width as a 0-1 fraction of current health over max health.
    /// </summary>
    internal static float OverheadHealthFraction(int? health, int? snapshotMax, int catalogHealth)
    {
        return (float)MatchHudModel.HealthFractionOf(health, OverheadMaxHealth(snapshotMax, catalogHealth));
    }

    /// <summary>
    /// Left-aligned fill pose for an overhead bar. Width follows health, and Scale stays 1
    /// so the fill stays a uniform quad in front of the track.
    /// </summary>
    internal static (float Width, float CenterX) OverheadFillPose(float fraction)
    {
        var clamped = Math.Clamp(fraction, 0f, 1f);
        var width = BarWidth * clamped;
        return (width, (-BarWidth / 2f) + (width / 2f));
    }

    // Overlay bars disable depth testing, so Godot draws them by distance.
    // A shorter fill can sort behind the full-width track and vanish after a
    // partial hit. A higher fill priority keeps the current-health quad in front.
    internal const int OverheadFillRenderPriority = 1;

    public void Apply(ProtocolMessage state, int playerId)
    {
        var seen = new HashSet<int>();
        foreach (var player in state.Players ?? [])
        {
            var character = Characters.Find(player.Character);
            if (player.PlayerId == playerId && _cooldown is not null)
            {
                _cooldown.Visible = ShowScreenChrome && character is not null && state.Phase == MatchPhases.RoundLive && player.Alive == true;
                if (character is not null)
                {
                    _cooldown.Value = 1 - Math.Clamp((player.Cooldown ?? 0) / character.CooldownSeconds, 0, 1);
                }
            }

            ApplyNameAndFacing(state, player, playerId);

            if (player.OnMap != true || player.X is null || player.Y is null || character is null || IsDead(state, player)
                || state.Phase != MatchPhases.RoundLive)
            {
                continue;
            }

            seen.Add(player.PlayerId);
            if (!_markers.TryGetValue(player.PlayerId, out var marker))
            {
                marker = CreateMarker(character, player, playerId, state, player.AttackCount ?? 0);
                _markers[player.PlayerId] = marker;
            }

            marker.Root.Position = ArenaCamera.WorldFromMap(player.X.Value, player.Y.Value, ArenaCamera.OverlayHeight + 0.6);
            marker.FillMaterial.SetShaderParameter("albedo_color", TeamBarColor(state, player, playerId));
            marker.NameLabel.Visible = false;
            var fraction = OverheadHealthFraction(player.Health, player.MaxHealth, character.Health);
            marker.Fraction = fraction;
            var (width, centerX) = OverheadFillPose(fraction);
            if (marker.Fill.Mesh is QuadMesh fillMesh)
            {
                fillMesh.Size = new Vector2(Math.Max(width, 0.001f), 0.24f);
            }

            marker.Fill.Scale = Vector3.One;
            marker.Fill.Position = new Vector3(centerX, 0, 0.01f);
            marker.Fill.Visible = fraction > 0f;

            marker.AttackCount = player.AttackCount ?? 0;
        }

        foreach (var id in _markers.Keys.Where(id => !seen.Contains(id)).ToArray())
        {
            _markers[id].Root.QueueFree();
            _markers.Remove(id);
        }

        foreach (var id in _names.Keys.Where(id => (state.Players ?? []).All(player => player.PlayerId != id || player.OnMap != true)).ToArray())
        {
            _names[id].QueueFree();
            _names.Remove(id);
            if (_characters.Remove(id, out var characterLabel))
            {
                characterLabel.QueueFree();
            }

            if (_aimRings.Remove(id, out var ring))
            {
                ring.QueueFree();
            }
        }

        ApplyProjectiles(state, playerId, state.Projectiles ?? []);
        ApplyRangeMarks(state, playerId, DateTime.UtcNow, motion: null);
    }

    public void ApplyMotion(InterpolatedMotion motion, ProtocolMessage state, int playerId)
    {
        foreach (var player in state.Players ?? [])
        {
            if (!motion.Players.TryGetValue(player.PlayerId, out var point))
            {
                continue;
            }

            if (_markers.TryGetValue(player.PlayerId, out var marker))
            {
                marker.Root.Position = ArenaCamera.WorldFromMap(point.X, point.Y, ArenaCamera.OverlayHeight + 0.6);
            }

            if (_names.TryGetValue(player.PlayerId, out var label))
            {
                label.Position = ArenaCamera.WorldFromMap(point.X, point.Y, ArenaCamera.OverlayHeight + 1.575);
            }

            if (_characters.TryGetValue(player.PlayerId, out var characterLabel))
            {
                characterLabel.Position = ArenaCamera.WorldFromMap(point.X, point.Y, ArenaCamera.OverlayHeight + 1.08);
            }

            if (_aimRings.TryGetValue(player.PlayerId, out var ring))
            {
                ring.Position = ArenaCamera.WorldFromMap(point.X, point.Y, AimRingHeight);
            }
        }

        ApplyRangeMarks(state, playerId, DateTime.UtcNow, motion);

        var latest = motion.Arena ?? state;
        DropOmittedProjectiles(latest);
        foreach (var projectile in latest.Projectiles ?? [])
        {
            if (!_projectiles.TryGetValue(projectile.ProjectileId, out var mesh))
            {
                continue;
            }

            var point = motion.Projectiles.TryGetValue(projectile.ProjectileId, out var interpolated)
                ? interpolated
                : new MapPoint(projectile.X, projectile.Y);
            mesh.Position = ArenaCamera.WorldFromMap(point.X, point.Y, 1.05);
        }

    }

    public void ApplySight(SightOrigin origin, ProtocolMessage state)
    {
        foreach (var player in state.Players ?? [])
        {
            if (player.OnMap != true || player.X is null || player.Y is null)
            {
                continue;
            }

            var shown = WallSight.ShowsAny(origin, player.X.Value, player.Y.Value);
            if (_names.TryGetValue(player.PlayerId, out var name))
            {
                name.Visible = shown;
            }

            if (_characters.TryGetValue(player.PlayerId, out var character))
            {
                character.Visible = shown;
            }

            if (_markers.TryGetValue(player.PlayerId, out var marker))
            {
                marker.Root.Visible = shown;
                WallSightDraw.ApplyNodeSight(marker.Root, origin, clip: true);
            }

            if (_aimRings.TryGetValue(player.PlayerId, out var ring))
            {
                ring.Visible = shown;
                WallSightDraw.ApplyMeshSight(ring, origin, clip: true);
            }
        }

        foreach (var projectile in _projectiles.Values)
        {
            WallSightDraw.ApplyMeshSight(projectile, origin, clip: true);
        }

        if (_rangeMark is not null)
        {
            WallSightDraw.ApplyMeshSight(_rangeMark, origin, clip: true);
        }

        if (_rangeMarkTarget is not null)
        {
            WallSightDraw.ApplyMeshSight(_rangeMarkTarget, origin, clip: true);
        }
    }

    internal void BindHud(MatchHudModel hud)
    {
        _hud = hud;
    }

    private void ApplyProjectiles(ProtocolMessage state, int playerId, List<ProjectileState> projectiles)
    {
        foreach (var projectile in projectiles)
        {
            if (!_projectiles.TryGetValue(projectile.ProjectileId, out var mesh))
            {
                var radius = DrawnProjectileRadius(projectile.Character);
                mesh = new MeshInstance3D
                {
                    Mesh = new SphereMesh { Radius = radius, Height = radius * 2 },
                    MaterialOverride = WallSightDraw.ClipMaterial(ProjectileColor(state, projectile.OwnerId, playerId), noDepthTest: false, transparent: false),
                };
                AddChild(mesh);
                _projectiles[projectile.ProjectileId] = mesh;
            }

            if (mesh.MaterialOverride is ShaderMaterial material)
            {
                material.SetShaderParameter("albedo_color", ProjectileColor(state, projectile.OwnerId, playerId));
            }

            mesh.Position = ArenaCamera.WorldFromMap(projectile.X, projectile.Y, 1.05);
        }

        DropOmittedProjectiles(state);
    }

    private void DropOmittedProjectiles(ProtocolMessage latest)
    {
        foreach (var id in OmittedProjectileIds(_projectiles.Keys, latest))
        {
            _projectiles[id].QueueFree();
            _projectiles.Remove(id);
        }
    }

    private void ApplyRangeMarks(ProtocolMessage state, int localId, DateTime utcNow, InterpolatedMotion? motion)
    {
        _rangeMarks.Apply(state, localId, utcNow);
        var self = state.Players?.FirstOrDefault(player => player.PlayerId == localId);
        if (!_rangeMarks.Visible
            || self is null
            || self.X is null
            || self.Y is null
            || !RangeMarkRules.ShowsMarksForViewer(localCaster: true, self.Character, _rangeMarks.Slot))
        {
            ClearRangeMarks();
            return;
        }

        var spec = RangeMarkRules.Spec(
            self.Character,
            _rangeMarks.Slot,
            RangeMarkRules.ItemRange(self.Items),
            _rangeMarks.HeldSeconds(utcNow));
        if (spec.Shape == RangeMarkShape.None)
        {
            ClearRangeMarks();
            return;
        }

        var x = self.X.Value;
        var y = self.Y.Value;
        if (motion is not null && motion.Players.TryGetValue(localId, out var point))
        {
            x = point.X;
            y = point.Y;
        }

        DrawRangeMark(self, spec, x, y);
    }

    private void DrawRangeMark(SessionPlayer player, RangeMarkSpec spec, double x, double y)
    {
        var aimX = player.AimX ?? x;
        var aimY = player.AimY ?? y;
        var angle = Mathf.Atan2((float)(aimY - y), (float)(aimX - x));
        var previous = _rangeMark;
        var previousTarget = _rangeMarkTarget;
        _rangeMark = null;
        _rangeMarkTarget = null;

        switch (spec.Shape)
        {
            case RangeMarkShape.Cone:
                _rangeMark = AddSector(x, y, angle, spec.ArcDegrees, spec.RangeMeters);
                break;
            case RangeMarkShape.Circle:
                _rangeMark = AddSector(x, y, 0, 360, spec.RangeMeters);
                break;
            case RangeMarkShape.Line:
                _rangeMark = AddLine(x, y, angle, spec.RangeMeters, Math.Max(0.45, spec.RadiusMeters * 2));
                break;
            case RangeMarkShape.Ground:
                _rangeMark = AddRing(x, y, spec.RangeMeters);
                var target = ClampAim(x, y, aimX, aimY, spec.RangeMeters);
                _rangeMarkTarget = AddSector(target.X, target.Y, 0, 360, spec.RadiusMeters);
                break;
        }

        previous?.QueueFree();
        previousTarget?.QueueFree();
    }

    private MeshInstance3D AddSector(double x, double y, float angle, double arcDegrees, double rangeMeters)
    {
        var half = Mathf.DegToRad((float)arcDegrees / 2);
        var range = (float)rangeMeters;
        var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        var segments = arcDegrees >= 359 ? 24 : 12;
        for (var i = 0; i < segments; i++)
        {
            var a = angle - half + (2 * half * i / segments);
            var b = angle - half + (2 * half * (i + 1) / segments);
            surface.AddVertex(Vector3.Zero);
            surface.AddVertex(new Vector3(Mathf.Cos(a) * range, 0, Mathf.Sin(a) * range));
            surface.AddVertex(new Vector3(Mathf.Cos(b) * range, 0, Mathf.Sin(b) * range));
        }

        return AddMarkMesh(surface.Commit(), x, y);
    }

    private MeshInstance3D AddLine(double x, double y, float angle, double rangeMeters, double widthMeters)
    {
        var range = (float)rangeMeters;
        var half = (float)widthMeters / 2;
        var cos = Mathf.Cos(angle);
        var sin = Mathf.Sin(angle);
        var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        var nearLeft = new Vector3(-sin * half, 0, cos * half);
        var nearRight = new Vector3(sin * half, 0, -cos * half);
        var farLeft = new Vector3((cos * range) - (sin * half), 0, (sin * range) + (cos * half));
        var farRight = new Vector3((cos * range) + (sin * half), 0, (sin * range) - (cos * half));
        surface.AddVertex(nearLeft);
        surface.AddVertex(farLeft);
        surface.AddVertex(farRight);
        surface.AddVertex(nearLeft);
        surface.AddVertex(farRight);
        surface.AddVertex(nearRight);
        return AddMarkMesh(surface.Commit(), x, y);
    }

    private MeshInstance3D AddRing(double x, double y, double rangeMeters)
    {
        var outer = (float)rangeMeters;
        var inner = Math.Max(0.05f, outer - 0.12f);
        var mesh = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = inner, OuterRadius = outer },
            MaterialOverride = RangeMarkMaterial(),
            Position = ArenaCamera.WorldFromMap(x, y, SwingHeight),
        };
        AddChild(mesh);
        return mesh;
    }

    private MeshInstance3D AddMarkMesh(Mesh mesh, double x, double y)
    {
        var instance = new MeshInstance3D
        {
            Mesh = mesh,
            MaterialOverride = RangeMarkMaterial(),
            Position = AttachedEffectPosition(x, y),
        };
        AddChild(instance);
        return instance;
    }

    private static ShaderMaterial RangeMarkMaterial()
    {
        return WallSightDraw.ClipMaterial(RangeMarkBlue, OverlayNoDepthTest, transparent: true);
    }

    private static (double X, double Y) ClampAim(double x, double y, double aimX, double aimY, double range)
    {
        var dx = aimX - x;
        var dy = aimY - y;
        var distance = Math.Sqrt((dx * dx) + (dy * dy));
        if (distance <= range || distance < 1e-6)
        {
            return (aimX, aimY);
        }

        return (x + (dx / distance * range), y + (dy / distance * range));
    }

    private void ClearRangeMarks()
    {
        if (_rangeMark is not null)
        {
            _rangeMark.QueueFree();
            _rangeMark = null;
        }

        if (_rangeMarkTarget is not null)
        {
            _rangeMarkTarget.QueueFree();
            _rangeMarkTarget = null;
        }
    }

    private Marker CreateMarker(Character character, SessionPlayer player, int localId, ProtocolMessage state, int attackCount)
    {
        var root = new Node3D();
        var facing = new Node3D
        {
            RotationDegrees = new Vector3(
                -(float)ArenaMap.CameraPitchDownDegrees,
                (float)ArenaMap.CameraYawDegrees,
                0),
        };
        root.AddChild(facing);
        facing.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(BarWidth, 0.24f) },
            MaterialOverride = WallSightDraw.ClipMaterial(new Color(0.1f, 0.1f, 0.1f), OverlayNoDepthTest, transparent: false),
        });
        var fillMaterial = WallSightDraw.ClipMaterial(TeamBarColor(state, player, localId), OverlayNoDepthTest, transparent: false);
        fillMaterial.RenderPriority = OverheadFillRenderPriority;
        var fill = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(BarWidth, 0.24f) },
            MaterialOverride = fillMaterial,
        };
        facing.AddChild(fill);
        var nameLabel = new Label3D
        {
            Text = MatchHudModel.BodyLabel(player),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Position = new Vector3(0, 0.525f, 0),
            FontSize = 48,
            PixelSize = 0.01f,
        };
        root.AddChild(nameLabel);
        AddChild(root);
        return new Marker(root, fill, fillMaterial, nameLabel) { AttackCount = attackCount };
    }

    private void ApplyNameAndFacing(ProtocolMessage state, SessionPlayer player, int localId)
    {
        if (player.OnMap != true || player.X is null || player.Y is null)
        {
            return;
        }

        if (!_names.TryGetValue(player.PlayerId, out var label))
        {
            label = new Label3D
            {
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                FontSize = 42,
                PixelSize = 0.01f,
            };
            AddChild(label);
            _names[player.PlayerId] = label;
        }

        label.Text = MatchHudModel.Ellipsize(player.Name);
        label.Position = ArenaCamera.WorldFromMap(player.X.Value, player.Y.Value, ArenaCamera.OverlayHeight + 1.575);

        var characterName = Characters.Find(player.Character)?.Name;
        if (characterName is null)
        {
            if (_characters.Remove(player.PlayerId, out var hiddenCharacter))
            {
                hiddenCharacter.QueueFree();
            }
        }
        else
        {
            if (!_characters.TryGetValue(player.PlayerId, out var characterLabel))
            {
                characterLabel = new Label3D
                {
                    Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                    FontSize = 28,
                    PixelSize = 0.01f,
                };
                AddChild(characterLabel);
                _characters[player.PlayerId] = characterLabel;
            }

            characterLabel.Text = characterName;
            characterLabel.Position = ArenaCamera.WorldFromMap(player.X.Value, player.Y.Value, ArenaCamera.OverlayHeight + 1.08);
        }

        var living = state.Phase != MatchPhases.RoundLive || player.Alive == true;
        if (!living)
        {
            if (_aimRings.Remove(player.PlayerId, out var hidden))
            {
                hidden.QueueFree();
            }

            return;
        }

        var ringColor = AimRingColor(player.PlayerId == localId, TeamBarColor(state, player, localId));
        if (!_aimRings.TryGetValue(player.PlayerId, out var ring))
        {
            ring = new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = AimRingInnerRadius, OuterRadius = AimRingOuterRadius },
                MaterialOverride = FloorRingMaterial(ringColor),
            };
            AddChild(ring);
            _aimRings[player.PlayerId] = ring;
        }

        ring.Position = ArenaCamera.WorldFromMap(player.X.Value, player.Y.Value, AimRingHeight);
        if (ring.MaterialOverride is ShaderMaterial material)
        {
            material.SetShaderParameter("albedo_color", ringColor);
        }
    }

    private Color TeamBarColor(ProtocolMessage state, SessionPlayer player, int localId)
    {
        if (_hud is not null)
        {
            return player.PlayerId == localId || MatchHudModel.TeamColor(state, player, localId) == MatchHudModel.TeamBlue
                ? MatchHudModel.TeamBlue
                : MatchHudModel.TeamRed;
        }

        return SideColor(player.Side);
    }

    private Color ProjectileColor(ProtocolMessage state, int ownerId, int localId)
    {
        var owner = state.Players?.FirstOrDefault(player => player.PlayerId == ownerId);
        return owner is null ? new Color(1f, 0.95f, 0.5f) : TeamBarColor(state, owner, localId);
    }

    private static StandardMaterial3D Flat(Color color)
    {
        return new StandardMaterial3D
        {
            AlbedoColor = color,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            NoDepthTest = OverlayNoDepthTest,
        };
    }

    private sealed class Marker(Node3D root, MeshInstance3D fill, ShaderMaterial fillMaterial, Label3D nameLabel)
    {
        public Node3D Root { get; } = root;

        public MeshInstance3D Fill { get; } = fill;

        public ShaderMaterial FillMaterial { get; } = fillMaterial;

        public Label3D NameLabel { get; } = nameLabel;

        public float Fraction { get; set; } = 1f;

        public int AttackCount { get; set; }
    }
}
