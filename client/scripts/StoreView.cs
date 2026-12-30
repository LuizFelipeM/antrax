using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

/// <summary>
/// Buy-phase store. Cash stays hidden unless this panel is open.
/// </summary>
internal sealed partial class StoreView : CanvasLayer
{
    private Control? _root;
    private Label? _cash;
    private Label? _save;
    private VBoxContainer? _catalog;
    private VBoxContainer? _owned;
    private Label? _status;
    private ProtocolMessage? _store;
    private int _playerId;
    private int? _giveTarget;

    public event Action<string, string, int?>? PurchaseRequested;

    public bool Open { get; private set; }

    public override void _Ready()
    {
        _root = new Control
        {
            AnchorRight = 1,
            AnchorBottom = 1,
            MouseFilter = Control.MouseFilterEnum.Stop,
            Visible = false,
        };
        AddChild(_root);
        var panel = new Panel { Position = new Vector2(40, 80), Size = new Vector2(720, 520) };
        _root.AddChild(panel);
        _cash = AddLabel(panel, new Vector2(16, 12), new Vector2(680, 24), 20);
        _save = AddLabel(panel, new Vector2(16, 40), new Vector2(680, 24), 16);
        _status = AddLabel(panel, new Vector2(16, 480), new Vector2(680, 24), 14);
        _catalog = new VBoxContainer { Position = new Vector2(16, 76), Size = new Vector2(420, 390) };
        _owned = new VBoxContainer { Position = new Vector2(450, 76), Size = new Vector2(250, 390) };
        panel.AddChild(_catalog);
        panel.AddChild(_owned);
        Layer = 20;
    }

    public void SetOpen(bool open)
    {
        Open = open;
        if (_root is not null)
        {
            _root.Visible = open;
        }
    }

    public void Apply(ProtocolMessage? store, int playerId, int? giveTarget)
    {
        var same = ReferenceEquals(_store, store) && _playerId == playerId && _giveTarget == giveTarget;
        _store = store;
        _playerId = playerId;
        _giveTarget = giveTarget;
        if (!Open || _cash is null || _save is null || _catalog is null || _owned is null)
        {
            return;
        }

        if (same)
        {
            return;
        }

        _cash.Text = $"Cyber credits {store?.CyberCredits ?? 0}";
        _save.Text = $"If you save: {store?.SaveCredits ?? 0} now, plus {store?.SaveBonus ?? 0} with this round";
        Rebuild();
    }

    public void Note(string text)
    {
        if (_status is not null)
        {
            _status.Text = text;
        }
    }

    private void Rebuild()
    {
        if (_catalog is null || _owned is null || _store is null)
        {
            return;
        }

        foreach (var child in _catalog.GetChildren())
        {
            child.QueueFree();
        }

        foreach (var child in _owned.GetChildren())
        {
            child.QueueFree();
        }

        var mine = _store.StorePlayers?.FirstOrDefault(player => player.PlayerId == _playerId);
        var owned = mine?.Items ?? [];
        foreach (var entry in _store.Catalog ?? [])
        {
            var row = new HBoxContainer();
            var label = new Label
            {
                Text = $"{entry.Name ?? entry.Id}  {entry.Price}",
                CustomMinimumSize = new Vector2(240, 24),
                TooltipText = EffectText(entry),
                MouseFilter = Control.MouseFilterEnum.Stop,
            };
            var buy = new Button { Text = "Buy", Disabled = owned.Contains(entry.Id) || _store.CanBuy != true };
            var itemId = entry.Id;
            buy.Pressed += () => PurchaseRequested?.Invoke(PurchaseActions.Buy, itemId, null);
            row.AddChild(label);
            row.AddChild(buy);
            _catalog.AddChild(row);
        }

        foreach (var itemId in owned)
        {
            var row = new HBoxContainer();
            var known = _store.Catalog?.FirstOrDefault(entry => entry.Id == itemId);
            var label = new Label
            {
                Text = known?.Name ?? itemId,
                CustomMinimumSize = new Vector2(120, 24),
                TooltipText = known is null ? itemId : EffectText(known),
                MouseFilter = Control.MouseFilterEnum.Stop,
            };
            var undo = new Button { Text = "Undo", Disabled = _store.CanBuy != true };
            var sell = new Button { Text = "Sell" };
            var give = new Button { Text = "Give", Disabled = _giveTarget is null || _store.CanBuy != true };
            var captured = itemId;
            undo.Pressed += () => PurchaseRequested?.Invoke(PurchaseActions.Undo, captured, null);
            sell.Pressed += () => PurchaseRequested?.Invoke(PurchaseActions.Sell, captured, null);
            give.Pressed += () => PurchaseRequested?.Invoke(PurchaseActions.Give, captured, _giveTarget);
            row.AddChild(label);
            row.AddChild(undo);
            row.AddChild(sell);
            row.AddChild(give);
            _owned.AddChild(row);
        }
    }

    internal static string EffectText(CatalogEntry entry)
    {
        var parts = new List<string>();
        if (entry.Health != 0)
        {
            parts.Add($"+{entry.Health} health");
        }

        if (entry.BasicAttackDamage != 0)
        {
            parts.Add($"+{entry.BasicAttackDamage} basic-attack damage");
        }

        if (entry.AbilityPower != 0)
        {
            parts.Add($"+{entry.AbilityPower} ability power");
        }

        if (entry.Speed != 0)
        {
            parts.Add($"+{entry.Speed:0.##} m/s speed");
        }

        if (entry.Range != 0)
        {
            parts.Add($"+{entry.Range:0.##} m range");
        }

        if (entry.DefenseBasic != 0)
        {
            parts.Add($"+{entry.DefenseBasic:0.##} defense against basic attacks");
        }

        if (entry.DefenseSkill != 0)
        {
            parts.Add($"+{entry.DefenseSkill:0.##} defense against skills");
        }

        if (entry.BasicCooldownReduction != 0)
        {
            parts.Add($"basic-attack cooldown {entry.BasicCooldownReduction:P0} shorter");
        }

        if (entry.SkillCooldownReduction != 0)
        {
            parts.Add($"skill cooldowns {entry.SkillCooldownReduction:P0} shorter");
        }

        if (entry.EnergyGain != 0)
        {
            parts.Add($"+{entry.EnergyGain} energy gain. Energy is not built yet.");
        }

        return parts.Count == 0 ? entry.Name ?? entry.Id : string.Join(", ", parts);
    }

    private static Label AddLabel(Control parent, Vector2 position, Vector2 size, int fontSize)
    {
        var label = new Label
        {
            Position = position,
            Size = size,
        };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        parent.AddChild(label);
        return label;
    }
}
