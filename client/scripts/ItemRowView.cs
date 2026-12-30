using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

/// <summary>
/// Live-round item names at the reserved bottom-left HUD slot.
/// Hover is allowed. Clicks stay off during play.
/// </summary>
internal sealed partial class ItemRowView : Control
{
    private Label? _items;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Size = new Vector2(1280, 720);
        _items = new Label
        {
            Position = new Vector2(40, 640),
            Size = new Vector2(360, 48),
            HorizontalAlignment = HorizontalAlignment.Left,
            MouseFilter = MouseFilterEnum.Stop,
        };
        _items.AddThemeFontSizeOverride("font_size", 14);
        AddChild(_items);
    }

    public void Apply(ProtocolMessage? store, int playerId, string? phase)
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
}
