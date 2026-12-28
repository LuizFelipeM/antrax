using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

/// <summary>
/// Windowed play client for the shared isometric arena.
/// Headless harness modes stay on the existing check path.
/// </summary>
public partial class ArenaPlay : Node3D
{
    private readonly Dictionary<int, MeshInstance3D> _bodies = [];
    private Camera3D? _camera;
    private LineChannel? _channel;
    private int _playerId;
    private Vector3 _character = Vector3.Zero;
    private bool _running;
    private Label? _status;
    private CombatView? _combat;
    private ProtocolMessage? _state;
    private bool _attackQueued;
    private string? _pickQueued;
    private readonly Queue<string> _skillsQueued = new();
    private readonly BombInput _bombInput = new();
    private BombView? _bombView;
    private ProtocolMessage? _bomb;
    private bool _throwQueued;

    public override void _Ready()
    {
        BuildWorld();
        _ = RunAsync();
    }

    public override void _Process(double delta)
    {
        if (_camera is null)
        {
            return;
        }

        var mouse = GetViewport().GetMousePosition();
        var viewport = GetViewport().GetVisibleRect().Size;
        ArenaCamera.SemiFixedLookAt(_camera, _character, mouse, viewport);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed("basic_attack"))
        {
            _attackQueued = true;
        }

        if (@event.IsActionPressed(BombInput.ThrowAction))
        {
            _throwQueued = true;
        }

        foreach (var slot in Characters.SkillSlots)
        {
            if (@event.IsActionPressed($"skill_{slot}"))
            {
                _skillsQueued.Enqueue(slot);
            }
        }

        if (@event is InputEventKey { Pressed: true, Echo: false } key)
        {
            var index = (int)(key.PhysicalKeycode - Key.Key1);
            if (index >= 0 && index < Characters.All.Count)
            {
                _pickQueued = Characters.All[index].Id;
            }
        }
    }

    public override void _ExitTree()
    {
        _running = false;
        _channel?.Dispose();
    }

    private async Task RunAsync()
    {
        _running = true;
        var host = System.Environment.GetEnvironmentVariable("ANTRAX_HOST") ?? ProtocolDefaults.Host;
        var port = ReadPort();
        var name = System.Environment.GetEnvironmentVariable("ANTRAX_CLIENT_NAME");
        if (string.IsNullOrWhiteSpace(name))
        {
            name = $"player-{Guid.NewGuid():N}"[..16];
        }

        try
        {
            using var timeout = new CancellationTokenSource();
            _channel = await LineChannel.ConnectAsync(host, port, timeout.Token);
            await _channel.SendAsync(new ProtocolMessage { Type = MessageTypes.Join, Name = name }, timeout.Token);
            var joinAck = await _channel.ReceiveAsync(timeout.Token);
            if (joinAck.Type != MessageTypes.JoinAck || joinAck.PlayerId is null)
            {
                SetStatus($"Join failed: {joinAck.Error}");
                return;
            }

            _playerId = joinAck.PlayerId.Value;
            SetStatus($"Joined playerId={_playerId}. Ready with Enter. WASD move. Mouse aim.");
            while (_running && _channel is not null)
            {
                if (Input.IsKeyPressed(Key.Enter))
                {
                    await _channel.SendAsync(new ProtocolMessage { Type = MessageTypes.Ready }, timeout.Token);
                    await _channel.ReceiveAsync(timeout.Token);
                }

                var w = Input.IsPhysicalKeyPressed(Key.W);
                var a = Input.IsPhysicalKeyPressed(Key.A);
                var s = Input.IsPhysicalKeyPressed(Key.S);
                var d = Input.IsPhysicalKeyPressed(Key.D);
                await _channel.SendAsync(
                    new ProtocolMessage { Type = MessageTypes.Move, W = w, A = a, S = s, D = d },
                    timeout.Token);
                var moveReply = await _channel.ReceiveAsync(timeout.Token);
                ApplyArena(moveReply);

                var mouseWorld = ProjectMouseToGround(GetViewport().GetMousePosition());
                await _channel.SendAsync(
                    new ProtocolMessage { Type = MessageTypes.Aim, AimX = mouseWorld.X, AimY = mouseWorld.Z },
                    timeout.Token);
                var aimReply = await _channel.ReceiveAsync(timeout.Token);
                ApplyArena(aimReply);

                await _channel.SendAsync(new ProtocolMessage { Type = MessageTypes.Arena }, timeout.Token);
                var arena = await _channel.ReceiveAsync(timeout.Token);
                ApplyArena(arena);
                await SendCombatInputAsync(_channel, mouseWorld, timeout.Token);
                await SendBombInputAsync(_channel, timeout.Token);
                await Task.Delay(20);
            }
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message);
        }
    }

    private async Task SendCombatInputAsync(LineChannel channel, Vector3 aim, CancellationToken cancellationToken)
    {
        var self = _state?.Players?.FirstOrDefault(player => player.PlayerId == _playerId);
        if (_pickQueued is { } pick)
        {
            _pickQueued = null;
            if (_state?.Phase == MatchPhases.MatchStart && self is { Character: null })
            {
                await SendCombatAsync(channel, new ProtocolMessage { Type = MessageTypes.Character, Character = pick }, cancellationToken);
            }
        }

        var wantsAttack = _attackQueued || Input.IsActionPressed("basic_attack");
        _attackQueued = false;
        if (wantsAttack && _state?.Phase == MatchPhases.RoundLive && self is { Alive: true, Cooldown: <= 0 })
        {
            await SendCombatAsync(
                channel,
                new ProtocolMessage { Type = MessageTypes.Attack, AimX = aim.X, AimY = aim.Z },
                cancellationToken);
        }

        while (_skillsQueued.TryDequeue(out var slot))
        {
            await SendCombatAsync(channel, new ProtocolMessage { Type = MessageTypes.Skill, Slot = slot }, cancellationToken);
        }
    }

    private async Task SendBombInputAsync(LineChannel channel, CancellationToken cancellationToken)
    {
        var self = _state?.Players?.FirstOrDefault(player => player.PlayerId == _playerId);
        var messages = _bombInput.Next(
            Input.IsActionPressed(BombInput.UseAction),
            _throwQueued,
            _state?.Phase,
            self?.Side,
            _playerId,
            _bomb);
        _throwQueued = false;
        foreach (var message in messages)
        {
            await channel.SendAsync(message, cancellationToken);
            ApplyBomb(await channel.ReceiveAsync(cancellationToken));
        }

        await channel.SendAsync(new ProtocolMessage { Type = MessageTypes.Bomb }, cancellationToken);
        ApplyBomb(await channel.ReceiveAsync(cancellationToken));
    }

    private void ApplyBomb(ProtocolMessage message)
    {
        if (message.Type != MessageTypes.Bomb)
        {
            return;
        }

        _bomb = message;
        _bombView?.Apply(message, _playerId);
    }

    private async Task SendCombatAsync(LineChannel channel, ProtocolMessage message, CancellationToken cancellationToken)
    {
        await channel.SendAsync(message, cancellationToken);
        ApplyArena(await channel.ReceiveAsync(cancellationToken));
    }

    private void ApplyArena(ProtocolMessage message)
    {
        if (message.Type == MessageTypes.Error)
        {
            return;
        }

        if (message.Players is null)
        {
            return;
        }

        _state = message;
        _combat?.Apply(message, _playerId);
        SetStatus(CombatView.StatusFor(message, _playerId));

        var seen = new HashSet<int>();
        foreach (var player in message.Players)
        {
            seen.Add(player.PlayerId);
            if (player.OnMap != true || player.X is null || player.Y is null)
            {
                if (_bodies.Remove(player.PlayerId, out var hidden))
                {
                    hidden.QueueFree();
                }

                continue;
            }

            if (!_bodies.TryGetValue(player.PlayerId, out var mesh))
            {
                mesh = CreateBody(player.PlayerId == _playerId);
                AddChild(mesh);
                _bodies[player.PlayerId] = mesh;
            }

            var dead = CombatView.IsDead(message, player);
            mesh.Scale = dead ? new Vector3(1.4f, 0.08f, 1.4f) : Vector3.One;
            mesh.Position = ArenaCamera.WorldFromMap(player.X.Value, player.Y.Value, ArenaCamera.BodyHeight / 2 * mesh.Scale.Y);
            if (mesh.MaterialOverride is StandardMaterial3D material)
            {
                material.AlbedoColor = dead
                    ? new Color(0.45f, 0.45f, 0.45f)
                    : player.PlayerId == _playerId ? new Color(0.25f, 0.55f, 0.9f) : new Color(0.85f, 0.35f, 0.28f);
            }
            if (player.PlayerId == _playerId)
            {
                _character = ArenaCamera.WorldFromMap(player.X.Value, player.Y.Value);
            }
        }

        foreach (var playerId in _bodies.Keys.Where(id => !seen.Contains(id)).ToArray())
        {
            _bodies[playerId].QueueFree();
            _bodies.Remove(playerId);
        }
    }

    private void BuildWorld()
    {
        var light = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-50, 40, 0),
        };
        AddChild(light);

        AddChild(CreateBox(
            "floor",
            new Vector3((float)ArenaMap.WidthMeters, 0.1f, (float)ArenaMap.DepthMeters),
            new Vector3(0, -0.05f, 0),
            new Color(0.35f, 0.38f, 0.34f)));

        var wallColor = new Color(0.22f, 0.22f, 0.24f);
        var halfW = (float)ArenaMap.HalfWidthMeters;
        var halfD = (float)ArenaMap.HalfDepthMeters;
        AddChild(CreateBox("wall-west", new Vector3(0.4f, 1.2f, (float)ArenaMap.DepthMeters + 0.4f), new Vector3(-halfW, 0.6f, 0), wallColor));
        AddChild(CreateBox("wall-east", new Vector3(0.4f, 1.2f, (float)ArenaMap.DepthMeters + 0.4f), new Vector3(halfW, 0.6f, 0), wallColor));
        AddChild(CreateBox("wall-south", new Vector3((float)ArenaMap.WidthMeters + 0.4f, 1.2f, 0.4f), new Vector3(0, 0.6f, -halfD), wallColor));
        AddChild(CreateBox("wall-north", new Vector3((float)ArenaMap.WidthMeters + 0.4f, 1.2f, 0.4f), new Vector3(0, 0.6f, halfD), wallColor));

        var coverColor = new Color(0.45f, 0.32f, 0.22f);
        var cover = (float)ArenaMap.CoverSizeMeters;
        foreach (var (x, y) in ArenaMap.CoverCenters)
        {
            AddChild(CreateBox($"cover-{x}-{y}", new Vector3(cover, 1.2f, cover), new Vector3((float)x, 0.6f, (float)y), coverColor));
        }

        _camera = new Camera3D
        {
            Current = true,
            Size = 18,
        };
        AddChild(_camera);
        ArenaCamera.ApplyIsometricPose(_camera, Vector3.Zero);

        _status = new Label
        {
            Position = new Vector2(12, 12),
        };
        var layer = new CanvasLayer();
        layer.AddChild(_status);
        AddChild(layer);

        _combat = new CombatView();
        AddChild(_combat);

        _bombView = new BombView();
        AddChild(_bombView);
    }

    private static MeshInstance3D CreateBody(bool self)
    {
        var mesh = new MeshInstance3D
        {
            Mesh = new CapsuleMesh { Radius = ArenaCamera.BodyRadius, Height = ArenaCamera.BodyHeight },
        };
        var material = new StandardMaterial3D
        {
            AlbedoColor = self ? new Color(0.25f, 0.55f, 0.9f) : new Color(0.85f, 0.35f, 0.28f),
        };
        mesh.MaterialOverride = material;
        return mesh;
    }

    private static MeshInstance3D CreateBox(string name, Vector3 size, Vector3 position, Color color)
    {
        var mesh = new MeshInstance3D
        {
            Name = name,
            Mesh = new BoxMesh { Size = size },
            Position = position,
        };
        mesh.MaterialOverride = new StandardMaterial3D { AlbedoColor = color };
        return mesh;
    }

    private Vector3 ProjectMouseToGround(Vector2 mouse)
    {
        if (_camera is null)
        {
            return _character;
        }

        return ArenaCamera.GroundPoint(_camera, mouse, _character);
    }

    private void SetStatus(string text)
    {
        if (_status is not null)
        {
            _status.Text = text;
        }
    }

    private static int ReadPort()
    {
        var raw = System.Environment.GetEnvironmentVariable("ANTRAX_PORT");
        if (string.IsNullOrWhiteSpace(raw))
        {
            return ProtocolDefaults.Port;
        }

        if (!int.TryParse(raw, out var port) || port is < 1 or > 65535)
        {
            throw new InvalidOperationException($"Invalid ANTRAX_PORT: {raw}");
        }

        return port;
    }
}
