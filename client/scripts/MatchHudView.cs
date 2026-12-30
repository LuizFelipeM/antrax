using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

/// <summary>
/// Screen HUD laid out for 1280 by 720. Every control ignores the mouse
/// so a click over the HUD still reaches the arena.
/// </summary>
internal sealed partial class MatchHudView : CanvasLayer
{
    private Label? _score;
    private Label? _round;
    private Label? _timer;
    private Label? _role;
    private Label? _bomb;
    private ProgressBar? _bombProgress;
    private Label? _character;
    private Label? _health;
    private ProgressBar? _healthBar;
    private ProgressBar? _cooldown;
    private Label? _feedback;
    private Label? _banner;
    private Label? _intermission;
    private Label? _match;
    private Label? _pick;
    private Label? _roundStart;
    private Label? _spectate;
    private Label? _yourMarkers;
    private Label? _enemyMarkers;
    private Label? _bombArrow;
    private Label? _items;
    private readonly List<Label> _skillIcons = [];
    private Label? _passiveIcon;
    private Control? _root;
    private Control? _layout;

    public override void _Ready()
    {
        _root = new Control
        {
            AnchorRight = 1,
            AnchorBottom = 1,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        AddChild(_root);
        _layout = new Control
        {
            Size = new Vector2(1280, 720),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _root.AddChild(_layout);

        _score = AddLabel(new Vector2(390, 12), new Vector2(500, 28), 22, HorizontalAlignment.Center);
        _yourMarkers = AddLabel(new Vector2(250, 12), new Vector2(130, 28), 16, HorizontalAlignment.Right);
        _enemyMarkers = AddLabel(new Vector2(900, 12), new Vector2(130, 28), 16, HorizontalAlignment.Left);
        _round = AddLabel(new Vector2(390, 40), new Vector2(500, 22), 16, HorizontalAlignment.Center);
        _timer = AddLabel(new Vector2(390, 62), new Vector2(500, 28), 22, HorizontalAlignment.Center);
        _role = AddLabel(new Vector2(340, 92), new Vector2(600, 22), 16, HorizontalAlignment.Center);
        _bomb = AddLabel(new Vector2(340, 116), new Vector2(600, 44), 14, HorizontalAlignment.Center);
        _bombProgress = AddBar(new Vector2(490, 162), new Vector2(300, 10));
        _banner = AddLabel(new Vector2(340, 190), new Vector2(600, 90), 22, HorizontalAlignment.Center);
        _intermission = AddLabel(new Vector2(360, 190), new Vector2(560, 110), 16, HorizontalAlignment.Center);
        _roundStart = AddLabel(new Vector2(390, 300), new Vector2(500, 70), 28, HorizontalAlignment.Center);
        _pick = AddLabel(new Vector2(340, 240), new Vector2(600, 220), 16, HorizontalAlignment.Center);
        _match = AddLabel(new Vector2(340, 220), new Vector2(600, 240), 20, HorizontalAlignment.Center);
        _spectate = AddLabel(new Vector2(240, 640), new Vector2(800, 24), 16, HorizontalAlignment.Center);
        _feedback = AddLabel(new Vector2(340, 560), new Vector2(600, 24), 16, HorizontalAlignment.Center);
        _character = AddLabel(new Vector2(440, 600), new Vector2(400, 22), 16, HorizontalAlignment.Center);
        _health = AddLabel(new Vector2(440, 622), new Vector2(400, 18), 14, HorizontalAlignment.Center);
        _healthBar = AddBar(new Vector2(440, 642), new Vector2(400, 14));
        _cooldown = AddBar(new Vector2(440, 660), new Vector2(400, 10));
        _bombArrow = AddRootLabel(Vector2.Zero, new Vector2(24, 24), 20, HorizontalAlignment.Center);
        _items = AddLabel(new Vector2(40, 640), new Vector2(360, 48), 14, HorizontalAlignment.Left);
        _items.MouseFilter = Control.MouseFilterEnum.Stop;
        BuildSkillBar();
        Visible = false;
    }

    public void Apply(MatchHudModel hud, Camera3D? camera, Vector3? bombWorld, Vector2 viewport)
    {
        if (_score is null || _timer is null)
        {
            return;
        }

        ScaleLayout(viewport);
        _score.Text = hud.ScoreText;
        _round!.Text = hud.RoundLabel;
        _timer.Text = hud.TimerText;
        _timer.Modulate = hud.TimerRed ? new Color(1f, 0.25f, 0.2f) : Colors.White;
        _role!.Text = hud.RoleText;
        _bomb!.Text = hud.BombText;
        _bombProgress!.Visible = hud.BombProgressVisible;
        _bombProgress.Value = hud.BombProgress;
        _yourMarkers!.Text = string.Join(" ", hud.YourMarkers.Select(marker => marker.Dimmed ? "○" : "●"));
        _enemyMarkers!.Text = string.Join(" ", hud.EnemyMarkers.Select(marker => marker.Dimmed ? "○" : "●"));
        _banner!.Text = hud.Banner ?? "";
        _banner.Visible = hud.Banner is not null;
        _intermission!.Text = hud.IntermissionPanel ?? "";
        _intermission.Visible = hud.IntermissionPanel is not null;
        _match!.Text = hud.MatchPanel ?? "";
        _match.Visible = hud.MatchPanel is not null;
        _pick!.Text = hud.PickPanel ?? "";
        _pick.Visible = hud.PickPanel is not null;
        _roundStart!.Text = hud.RoundStart ?? "";
        _roundStart.Visible = hud.RoundStart is not null;
        _spectate!.Text = hud.SpectateLabel ?? "";
        _spectate.Visible = hud.SpectateLabel is not null;
        _feedback!.Text = hud.Feedback;
        _character!.Text = hud.CharacterText;
        _health!.Text = hud.HealthText;
        _healthBar!.Value = hud.HealthFraction;
        _cooldown!.Value = hud.CooldownFraction;
        ApplySkillBar(hud);
        _character.Visible = hud.LocalBarsVisible;
        _health.Visible = hud.LocalBarsVisible;
        _healthBar.Visible = hud.LocalBarsVisible;
        _cooldown.Visible = hud.LocalBarsVisible;
        PlaceBombArrow(camera, bombWorld, viewport);
    }

    public void ApplyItems(ProtocolMessage? store, int playerId, string? phase)
    {
        if (_items is null)
        {
            return;
        }

        var live = phase == MatchPhases.RoundLive;
        var mine = store?.StorePlayers?.FirstOrDefault(player => player.PlayerId == playerId);
        var owned = mine?.Items ?? [];
        _items.Visible = live && owned.Count > 0;
        if (!_items.Visible)
        {
            _items.Text = "";
            _items.TooltipText = "";
            return;
        }

        var names = owned.Select(id => store?.Catalog?.FirstOrDefault(entry => entry.Id == id)?.Name ?? id);
        _items.Text = string.Join(" · ", names);
        _items.TooltipText = string.Join(
            "\n",
            owned.Select(id =>
            {
                var entry = store?.Catalog?.FirstOrDefault(item => item.Id == id);
                return entry is null ? id : $"{entry.Name}: {StoreView.EffectText(entry)}";
            }));
    }

    public void SetShown(bool shown)
    {
        Visible = shown;
    }

    private void PlaceBombArrow(Camera3D? camera, Vector3? bombWorld, Vector2 viewport)
    {
        if (_bombArrow is null)
        {
            return;
        }

        if (camera is null || bombWorld is null || viewport.X < 2 || viewport.Y < 2)
        {
            _bombArrow.Visible = false;
            return;
        }

        var screen = camera.UnprojectPosition(bombWorld.Value);
        var onScreen = screen.X >= 0 && screen.Y >= 0 && screen.X <= viewport.X && screen.Y <= viewport.Y
            && !camera.IsPositionBehind(bombWorld.Value);
        if (onScreen)
        {
            _bombArrow.Visible = false;
            return;
        }

        var center = viewport * 0.5f;
        var dir = screen - center;
        if (dir.LengthSquared() < 0.001f)
        {
            dir = Vector2.Right;
        }

        dir = dir.Normalized();
        var edge = center + (dir * (Mathf.Min(center.X, center.Y) - 18));
        _bombArrow.Visible = true;
        _bombArrow.Position = edge;
        _bombArrow.Text = "➤";
        _bombArrow.Rotation = dir.Angle();
    }

    private void ScaleLayout(Vector2 viewport)
    {
        if (_layout is null || viewport.X < 2 || viewport.Y < 2)
        {
            return;
        }

        var scale = Mathf.Min(viewport.X / 1280f, viewport.Y / 720f);
        _layout.Scale = new Vector2(scale, scale);
        _layout.Position = new Vector2((viewport.X - (1280f * scale)) / 2f, (viewport.Y - (720f * scale)) / 2f);
    }

    private Label AddLabel(Vector2 position, Vector2 size, int fontSize, HorizontalAlignment align)
    {
        var label = CreateLabel(position, size, fontSize, align);
        _layout!.AddChild(label);
        return label;
    }

    private Label AddRootLabel(Vector2 position, Vector2 size, int fontSize, HorizontalAlignment align)
    {
        var label = CreateLabel(position, size, fontSize, align);
        _root!.AddChild(label);
        return label;
    }

    private static Label CreateLabel(Vector2 position, Vector2 size, int fontSize, HorizontalAlignment align)
    {
        var label = new Label
        {
            Position = position,
            Size = size,
            HorizontalAlignment = align,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        return label;
    }

    private void BuildSkillBar()
    {
        _passiveIcon = MakeIcon(new Vector2(250, 668), new Vector2(36, 36), 11);
        var labels = new[] { "LMB", "RMB", "Q", "E", "SP", "F" };
        for (var i = 0; i < labels.Length; i++)
        {
            _skillIcons.Add(MakeIcon(new Vector2(300 + (i * 70), 662), new Vector2(64, 48), 12));
            _skillIcons[i].Text = labels[i];
        }
    }

    private Label MakeIcon(Vector2 position, Vector2 size, int fontSize)
    {
        var label = CreateLabel(position, size, fontSize, HorizontalAlignment.Center);
        label.VerticalAlignment = VerticalAlignment.Center;
        label.MouseFilter = Control.MouseFilterEnum.Pass;
        _layout!.AddChild(label);
        return label;
    }

    private void ApplySkillBar(MatchHudModel hud)
    {
        var shown = hud.LocalBarsVisible;
        if (_passiveIcon is not null)
        {
            _passiveIcon.Visible = shown;
            _passiveIcon.Text = Skills.PassiveName(hud.LocalCharacterId);
            _passiveIcon.TooltipText = Skills.PassiveHover(hud.LocalCharacterId);
            _passiveIcon.Modulate = hud.LocalCharges > 0 ? Colors.White : new Color(0.85f, 0.85f, 0.85f);
        }

        var names = new[] { "lmb", "rmb", "q", "e", "space", "f" };
        for (var i = 0; i < _skillIcons.Count; i++)
        {
            var icon = _skillIcons[i];
            icon.Visible = shown;
            if (i == 0)
            {
                var character = Characters.Find(hud.LocalCharacterId);
                icon.Text = hud.LocalAttackCooldown > 0.05 ? $"{hud.LocalAttackCooldown:0.0}" : "LMB";
                icon.TooltipText = character is null ? "Basic attack" : $"{character.AttackName}. {character.Damage} damage.";
                icon.Modulate = hud.LocalAttackCooldown > 0.05 ? new Color(0.55f, 0.55f, 0.55f) : Colors.White;
                continue;
            }

            var slot = names[i];
            var left = hud.LocalSkillCooldowns[i - 1];
            var skill = Skills.For(hud.LocalCharacterId, slot);
            icon.Text = left > 0.05 ? $"{left:0.0}" : skill.Name;
            icon.TooltipText = Skills.Hover(hud.LocalCharacterId, slot);
            icon.Modulate = left > 0.05 ? new Color(0.55f, 0.55f, 0.55f) : Colors.White;
        }
    }

    private ProgressBar AddBar(Vector2 position, Vector2 size)
    {
        var bar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = 1,
            Value = 0,
            ShowPercentage = false,
            Position = position,
            Size = size,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _layout!.AddChild(bar);
        return bar;
    }
}
