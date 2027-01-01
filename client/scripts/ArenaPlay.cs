using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

/// <summary>
/// Windowed play client. Opens on the join screen, waits in the lobby,
/// and runs the existing arena loop after a match starts.
/// Headless harness modes stay on the existing check path.
/// </summary>
public partial class ArenaPlay : Node3D
{
    private readonly Dictionary<int, CharacterView> _bodies = [];
    private Camera3D? _camera;
    private readonly List<MeshInstance3D> _walls = [];
    private ClientLobbySession? _session;
    private int _playerId;
    private Vector3 _character = Vector3.Zero;
    private bool _running;
    private Label? _status;
    private CombatView? _combat;
    private readonly MatchHudModel _hud = new();
    private MatchHudView? _hudView;
    private StoreView? _storeView;
    private ProtocolMessage? _storeMessage;
    private bool _storeToggleQueued;
    private ProtocolMessage? _phaseMessage;
    private ProtocolMessage? _timerMessage;
    private ProtocolMessage? _sidesMessage;
    private ProtocolMessage? _scoreMessage;
    private DateTime _nextHudRead = DateTime.MinValue;
    private string? _hudPhase;
    private ProtocolMessage? _state;
    private static readonly TimeSpan InterpolationDelay = TimeSpan.FromMilliseconds(20);
    private bool _attackQueued;
    private string? _pickQueued;
    private readonly Queue<(string Slot, bool? Held)> _skillsQueued = new();
    private readonly BombInput _bombInput = new();
    private BombView? _bombView;
    private ProtocolMessage? _bomb;
    private bool _throwQueued;
    private bool _readyArmed = true;
    private CanvasLayer? _overlay;
    private VBoxContainer? _joinPanel;
    private VBoxContainer? _lobbyPanel;
    private LineEdit? _nameField;
    private LineEdit? _hostField;
    private LineEdit? _portField;
    private LineEdit? _joinCodeField;
    private Button? _joinButton;
    private Label? _joinError;
    private Label? _lastMatch;
    private Label? _lobbyTitle;
    private Label? _lobbyStatus;
    private VBoxContainer? _lobbyRows;
    private Button? _readyButton;
    private Button? _leaveButton;
    private ClientScreen? _shownScreen;
    private string? _shownFailure;

    public override void _Ready()
    {
        DisplayServer.WindowSetMinSize(new Vector2I(640, 360));
        BuildWorld();
        BuildOverlay();
        PlaytestNumbers.Reload();
        _session = ClientLobbySession.FromLaunchSettings();
        ShowJoinScreen();
        _ = RunAsync();
    }

    public override void _Process(double delta)
    {
        if (_session?.Screen != ClientScreen.Arena || _camera is null)
        {
            return;
        }

        DrawMotion();
        var mouse = GetViewport().GetMousePosition();
        var viewport = GetViewport().GetVisibleRect().Size;
        var focus = _hud.Watching || _hud.SpectateLabel is not null ? _hud.CameraFocus : _character;
        ArenaCamera.SemiFixedLookAt(_camera, focus, mouse, viewport);
        ApplyWallSight();
        RefreshHudView();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_session?.Screen != ClientScreen.Arena)
        {
            if (_session?.Screen == ClientScreen.Lobby
                && _readyArmed
                && @event.IsActionPressed("lobby_ready")
                && !@event.IsEcho())
            {
                _ = ToggleReadyAsync();
            }

            return;
        }

        if (_hud.Watching && @event.IsActionPressed(MatchHudModel.SpectateAction))
        {
            if (_state is not null)
            {
                _hud.SpectateNext(_state, _playerId);
            }

            return;
        }

        if (@event.IsActionPressed("basic_attack"))
        {
            _attackQueued = true;
        }

        if (@event.IsActionPressed(BombInput.ThrowAction))
        {
            _throwQueued = true;
            _hud.NoteLocalPress("bomb_throw", _state, _bomb, _playerId);
        }

        if (@event.IsActionPressed(BombInput.UseAction))
        {
            _hud.NoteLocalPress("bomb_use", _state, _bomb, _playerId);
        }

        foreach (var slot in Characters.SkillSlots)
        {
            if (@event.IsActionPressed($"skill_{slot}"))
            {
                _skillsQueued.Enqueue((slot, slot == "f" ? true : null));
                _hud.NoteLocalPress("skill", _state, _bomb, _playerId);
                var caster = _state?.Players?.FirstOrDefault(player => player.PlayerId == _playerId);
                _combat?.NoteLocalPress(caster?.Character, slot, DateTime.UtcNow);
                if (_state is not null)
                {
                    _combat?.Apply(_state, _playerId);
                }
            }
            else if (slot == "f" && @event.IsActionReleased("skill_f"))
            {
                _skillsQueued.Enqueue(("f", false));
                _combat?.NoteLocalRelease("f", DateTime.UtcNow);
            }
        }

        if (@event is InputEventKey { Pressed: true, Echo: false } key)
        {
            if (key.PhysicalKeycode == Key.B)
            {
                _storeToggleQueued = true;
            }

            var index = (int)(key.PhysicalKeycode - Key.Key1);
            if (index >= 0 && index < Characters.All.Count)
            {
                var self = _state?.Players?.FirstOrDefault(player => player.PlayerId == _playerId);
                if (self?.Character is not null)
                {
                    _hud.NoteLocalPress("pick", _state, _bomb, _playerId);
                }
                else
                {
                    _pickQueued = Characters.All[index].Id;
                }
            }
        }
    }

    public override void _ExitTree()
    {
        _running = false;
        _session?.Dispose();
    }

    private async Task RunAsync()
    {
        _running = true;
        var nextLobbyRefresh = DateTime.UtcNow;
        while (_running && _session is not null)
        {
            try
            {
                if (_session.Screen == ClientScreen.Lobby)
                {
                    if (!Input.IsActionPressed("lobby_ready"))
                    {
                        _readyArmed = true;
                    }

                    if (DateTime.UtcNow >= nextLobbyRefresh)
                    {
                        await _session.RefreshLobbyAsync();
                        nextLobbyRefresh = DateTime.UtcNow.AddMilliseconds(ClientLobbySession.LobbyRefreshMilliseconds);
                        SyncOverlay();
                    }
                }
                else if (_session.Screen == ClientScreen.Arena)
                {
                    _playerId = _session.PlayerId;
                    await RunArenaTickAsync();
                    SyncOverlay();
                }
                else
                {
                    SyncOverlay();
                }
            }
            catch (Exception)
            {
                _session.FailLost();
                ClearArenaBodies();
                ShowJoinScreen();
            }

            await Task.Delay(20);
        }
    }

    private async Task RunArenaTickAsync()
    {
        if (_session?.IsConnected != true)
        {
            _session?.FailLost();
            return;
        }

        var w = Input.IsPhysicalKeyPressed(Key.W);
        var a = Input.IsPhysicalKeyPressed(Key.A);
        var s = Input.IsPhysicalKeyPressed(Key.S);
        var d = Input.IsPhysicalKeyPressed(Key.D);
        await _session.SendIntentAsync(
            new ProtocolMessage { Type = MessageTypes.Move, W = w, A = a, S = s, D = d });

        var mouseWorld = ProjectMouseToGround(GetViewport().GetMousePosition());
        await _session.SendIntentAsync(
            new ProtocolMessage { Type = MessageTypes.Aim, AimX = mouseWorld.X, AimY = mouseWorld.Z });

        DrainIntentErrors();
        if (_session.Snapshots.LatestArena is { } arena)
        {
            ApplyArena(arena);
            _session.NoteArena(arena);
            DrawMotion();
        }

        if (_session.Screen != ClientScreen.Arena)
        {
            ClearArenaBodies();
            ClearQueuedInput();
            await _session.RefreshLobbyAsync();
            return;
        }

        if (_session.Snapshots.LatestBomb is { } bomb)
        {
            ApplyBomb(bomb);
            DrawMotion();
        }

        await SendCombatInputAsync(mouseWorld);
        await SendBombInputAsync();
        await RefreshStoreAsync();
        await RefreshHudAsync(_state?.Phase);
    }

    private async Task SendCombatInputAsync(Vector3 aim)
    {
        if (_session is null)
        {
            return;
        }

        var self = _state?.Players?.FirstOrDefault(player => player.PlayerId == _playerId);
        if (_pickQueued is { } pick)
        {
            _pickQueued = null;
            if (_state?.Phase == MatchPhases.MatchStart && self is { Character: null })
            {
                await _session.SendIntentAsync(new ProtocolMessage { Type = MessageTypes.Character, Character = pick });
            }
        }

        var wantsAttack = _attackQueued || Input.IsActionPressed("basic_attack");
        _attackQueued = false;
        if (wantsAttack && _state?.Phase == MatchPhases.RoundLive && self is { Alive: true, Cooldown: <= 0 })
        {
            await _session.SendIntentAsync(
                new ProtocolMessage { Type = MessageTypes.Attack, AimX = aim.X, AimY = aim.Z });
        }

        while (_skillsQueued.TryDequeue(out var skill))
        {
            await _session.SendIntentAsync(new ProtocolMessage
            {
                Type = MessageTypes.Skill,
                Slot = skill.Slot,
                AimX = aim.X,
                AimY = aim.Z,
                Held = skill.Held,
            });
        }
    }

    private async Task SendBombInputAsync()
    {
        if (_session is null)
        {
            return;
        }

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
            await _session.SendIntentAsync(message);
        }

        DrainIntentErrors();
        if (_session.Snapshots.LatestBomb is { } bomb)
        {
            ApplyBomb(bomb);
        }
    }

    private void ApplyBomb(ProtocolMessage message)
    {
        if (message.Type != MessageTypes.Bomb)
        {
            return;
        }

        _bomb = message;
        _bombView?.Apply(message, _playerId, ViewerSide());
        if (_state is not null)
        {
            _hud.Apply(_state, _bomb, _phaseMessage, _timerMessage, _sidesMessage, _scoreMessage, _playerId, DateTime.UtcNow);
            RefreshHudView();
        }
    }

    private string? ViewerSide()
    {
        var fromArena = _state?.Players?.FirstOrDefault(player => player.PlayerId == _playerId)?.Side;
        if (fromArena is not null)
        {
            return fromArena;
        }

        return _sidesMessage?.Players?.FirstOrDefault(player => player.PlayerId == _playerId)?.Side;
    }

    private static bool IsSkillRefusal(string? error)
    {
        return error is "skill on cooldown"
            or "skill already casting"
            or "unknown skill slot"
            or "cannot fight in this phase"
            or "cannot fight while dead"
            or "cannot fight while stunned"
            or "cannot play until the next round"
            or "dragon slayer charge too short"
            or "skill aim requires aimX and aimY";
    }

    private void DrainIntentErrors()
    {
        if (_session is null)
        {
            return;
        }

        while (_session.TryDequeueError(out var refusal))
        {
            _hud.NoteServerError(MessageTypes.BombPlant, refusal.Error, bombRelease: false);
            if (IsSkillRefusal(refusal.Error))
            {
                _combat?.NoteLocalRefusal();
            }
        }
    }

    private void DrawMotion()
    {
        if (_session is null || _state is null)
        {
            return;
        }

        var motion = _session.Snapshots.Sample(DateTime.UtcNow, InterpolationDelay, _playerId);
        foreach (var player in _state.Players ?? [])
        {
            if (!_bodies.TryGetValue(player.PlayerId, out var mesh) || !motion.Players.TryGetValue(player.PlayerId, out var point))
            {
                continue;
            }

            var aimX = player.AimX ?? point.X;
            var aimY = player.AimY ?? point.Y;
            mesh.Place(
                point.X,
                point.Y,
                aimX,
                aimY,
                MatchHudModel.BodyColor(_state, player, _playerId),
                CombatView.IsDead(_state, player),
                player.AttackCount ?? 0,
                player.SkillRmb ?? 0,
                player.Charges ?? 0);
            if (player.PlayerId == _playerId)
            {
                _character = ArenaCamera.WorldFromMap(point.X, point.Y);
            }
        }

        _combat?.ApplyMotion(motion, _state, _playerId);
        if (_bomb is not null)
        {
            _bombView?.ApplyMotion(_bomb, motion.BombX, motion.BombY);
        }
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
        if (_bomb is not null)
        {
            _bombView?.Apply(_bomb, _playerId, ViewerSide());
        }
        if (_status is not null)
        {
            _status.Visible = false;
        }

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
                mesh = new CharacterView();
                AddChild(mesh);
                _bodies[player.PlayerId] = mesh;
            }

            mesh.ShowCharacter(player.Character);
            var dead = CombatView.IsDead(message, player);
            mesh.Place(
                player.X.Value,
                player.Y.Value,
                player.AimX ?? player.X.Value,
                player.AimY ?? player.Y.Value,
                MatchHudModel.BodyColor(message, player, _playerId),
                dead,
                player.AttackCount ?? 0,
                player.SkillRmb ?? 0,
                player.Charges ?? 0);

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

        _hud.Apply(message, _bomb, _phaseMessage, _timerMessage, _sidesMessage, _scoreMessage, _playerId, DateTime.UtcNow);
        RefreshHudView();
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
        var wallT = (float)ArenaMap.WallThicknessMeters;
        var wallH = (float)ArenaMap.WallHeightMeters;
        var wallY = wallH / 2;
        AddChild(CreateWall("wall-west", new Vector3(wallT, wallH, (float)ArenaMap.DepthMeters + wallT), new Vector3(-halfW, wallY, 0), wallColor));
        AddChild(CreateWall("wall-east", new Vector3(wallT, wallH, (float)ArenaMap.DepthMeters + wallT), new Vector3(halfW, wallY, 0), wallColor));
        AddChild(CreateWall("wall-south", new Vector3((float)ArenaMap.WidthMeters + wallT, wallH, wallT), new Vector3(0, wallY, -halfD), wallColor));
        AddChild(CreateWall("wall-north", new Vector3((float)ArenaMap.WidthMeters + wallT, wallH, wallT), new Vector3(0, wallY, halfD), wallColor));

        foreach (var wall in ArenaMap.ShellWalls)
        {
            AddChild(CreateWall(
                $"shell-{wall.MinX}-{wall.MinY}",
                new Vector3((float)wall.Width, wallH, (float)wall.Depth),
                new Vector3((float)wall.CenterX, wallY, (float)wall.CenterY),
                wallColor));
        }

        var coverH = (float)ArenaMap.CoverHeightMeters;
        foreach (var wall in ArenaMap.InteriorWalls)
        {
            AddChild(CreateWall(
                $"wall-{wall.MinX}-{wall.MinY}",
                new Vector3((float)wall.Width, coverH, (float)wall.Depth),
                new Vector3((float)wall.CenterX, coverH / 2, (float)wall.CenterY),
                wallColor));
        }

        _camera = new Camera3D
        {
            Current = true,
            Size = (float)ArenaMap.CameraViewHeightMeters,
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

        _combat = new CombatView { ShowScreenChrome = false };
        _combat.BindHud(_hud);
        AddChild(_combat);

        _bombView = new BombView { ShowScreenChrome = false };
        AddChild(_bombView);

        _hudView = new MatchHudView();
        _storeView = new StoreView();
        _storeView.PurchaseRequested += (action, item, target) => _ = SendPurchaseAsync(action, item, target);
        AddChild(_hudView);
        AddChild(_storeView);
    }

    private void BuildOverlay()
    {
        _overlay = new CanvasLayer();
        AddChild(_overlay);

        var root = new ColorRect
        {
            Color = new Color(0.08f, 0.09f, 0.1f, 0.94f),
            AnchorRight = 1,
            AnchorBottom = 1,
        };
        _overlay.AddChild(root);

        var center = new CenterContainer
        {
            AnchorRight = 1,
            AnchorBottom = 1,
        };
        root.AddChild(center);

        var stack = new VBoxContainer
        {
            Alignment = BoxContainer.AlignmentMode.Center,
        };
        center.AddChild(stack);

        _lastMatch = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(0, 28),
        };
        stack.AddChild(_lastMatch);

        _joinPanel = BuildJoinPanel();
        stack.AddChild(_joinPanel);
        _lobbyPanel = BuildLobbyPanel();
        stack.AddChild(_lobbyPanel);
    }

    private VBoxContainer BuildJoinPanel()
    {
        var panel = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(480, 0),
        };
        panel.AddChild(new Label { Text = "Join" });
        panel.AddChild(new Label
        {
            Text = BuildInfo.JoinScreenLabel,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        _nameField = AddField(panel, "Display name", secret: false);
        _hostField = AddField(panel, "Server address", secret: false);
        _portField = AddField(panel, "Port", secret: false);
        _joinCodeField = AddField(panel, "Join code", secret: true);
        _joinButton = new Button { Text = "Join" };
        _joinButton.Pressed += () => _ = SubmitJoinAsync();
        panel.AddChild(_joinButton);
        _joinError = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        panel.AddChild(_joinError);
        return panel;
    }

    private LineEdit AddField(VBoxContainer panel, string label, bool secret)
    {
        panel.AddChild(new Label { Text = label });
        var field = new LineEdit
        {
            Secret = secret,
        };
        field.TextSubmitted += _text => { _ = SubmitJoinAsync(); };
        panel.AddChild(field);
        return field;
    }

    private VBoxContainer BuildLobbyPanel()
    {
        var panel = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(480, 0),
        };
        _lobbyTitle = new Label { Text = "Lobby" };
        panel.AddChild(_lobbyTitle);
        _lobbyRows = new VBoxContainer();
        panel.AddChild(_lobbyRows);
        _lobbyStatus = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        panel.AddChild(_lobbyStatus);
        _readyButton = new Button
        {
            Text = "Ready",
            FocusMode = Control.FocusModeEnum.None,
        };
        _readyButton.Pressed += () => _ = ToggleReadyAsync();
        panel.AddChild(_readyButton);
        _leaveButton = new Button { Text = "Leave" };
        _leaveButton.Pressed += LeaveLobby;
        panel.AddChild(_leaveButton);
        panel.Visible = false;
        return panel;
    }

    private async Task SubmitJoinAsync()
    {
        if (_session is null || _session.Screen is ClientScreen.Connecting or ClientScreen.Lobby or ClientScreen.Arena)
        {
            return;
        }

        ReadJoinFields();
        _readyArmed = false;
        SyncOverlay();
        await _session.JoinAsync();
        if (_session.Screen == ClientScreen.Arena)
        {
            _playerId = _session.PlayerId;
            ClearQueuedInput();
        }

        SyncOverlay();
        FocusJoinField();
    }

    private async Task ToggleReadyAsync()
    {
        if (_session is null || _session.Screen != ClientScreen.Lobby || !_readyArmed)
        {
            return;
        }

        _readyArmed = false;
        await _session.ToggleReadyAsync();
        if (_session.Screen == ClientScreen.Arena)
        {
            _playerId = _session.PlayerId;
            ClearQueuedInput();
        }

        SyncOverlay();
        GetViewport().GuiReleaseFocus();
    }

    private void LeaveLobby()
    {
        _session?.Leave();
        ClearArenaBodies();
        ClearQueuedInput();
        _hud.ClearMatch();
        _hud.ClearLastMatch();
        ShowJoinScreen();
    }

    private void ReadJoinFields()
    {
        if (_session is null)
        {
            return;
        }

        _session.Name = _nameField?.Text ?? "";
        _session.Host = _hostField?.Text ?? "";
        _session.PortText = _portField?.Text ?? "";
        _session.JoinCode = _joinCodeField?.Text ?? "";
    }

    private void ShowJoinScreen()
    {
        SyncOverlay();
        FocusJoinField();
    }

    private void SyncOverlay()
    {
        if (_session is null || _overlay is null)
        {
            return;
        }

        var onJoin = _session.Screen is ClientScreen.Join or ClientScreen.Connecting;
        var onLobby = _session.Screen == ClientScreen.Lobby;
        _overlay.Visible = onJoin || onLobby;
        _hudView?.SetShown(_session.Screen == ClientScreen.Arena);
        if (_joinPanel is not null)
        {
            _joinPanel.Visible = onJoin;
        }

        if (_lobbyPanel is not null)
        {
            _lobbyPanel.Visible = onLobby;
        }

        if (_status is not null)
        {
            _status.Visible = false;
        }

        var rewriteJoin = onJoin && (_shownScreen != _session.Screen || _shownFailure != _session.FailureMessage);
        _shownScreen = _session.Screen;
        _shownFailure = _session.FailureMessage;
        if (rewriteJoin)
        {
            WriteJoinFields();
        }
        else if (onJoin)
        {
            LockJoinFields(_session.FieldsLocked);
        }

        if (onLobby)
        {
            WriteLobby();
        }

        if (_lastMatch is not null)
        {
            _lastMatch.Text = onLobby ? _hud.LastMatchLine ?? "" : "";
            _lastMatch.Visible = onLobby && _hud.LastMatchLine is not null;
        }
    }

    private void WriteJoinFields()
    {
        if (_session is null)
        {
            return;
        }

        SetField(_nameField, _session.Name, !_session.FieldsLocked);
        SetField(_hostField, _session.Host, !_session.FieldsLocked);
        SetField(_portField, _session.PortText, !_session.FieldsLocked);
        SetField(_joinCodeField, _session.JoinCode, !_session.FieldsLocked);
        LockJoinFields(_session.FieldsLocked);
        if (_joinError is not null)
        {
            _joinError.Text = _session.FailureMessage ?? "";
        }
    }

    private void LockJoinFields(bool locked)
    {
        if (_session is null)
        {
            return;
        }

        if (_nameField is not null)
        {
            _nameField.Editable = !locked;
        }

        if (_hostField is not null)
        {
            _hostField.Editable = !locked;
        }

        if (_portField is not null)
        {
            _portField.Editable = !locked;
        }

        if (_joinCodeField is not null)
        {
            _joinCodeField.Editable = !locked;
        }

        if (_joinButton is not null)
        {
            _joinButton.Text = _session.JoinButtonText;
            _joinButton.Disabled = locked;
        }
    }

    private void WriteLobby()
    {
        if (_session?.Lobby is not { } lobby || _lobbyRows is null)
        {
            return;
        }

        if (_lobbyTitle is not null)
        {
            _lobbyTitle.Text = lobby.Title;
        }

        if (_lobbyStatus is not null)
        {
            _lobbyStatus.Text = lobby.Status;
        }

        foreach (var child in _lobbyRows.GetChildren())
        {
            child.QueueFree();
        }

        foreach (var row in lobby.Rows)
        {
            _lobbyRows.AddChild(new Label { Text = row.Text });
        }

        if (_readyButton is not null)
        {
            _readyButton.Text = lobby.ReadyButtonText;
            _readyButton.Disabled = _session.ReadyPending;
        }
    }

    private void FocusJoinField()
    {
        if (_session?.FocusField is not { } field)
        {
            return;
        }

        var edit = field switch
        {
            JoinField.Name => _nameField,
            JoinField.Host => _hostField,
            JoinField.Port => _portField,
            JoinField.JoinCode => _joinCodeField,
            _ => null,
        };
        edit?.GrabFocus();
        edit?.SelectAll();
    }

    private void ClearArenaBodies()
    {
        foreach (var body in _bodies.Values)
        {
            body.QueueFree();
        }

        _bodies.Clear();
        _combat?.NoteLocalRefusal();
        _state = null;
        _bomb = null;
        _character = Vector3.Zero;
        _hud.ClearMatch();
        _phaseMessage = null;
        _timerMessage = null;
        _sidesMessage = null;
        _scoreMessage = null;
        _hudPhase = null;
    }

    private void ClearQueuedInput()
    {
        _attackQueued = false;
        _pickQueued = null;
        _skillsQueued.Clear();
        _throwQueued = false;
    }

    private static void SetField(LineEdit? field, string value, bool editable)
    {
        if (field is null)
        {
            return;
        }

        if (field.Text != value)
        {
            field.Text = value;
        }

        field.Editable = editable;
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

    private MeshInstance3D CreateWall(string name, Vector3 size, Vector3 position, Color color)
    {
        var mesh = CreateBox(name, size, position, color);
        mesh.MaterialOverride = WallSightDraw.FadeMaterial(color);
        _walls.Add(mesh);
        return mesh;
    }

    private void ApplyWallSight()
    {
        if (_state is null || _camera is null)
        {
            return;
        }

        var origin = WallSight.Origin(_state, _playerId, _hud.Watching, _hud.WatchedPlayerId);
        foreach (var body in _bodies)
        {
            var clip = !origin.Full && origin.SourcePlayerId != body.Key;
            body.Value.ApplySight(origin, clip);
        }

        _combat?.ApplySight(origin, _state);
        if (_bomb is not null)
        {
            _bombView?.ApplySight(origin, _bomb, ViewerSide());
        }

        var local = _state.Players?.FirstOrDefault(player => player.PlayerId == _playerId);
        var localFeet = local is { OnMap: true, X: { } x, Y: { } y }
            ? ArenaCamera.WorldFromMap(x, y)
            : _character;
        var fadeLocal = local is { OnMap: true };
        foreach (var wall in _walls)
        {
            if (wall.MaterialOverride is not ShaderMaterial material || wall.Mesh is not BoxMesh box)
            {
                continue;
            }

            var between = fadeLocal
                && WallSightDraw.WallSitsBetweenCameraAndLocal(
                    _camera.GlobalPosition,
                    localFeet,
                    wall.GlobalPosition,
                    box.Size);
            WallSightDraw.ApplyFade(material, between);
        }
    }

    private Vector3 ProjectMouseToGround(Vector2 mouse)
    {
        if (_camera is null)
        {
            return _character;
        }

        return ArenaCamera.GroundPoint(_camera, mouse, _character);
    }

    private async Task RefreshHudAsync(string? arenaPhase)
    {
        if (_session is null || _state is null)
        {
            return;
        }

        var due = DateTime.UtcNow >= _nextHudRead || (arenaPhase is not null && arenaPhase != _hudPhase);
        if (due)
        {
            _phaseMessage = await QueryHudAsync(MessageTypes.Phase);
            _timerMessage = await QueryHudAsync(MessageTypes.Timer);
            var firstSides = await QueryHudAsync(MessageTypes.Sides);
            var score = await QueryHudAsync(MessageTypes.Score);
            var secondSides = await QueryHudAsync(MessageTypes.Sides);
            if (firstSides is not null && score is not null && secondSides is not null
                && _hud.ReadSidesScore(firstSides, score, secondSides, _playerId))
            {
                _scoreMessage = score;
                _sidesMessage = secondSides;
            }

            _nextHudRead = DateTime.UtcNow.AddMilliseconds(MatchHudModel.HudRefreshMilliseconds);
            _hudPhase = arenaPhase;
            if (_phaseMessage?.Phase == MatchPhases.MatchStart)
            {
                _hud.ClearLastMatch();
            }
        }

        _hud.Apply(
            _state,
            _bomb,
            _phaseMessage,
            _timerMessage,
            _sidesMessage,
            _scoreMessage,
            _playerId,
            DateTime.UtcNow);
        RefreshHudView();
    }

    private async Task<ProtocolMessage?> QueryHudAsync(string type)
    {
        if (_session is null)
        {
            return null;
        }

        var reply = await _session.RequestAsync(new ProtocolMessage { Type = type });
        return reply.Type == MessageTypes.Error ? null : reply;
    }

    private void RefreshHudView()
    {
        if (_hudView is null || _session?.Screen != ClientScreen.Arena || _state is null)
        {
            return;
        }

        _hud.Apply(
            _state,
            _bomb,
            _phaseMessage,
            _timerMessage,
            _sidesMessage,
            _scoreMessage,
            _playerId,
            DateTime.UtcNow);
        _hudView.Apply(_hud, GetViewport().GetVisibleRect().Size);
        _hudView.ApplyItems(_storeMessage, _playerId, _state.Phase);
        var giveTarget = _storeMessage?.StorePlayers?
            .FirstOrDefault(player => player.PlayerId != _playerId && player.CyberCredits is not null)
            ?.PlayerId;
        _storeView?.Apply(_storeMessage, _playerId, giveTarget);
    }

    private async Task RefreshStoreAsync()
    {
        if (_session is null)
        {
            return;
        }

        var phase = _state?.Phase ?? _phaseMessage?.Phase;
        if (_storeToggleQueued)
        {
            _storeToggleQueued = false;
            if (MatchPhases.AllowsBuying(phase ?? ""))
            {
                _storeView?.SetOpen(_storeView.Open != true);
            }
            else
            {
                _storeView?.SetOpen(false);
            }
        }

        if (!MatchPhases.AllowsBuying(phase ?? "") && _storeView?.Open == true)
        {
            _storeView.SetOpen(false);
        }

        if (_storeView?.Open == true || phase == MatchPhases.RoundLive)
        {
            var reply = await _session.RequestAsync(new ProtocolMessage { Type = MessageTypes.Items });
            if (reply.Type != MessageTypes.Error)
            {
                _storeMessage = reply;
            }
        }
    }

    private async Task SendPurchaseAsync(string action, string item, int? targetId)
    {
        if (_session is null)
        {
            return;
        }

        var reply = await _session.RequestAsync(new ProtocolMessage
        {
            Type = MessageTypes.Purchases,
            Purchase = action,
            Item = item,
            TargetId = targetId,
        });
        if (reply.Type == MessageTypes.Error)
        {
            _storeView?.Note(reply.Error ?? "purchase refused");
            return;
        }

        _storeMessage = reply;
        _storeView?.Note("");
    }

    private void SetStatus(string text)
    {
        if (_status is not null)
        {
            _status.Text = text;
        }
    }
}
