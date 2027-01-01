using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

/// <summary>
/// Draws the two bomb sites and the bomb state the server reports.
/// </summary>
public partial class BombView : Node3D
{
    private readonly List<MeshInstance3D> _sites = [];
    private MeshInstance3D? _bomb;
    private ShaderMaterial? _bombMaterial;
    private ProgressBar? _progress;
    private Label? _label;

    public int SiteCount => _sites.Count;

    public bool BombShown => _bomb?.Visible == true;

    public Vector3 BombPosition => _bomb?.Position ?? Vector3.Zero;

    public double ProgressShown => _progress is { Visible: true } bar ? bar.Value : 0;

    public string Status => _label?.Text ?? "";

    public bool ShowScreenChrome { get; set; } = true;

    public override void _Ready()
    {
        foreach (var site in BombRules.Sites)
        {
            var radius = (float)BombRules.SiteRadiusMeters;
            var disc = new MeshInstance3D
            {
                Name = $"site-{site.Id}",
                Mesh = new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = 0.03f },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.75f, 0.62f, 0.2f) },
                Position = ArenaCamera.WorldFromMap(site.X, site.Y, 0.015),
            };
            disc.AddChild(new Label3D
            {
                Text = site.Id,
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                Position = new Vector3(0, 0.9f, 0),
                FontSize = 96,
                PixelSize = 0.01f,
            });
            AddChild(disc);
            _sites.Add(disc);
        }

        _bombMaterial = WallSightDraw.ClipMaterial(new Color(0.9f, 0.2f, 0.9f), noDepthTest: false, transparent: false);
        _bomb = new MeshInstance3D
        {
            Name = "bomb",
            Mesh = new BoxMesh { Size = new Vector3(0.75f, 0.75f, 0.75f) },
            MaterialOverride = _bombMaterial,
            Visible = false,
        };
        AddChild(_bomb);

        var layer = new CanvasLayer();
        _label = new Label { Position = new Vector2(12, 160) };
        _progress = new ProgressBar
        {
            MinValue = 0,
            MaxValue = 1,
            ShowPercentage = false,
            Position = new Vector2(12, 205),
            Size = new Vector2(180, 12),
            Visible = false,
        };
        layer.AddChild(_label);
        layer.AddChild(_progress);
        AddChild(layer);
    }

    public void Apply(ProtocolMessage bomb, int playerId, string? viewerSide = null)
    {
        if (bomb.Type != MessageTypes.Bomb || _bomb is null || _bombMaterial is null || _progress is null || _label is null)
        {
            return;
        }

        _bomb.Visible = BombVisibility.SeesBomb(viewerSide, bomb);
        if (_bomb.Visible)
        {
            var height = bomb.BombState switch
            {
                BombStates.Carried => ArenaCamera.OverlayHeight + 1.95,
                BombStates.Thrown => 1.5,
                _ => 0.375,
            };
            _bomb.Position = ArenaCamera.WorldFromMap(bomb.X!.Value, bomb.Y!.Value, height);
            _bombMaterial.SetShaderParameter(
                "albedo_color",
                bomb.BombState == BombStates.Planted
                    ? new Color(1f, 0.15f, 0.1f)
                    : new Color(0.9f, 0.2f, 0.9f));
        }

        var duration = bomb.BombAction switch
        {
            BombActions.Plant => BombRules.PlantMilliseconds,
            BombActions.Defuse => BombRules.DefuseMilliseconds,
            _ => 0,
        };
        _progress.Visible = ShowScreenChrome && duration > 0;
        _progress.Value = duration > 0 ? Math.Clamp((double)(bomb.ProgressMs ?? 0) / duration, 0, 1) : 0;
        _label.Visible = ShowScreenChrome;
        _label.Text = StatusFor(bomb, playerId);
    }

    public void ApplyMotion(ProtocolMessage bomb, double? x, double? y)
    {
        if (_bomb is null || !_bomb.Visible || x is null || y is null)
        {
            return;
        }

        var height = bomb.BombState switch
        {
            BombStates.Carried => ArenaCamera.OverlayHeight + 1.95,
            BombStates.Thrown => 1.5,
            _ => 0.375,
        };
        _bomb.Position = ArenaCamera.WorldFromMap(x.Value, y.Value, height);
    }

    public void ApplySight(SightOrigin origin, ProtocolMessage bomb, string? viewerSide)
    {
        if (_bomb is null || _bombMaterial is null)
        {
            return;
        }

        _bomb.Visible = WallSight.SeesBomb(viewerSide, bomb, origin);
        var clip = bomb.BombState is BombStates.Floor or BombStates.Thrown;
        WallSightDraw.ApplySight(_bombMaterial, origin, clip);
    }

    public static string StatusFor(ProtocolMessage bomb, int playerId)
    {
        var line = bomb.BombState switch
        {
            BombStates.Floor => "Bomb on the floor",
            BombStates.Thrown => "Bomb thrown",
            BombStates.Carried when bomb.CarrierId == playerId => "You carry the bomb. Hold C on a site to plant, G to throw.",
            BombStates.Carried => "Bomb carried",
            BombStates.Planted => $"Bomb planted at {bomb.SiteId}: {Math.Ceiling((bomb.SecureMs ?? 0) / 1000.0)} s. Protect holds C to defuse.",
            _ => "",
        };

        return bomb.BombAction switch
        {
            BombActions.Plant => $"{line}\nPlanting at {bomb.SiteId}",
            BombActions.Defuse => $"{line}\nDefusing",
            _ => line,
        };
    }
}
