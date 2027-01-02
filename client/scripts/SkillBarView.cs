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

    private readonly List<Label> _skillIcons = [];
    private Label? _passiveIcon;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Size = new Vector2(1280, 720);
        _passiveIcon = MakeIcon(new Vector2(PassiveX, 668), new Vector2(PassiveWidth, 36), 11);
        var labels = new[] { "LMB", "RMB", "Q", "E", "SP", "F" };
        for (var i = 0; i < labels.Length; i++)
        {
            _skillIcons.Add(MakeIcon(new Vector2(SkillX(i), 662), new Vector2(SkillWidth, 48), 12));
            _skillIcons[i].Text = labels[i];
        }
    }

    public void Apply(MatchHudModel hud)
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
            var hover = Skills.Hover(hud.LocalCharacterId, slot);
            icon.TooltipText = slot == "rmb" ? $"{hover} Basic attack." : hover;
            icon.Modulate = left > 0.05 ? new Color(0.55f, 0.55f, 0.55f) : Colors.White;
        }
    }

    private Label MakeIcon(Vector2 position, Vector2 size, int fontSize)
    {
        var label = new Label
        {
            Position = position,
            Size = size,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Pass,
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        AddChild(label);
        return label;
    }
}
