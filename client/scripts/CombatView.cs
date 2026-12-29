using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

/// <summary>
/// Draws the combat state the server reports: health bars, projectiles, swings, and dead markers.
/// </summary>
public partial class CombatView : Node3D
{
    private const float BarWidth = 1.2f;
    private const double SwingSeconds = 0.15;

    // PrismMesh stands on Y with the apex at +Y. Pitch lays that apex onto the floor.
    internal static readonly Vector3 AimMarkerSize = new(0.35f, 0.7f, 0.08f);

    private readonly Dictionary<int, Marker> _markers = [];
    private readonly Dictionary<int, MeshInstance3D> _projectiles = [];
    private readonly List<(MeshInstance3D Mesh, double Left)> _swings = [];
    private ProgressBar? _cooldown;
    private readonly Dictionary<int, MeshInstance3D> _arrows = [];
    private readonly Dictionary<int, Label3D> _names = [];
    private readonly Dictionary<int, Label3D> _characters = [];
    private MatchHudModel? _hud;

    public bool ShowScreenChrome { get; set; } = true;

    public int ProjectileCount => _projectiles.Count;

    public int SwingCount => _swings.Count;

    public double CooldownShown => _cooldown?.Value ?? 0;

    /// <summary>
    /// Lays the aim prism on the floor so the apex points along FacingOf.
    /// </summary>
    internal static Vector3 AimMarkerRotation(Vector2 facing)
    {
        return new Vector3(Mathf.Pi / 2f, Mathf.Atan2(facing.X, facing.Y), 0f);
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

    public override void _Process(double delta)
    {
        for (var i = _swings.Count - 1; i >= 0; i--)
        {
            var (mesh, left) = _swings[i];
            left -= delta;
            if (left <= 0)
            {
                mesh.QueueFree();
                _swings.RemoveAt(i);
                continue;
            }

            _swings[i] = (mesh, left);
        }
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
        return _markers.TryGetValue(playerId, out var marker) ? marker.Fill.Scale.X : 0;
    }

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

            marker.Root.Position = ArenaCamera.WorldFromMap(player.X.Value, player.Y.Value, ArenaCamera.BodyHeight + 0.4);
            marker.FillMaterial.AlbedoColor = TeamBarColor(state, player, playerId);
            marker.NameLabel.Visible = false;
            var max = Math.Max(1, player.MaxHealth ?? character.Health);
            var fraction = Math.Clamp((float)(player.Health ?? 0) / max, 0.001f, 1f);
            marker.Fill.Scale = new Vector3(fraction, 1, 1);
            marker.Fill.Position = new Vector3(-BarWidth * (1 - fraction) / 2, 0, 0.01f);

            var count = player.AttackCount ?? 0;
            if (count > marker.AttackCount && character.Attack == AttackKind.Melee)
            {
                AddSwing(state, player, character, playerId);
            }

            marker.AttackCount = count;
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

            if (_arrows.Remove(id, out var arrow))
            {
                arrow.QueueFree();
            }
        }

        ApplyProjectiles(state, playerId, state.Projectiles ?? []);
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
                marker.Root.Position = ArenaCamera.WorldFromMap(point.X, point.Y, ArenaCamera.BodyHeight + 0.4);
            }

            if (_names.TryGetValue(player.PlayerId, out var label))
            {
                label.Position = ArenaCamera.WorldFromMap(point.X, point.Y, ArenaCamera.BodyHeight + 1.05);
            }

            if (_characters.TryGetValue(player.PlayerId, out var characterLabel))
            {
                characterLabel.Position = ArenaCamera.WorldFromMap(point.X, point.Y, ArenaCamera.BodyHeight + 0.72);
            }

            if (_arrows.TryGetValue(player.PlayerId, out var arrow))
            {
                arrow.Position = ArenaCamera.WorldFromMap(point.X, point.Y, 0.05);
            }
        }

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
            mesh.Position = ArenaCamera.WorldFromMap(point.X, point.Y, 0.7);
        }

        _ = playerId;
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
                var radius = (float)(Characters.Find(projectile.Character)?.ProjectileRadiusMeters ?? 0.2);
                mesh = new MeshInstance3D
                {
                    Mesh = new SphereMesh { Radius = radius, Height = radius * 2 },
                    MaterialOverride = Flat(ProjectileColor(state, projectile.OwnerId, playerId)),
                };
                AddChild(mesh);
                _projectiles[projectile.ProjectileId] = mesh;
            }

            if (mesh.MaterialOverride is StandardMaterial3D material)
            {
                material.AlbedoColor = ProjectileColor(state, projectile.OwnerId, playerId);
            }

            mesh.Position = ArenaCamera.WorldFromMap(projectile.X, projectile.Y, 0.7);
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

    private void AddSwing(ProtocolMessage state, SessionPlayer player, Character character, int localId)
    {
        var x = player.X!.Value;
        var y = player.Y!.Value;
        var angle = Mathf.Atan2((float)((player.AimY ?? y) - y), (float)((player.AimX ?? x) - x));
        var half = Mathf.DegToRad((float)character.ArcDegrees / 2);
        var range = (float)character.RangeMeters;
        var surface = new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        const int segments = 12;
        for (var i = 0; i < segments; i++)
        {
            var a = angle - half + (2 * half * i / segments);
            var b = angle - half + (2 * half * (i + 1) / segments);
            surface.AddVertex(Vector3.Zero);
            surface.AddVertex(new Vector3(Mathf.Cos(a) * range, 0, Mathf.Sin(a) * range));
            surface.AddVertex(new Vector3(Mathf.Cos(b) * range, 0, Mathf.Sin(b) * range));
        }

        var swing = TeamBarColor(state, player, localId);
        var material = Flat(new Color(swing.R, swing.G, swing.B, 0.45f));
        material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        material.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        var mesh = new MeshInstance3D
        {
            Mesh = surface.Commit(),
            MaterialOverride = material,
            Position = ArenaCamera.WorldFromMap(x, y, 0.1),
        };
        AddChild(mesh);
        _swings.Add((mesh, SwingSeconds));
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
            Mesh = new QuadMesh { Size = new Vector2(BarWidth, 0.16f) },
            MaterialOverride = Flat(new Color(0.1f, 0.1f, 0.1f)),
        });
        var fillMaterial = Flat(TeamBarColor(state, player, localId));
        var fill = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(BarWidth, 0.16f) },
            MaterialOverride = fillMaterial,
        };
        facing.AddChild(fill);
        var nameLabel = new Label3D
        {
            Text = MatchHudModel.BodyLabel(player),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Position = new Vector3(0, 0.35f, 0),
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
        label.Position = ArenaCamera.WorldFromMap(player.X.Value, player.Y.Value, ArenaCamera.BodyHeight + 1.05);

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
            characterLabel.Position = ArenaCamera.WorldFromMap(player.X.Value, player.Y.Value, ArenaCamera.BodyHeight + 0.72);
        }

        var living = state.Phase != MatchPhases.RoundLive || player.Alive == true;
        if (!living)
        {
            if (_arrows.Remove(player.PlayerId, out var hidden))
            {
                hidden.QueueFree();
            }

            return;
        }

        if (!_arrows.TryGetValue(player.PlayerId, out var arrow))
        {
            arrow = new MeshInstance3D
            {
                Mesh = new PrismMesh { Size = AimMarkerSize },
                MaterialOverride = Flat(TeamBarColor(state, player, localId)),
            };
            AddChild(arrow);
            _arrows[player.PlayerId] = arrow;
        }

        var facing = _hud?.FacingOf(player, player.Side) ?? new Vector2(player.Side == LobbySides.Protect ? -1 : 1, 0);
        arrow.Position = ArenaCamera.WorldFromMap(player.X.Value, player.Y.Value, 0.05);
        arrow.Rotation = AimMarkerRotation(facing);
        if (arrow.MaterialOverride is StandardMaterial3D material)
        {
            material.AlbedoColor = TeamBarColor(state, player, localId);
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
            NoDepthTest = true,
        };
    }

    private sealed class Marker(Node3D root, MeshInstance3D fill, StandardMaterial3D fillMaterial, Label3D nameLabel)
    {
        public Node3D Root { get; } = root;

        public MeshInstance3D Fill { get; } = fill;

        public StandardMaterial3D FillMaterial { get; } = fillMaterial;

        public Label3D NameLabel { get; } = nameLabel;

        public int AttackCount { get; set; }
    }
}
