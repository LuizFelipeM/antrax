using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

/// <summary>
/// Skill and basic-attack icons at the reserved bottom HUD slot.
/// The match HUD shell owns layout scale and visibility.
/// </summary>
internal sealed partial class SkillBarView : Control
{
    internal const float HudWidth = 1280f;
    internal const float PassiveWidth = 36f;
    internal const float SkillWidth = 64f;
    internal const float SkillStep = 70f;
    internal const float PassiveSkillGap = 14f;
    internal const int SkillCount = 6;

    // Same slot sizes and gaps as before. The row is only shifted so its
    // midpoint sits on the 1280 HUD center, under the health bar.
    internal static float NameRowWidth =>
        PassiveWidth + PassiveSkillGap + SkillWidth + ((SkillCount - 1) * SkillStep);

    internal static float NameRowLeft => (HudWidth - NameRowWidth) / 2f;

    internal static float NameRowCenterX => NameRowLeft + (NameRowWidth / 2f);

    internal static float PassiveX => NameRowLeft;

    internal static float SkillX(int index) => NameRowLeft + PassiveWidth + PassiveSkillGap + (index * SkillStep);

    private readonly List<SkillSlotView> _skillIcons = [];
    private readonly Dictionary<string, Texture2D> _textures = [];
    private SkillSlotView? _passiveIcon;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Size = new Vector2(1280, 720);
        _passiveIcon = MakeSlot(new Vector2(PassiveX, 668), new Vector2(PassiveWidth, 36), 11, key: null);
        var labels = new[] { "LMB", "RMB", "Q", "E", "SP", "F" };
        for (var i = 0; i < labels.Length; i++)
        {
            _skillIcons.Add(MakeSlot(new Vector2(SkillX(i), 662), new Vector2(SkillWidth, 48), 12, labels[i]));
        }
    }

    public void Apply(MatchHudModel hud)
    {
        var shown = hud.LocalBarsVisible;
        if (_passiveIcon is not null)
        {
            _passiveIcon.Visible = shown;
            var passiveName = Skills.PassiveName(hud.LocalCharacterId);
            _passiveIcon.SetIcon(LoadTexture(SkillBarIcons.PathFor(passiveName)));
            _passiveIcon.TooltipText = Skills.PassiveHover(hud.LocalCharacterId);
            _passiveIcon.SetCooldown(null);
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
                icon.SetIcon(LoadTexture(SkillBarIcons.PathFor(character?.AttackName)));
                icon.TooltipText = character is null ? "Basic attack" : $"{character.AttackName}. {character.Damage} damage.";
                var cooling = hud.LocalAttackCooldown > 0.05;
                icon.SetCooldown(cooling ? $"{hud.LocalAttackCooldown:0.0}" : null);
                icon.Modulate = cooling ? new Color(0.55f, 0.55f, 0.55f) : Colors.White;
                continue;
            }

            var slot = names[i];
            var left = hud.LocalSkillCooldowns[i - 1];
            var skill = Skills.For(hud.LocalCharacterId, slot);
            icon.SetIcon(LoadTexture(SkillBarIcons.PathFor(skill.Name)));
            var hover = Skills.Hover(hud.LocalCharacterId, slot);
            icon.TooltipText = slot == "rmb" ? $"{hover} Basic attack." : hover;
            var onCooldown = left > 0.05;
            icon.SetCooldown(onCooldown ? $"{left:0.0}" : null);
            icon.Modulate = onCooldown ? new Color(0.55f, 0.55f, 0.55f) : Colors.White;
        }
    }

    private SkillSlotView MakeSlot(Vector2 position, Vector2 size, int fontSize, string? key)
    {
        var slot = new SkillSlotView
        {
            Position = position,
            Size = size,
            MouseFilter = MouseFilterEnum.Pass,
        };
        slot.Build(size, fontSize, key);
        AddChild(slot);
        return slot;
    }

    private Texture2D? LoadTexture(string? resourcePath)
    {
        if (string.IsNullOrWhiteSpace(resourcePath))
        {
            return null;
        }

        if (_textures.TryGetValue(resourcePath, out var cached))
        {
            return cached;
        }

        Texture2D? texture = null;
        if (ResourceLoader.Exists(resourcePath))
        {
            texture = GD.Load<Texture2D>(resourcePath);
        }

        if (texture is null)
        {
            texture = LoadFromDisk(resourcePath);
        }

        if (texture is not null)
        {
            _textures[resourcePath] = texture;
        }

        return texture;
    }

    private static ImageTexture? LoadFromDisk(string resourcePath)
    {
        var filePath = ProjectSettings.GlobalizePath(resourcePath);
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return null;
        }

        var image = new Image();
        if (image.Load(filePath) != Error.Ok)
        {
            return null;
        }

        return ImageTexture.CreateFromImage(image);
    }

    private sealed partial class SkillSlotView : Control
    {
        private TextureRect? _icon;
        private Label? _key;
        private Label? _cooldown;

        public void Build(Vector2 size, int fontSize, string? key)
        {
            _icon = new TextureRect
            {
                Position = Vector2.Zero,
                Size = size,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            AddChild(_icon);

            if (!string.IsNullOrWhiteSpace(key))
            {
                _key = new Label
                {
                    Position = new Vector2(0, size.Y - 14),
                    Size = new Vector2(size.X, 14),
                    Text = key,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    MouseFilter = MouseFilterEnum.Ignore,
                };
                _key.AddThemeFontSizeOverride("font_size", fontSize);
                _key.AddThemeColorOverride("font_color", Colors.White);
                _key.AddThemeColorOverride("font_outline_color", Colors.Black);
                _key.AddThemeConstantOverride("outline_size", 4);
                AddChild(_key);
            }

            _cooldown = new Label
            {
                Position = Vector2.Zero,
                Size = size,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = MouseFilterEnum.Ignore,
                Visible = false,
            };
            _cooldown.AddThemeFontSizeOverride("font_size", fontSize);
            _cooldown.AddThemeColorOverride("font_color", Colors.White);
            _cooldown.AddThemeColorOverride("font_outline_color", Colors.Black);
            _cooldown.AddThemeConstantOverride("outline_size", 4);
            AddChild(_cooldown);
        }

        public void SetIcon(Texture2D? texture)
        {
            if (_icon is not null)
            {
                _icon.Texture = texture;
            }
        }

        public void SetCooldown(string? text)
        {
            if (_cooldown is null)
            {
                return;
            }

            _cooldown.Visible = text is not null;
            _cooldown.Text = text ?? "";
        }
    }
}
