using System.Globalization;
using Antrax.Protocol;
using Antrax.Rpc;

namespace Antrax.Client;

internal enum ClientScreen
{
    Join,
    Connecting,
    Lobby,
    Arena,
}

internal enum JoinField
{
    Name,
    Host,
    Port,
    JoinCode,
}

internal sealed class LobbyRow
{
    public required int PlayerId { get; init; }

    public required string Name { get; init; }

    public required bool Ready { get; init; }

    public required bool Self { get; init; }

    public string Text =>
        $"{Name} {(Ready ? "Ready" : "Not ready")}{(Self ? " (you)" : "")}";
}

internal sealed class LobbyView
{
    public required string Title { get; init; }

    public required string Status { get; init; }

    public required IReadOnlyList<LobbyRow> Rows { get; init; }

    public required bool LocalReady { get; init; }

    public string ReadyButtonText => LocalReady ? "Unready" : "Ready";
}

/// <summary>
/// Join-screen, lobby, ready, and retry logic shared by the windowed client
/// and the headless client-lobby check.
/// </summary>
internal sealed class ClientLobbySession : IDisposable
{
    public const int RequestTimeoutSeconds = 5;
    public const int NameMinLength = 1;
    public const int NameMaxLength = 16;
    public const int LobbyRefreshMilliseconds = 250;

    private readonly SemaphoreSlim _io = new(1, 1);
    private UdpGameClient? _client;
    private bool _disposed;
    private bool _readyPending;
    private List<SessionPlayer> _players = [];

    public ClientScreen Screen { get; private set; } = ClientScreen.Join;

    public string Name { get; set; } = "";

    public string Host { get; set; } = ProtocolDefaults.Host;

    public string PortText { get; set; } = ProtocolDefaults.Port.ToString(CultureInfo.InvariantCulture);

    public string JoinCode { get; set; } = "";

    public string Fingerprint { get; set; } = "";

    public string? FailureMessage { get; private set; }

    public JoinField? FocusField { get; private set; }

    public string? InvalidLaunchPort { get; private set; }

    public int PlayerId { get; private set; }

    public string? ReconnectToken { get; private set; }

    public LobbyView? Lobby { get; private set; }

    public bool ReadyPending => _readyPending;

    public bool FieldsLocked => Screen == ClientScreen.Connecting;

    public string JoinButtonText => Screen == ClientScreen.Connecting ? "Connecting..." : "Join";

    public IGameClient? Client => _client;

    public bool IsConnected => _client?.IsConnected == true;

    public static ClientLobbySession FromLaunchSettings()
    {
        var session = new ClientLobbySession();
        var name = Environment.GetEnvironmentVariable("ANTRAX_CLIENT_NAME");
        session.Name = string.IsNullOrWhiteSpace(name) ? RandomName() : name;
        session.Host = Environment.GetEnvironmentVariable("ANTRAX_HOST") ?? ProtocolDefaults.Host;
        var port = Environment.GetEnvironmentVariable("ANTRAX_PORT");
        if (string.IsNullOrWhiteSpace(port))
        {
            session.PortText = ProtocolDefaults.Port.ToString(CultureInfo.InvariantCulture);
        }
        else if (TryParsePort(port, out _))
        {
            session.PortText = port.Trim();
        }
        else
        {
            session.PortText = port;
            session.InvalidLaunchPort = port;
            session.FailureMessage = $"Enter a valid port from 1 to 65535. Launch value: {port}";
            session.FocusField = JoinField.Port;
        }

        var joinCode = Environment.GetEnvironmentVariable("ANTRAX_JOIN_CODE");
        session.JoinCode = string.IsNullOrWhiteSpace(joinCode) ? "" : joinCode.Trim();
        var fingerprint = Environment.GetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable);
        session.Fingerprint = string.IsNullOrWhiteSpace(fingerprint) ? "" : fingerprint.Trim();
        return session;
    }

    public bool TryValidate(out string reason)
    {
        var name = Name.Trim();
        if (name.Length is < NameMinLength or > NameMaxLength)
        {
            reason = "Display name must be 1 to 16 characters";
            FocusField = JoinField.Name;
            return false;
        }

        if (string.IsNullOrWhiteSpace(Host))
        {
            reason = "Server address must be an IP address or a host name";
            FocusField = JoinField.Host;
            return false;
        }

        if (!TryParsePort(PortText, out _))
        {
            reason = InvalidLaunchPort is null
                ? "Port must be a whole number from 1 to 65535"
                : $"Enter a valid port from 1 to 65535. Launch value: {InvalidLaunchPort}";
            FocusField = JoinField.Port;
            return false;
        }

        if (!string.IsNullOrWhiteSpace(Fingerprint) && !RpcFingerprintPin.TryNormalize(Fingerprint, out _))
        {
            reason = "Server fingerprint must be 64 hexadecimal characters";
            return false;
        }

        reason = "";
        return true;
    }

    public async Task JoinAsync()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        FailureMessage = null;
        FocusField = null;
        if (!TryValidate(out var reason))
        {
            FailureMessage = reason;
            Screen = ClientScreen.Join;
            return;
        }

        var host = Host.Trim();
        if (!TryParsePort(PortText, out var port))
        {
            Screen = ClientScreen.Join;
            FailureMessage = "Port must be a whole number from 1 to 65535";
            FocusField = JoinField.Port;
            return;
        }
        var name = Name.Trim();
        var joinCode = JoinCode.Trim();
        string? fingerprint;
        try
        {
            fingerprint = RpcFingerprintPin.ResolveExpected(host, port, Fingerprint);
        }
        catch (Exception ex) when (IsFingerprintStoreFailure(ex))
        {
            FailStore();
            return;
        }

        Name = name;
        Host = host;
        PortText = port.ToString(CultureInfo.InvariantCulture);
        JoinCode = joinCode;
        InvalidLaunchPort = null;
        Screen = ClientScreen.Connecting;
        await _io.WaitAsync();
        try
        {
            CloseChannel();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(RequestTimeoutSeconds));
            _client = OpenGameClient(fingerprint);
            await _client.ConnectAsync(host, port, timeout.Token);
            RpcFingerprintPin.RememberHandshake(host, port, _client.ServerFingerprint, _client.ServerBuildId);
            var result = await _client.JoinAsync(name, joinCode.Length > 0 ? joinCode : null, timeout.Token, ReconnectToken);
            if (result.ConnectionLost)
            {
                FailUnreachable(host, port);
                return;
            }

            if (!result.Ok)
            {
                FailJoin(result.Error, host, port);
                return;
            }

            PlayerId = result.PlayerId;
            ReconnectToken = result.ReconnectToken;
            Screen = ClientScreen.Lobby;
        }
        catch (Exception ex)
        {
            if (IsFingerprintMismatch(ex))
            {
                FailFingerprint();
                return;
            }

            if (IsFingerprintStoreFailure(ex))
            {
                FailStore();
                return;
            }

            FailUnreachable(host, port);
            return;
        }
        finally
        {
            _io.Release();
        }

        await RefreshLobbyAsync();
    }

    public async Task RefreshLobbyAsync()
    {
        if (_client is null || Screen is ClientScreen.Join or ClientScreen.Connecting)
        {
            return;
        }

        try
        {
            var lobby = await RequestAsync(new ProtocolMessage { Type = MessageTypes.Lobby });
            ApplyLobbyState(lobby);
        }
        catch (Exception)
        {
            FailLost();
        }
    }

    public async Task ToggleReadyAsync()
    {
        if (Screen != ClientScreen.Lobby || _readyPending || Lobby is null || _client is null)
        {
            return;
        }

        _readyPending = true;
        try
        {
            var type = Lobby.LocalReady ? MessageTypes.Unready : MessageTypes.Ready;
            var reply = await RequestAsync(new ProtocolMessage { Type = type });
            if (reply.Type == MessageTypes.Error)
            {
                reply = await RequestAsync(new ProtocolMessage { Type = MessageTypes.Lobby });
            }

            ApplyLobbyState(reply);
        }
        catch (Exception)
        {
            FailLost();
        }
        finally
        {
            _readyPending = false;
        }
    }

    public async Task<ProtocolMessage> RequestAsync(ProtocolMessage message)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _io.WaitAsync();
        try
        {
            if (_client is null)
            {
                throw new IOException("Connection closed before a protocol message arrived.");
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(RequestTimeoutSeconds));
            return await _client.RequestAsync(message, timeout.Token);
        }
        finally
        {
            _io.Release();
        }
    }

    public async Task SendIntentAsync(ProtocolMessage message)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_client is null)
        {
            throw new IOException("Connection closed before a protocol message arrived.");
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(RequestTimeoutSeconds));
        await _client.SendIntentAsync(message, timeout.Token);
    }

    public SnapshotBuffer Snapshots => _client?.Snapshots ?? _emptySnapshots;

    public bool TryDequeueError(out ProtocolMessage refusal)
    {
        if (_client is null)
        {
            refusal = new ProtocolMessage();
            return false;
        }

        return _client.TryDequeueError(out refusal);
    }

    public void NoteArena(ProtocolMessage message)
    {
        if (Screen != ClientScreen.Arena)
        {
            return;
        }

        if (message.Type == MessageTypes.Arena && message.Phase == MatchPhases.Lobby)
        {
            Screen = ClientScreen.Lobby;
        }
    }

    public void Leave()
    {
        CloseChannel();
        ClearMatch();
        Screen = ClientScreen.Join;
        FailureMessage = null;
        FocusField = null;
        _readyPending = false;
    }

    public void FailLost()
    {
        CloseChannel();
        ClearMatch();
        Screen = ClientScreen.Join;
        FailureMessage = "Connection to the server was lost";
        FocusField = null;
        _readyPending = false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CloseChannel();
        _io.Dispose();
    }

    public static string StatusFor(IReadOnlyList<SessionPlayer> players)
    {
        var count = players.Count;
        if (count == 1)
        {
            return "Waiting for another player";
        }

        if (count is 3 or 5)
        {
            return "Need one more player for even teams";
        }

        if (count is 2 or 4 or 6)
        {
            var waiting = players.Count(player => player.Ready != true);
            if (waiting == 1)
            {
                return "Waiting for 1 player to ready up";
            }

            if (waiting > 1)
            {
                return $"Waiting for {waiting} players to ready up";
            }
        }

        return "";
    }

    private void ApplyLobbyState(ProtocolMessage message)
    {
        if (message.Type == MessageTypes.Error)
        {
            return;
        }

        if (message.Type != MessageTypes.LobbyState || message.Players is null)
        {
            throw new InvalidDataException($"Expected lobby_state, got type={message.Type}");
        }

        _players = [.. message.Players.OrderBy(player => player.PlayerId)];
        if (message.Phase == LobbyPhases.Started)
        {
            Lobby = null;
            Screen = ClientScreen.Arena;
            return;
        }

        var self = _players.FirstOrDefault(player => player.PlayerId == PlayerId);
        Lobby = new LobbyView
        {
            Title = $"Lobby {_players.Count} / {ProtocolDefaults.FullRosterSize}",
            Status = StatusFor(_players),
            LocalReady = self?.Ready == true,
            Rows = [.. _players.Select(player => new LobbyRow
            {
                PlayerId = player.PlayerId,
                Name = player.Name ?? "",
                Ready = player.Ready == true,
                Self = player.PlayerId == PlayerId,
            })],
        };
        Screen = ClientScreen.Lobby;
    }

    private void FailJoin(string? error, string host, int port)
    {
        CloseChannel();
        ClearMatch();
        Screen = ClientScreen.Join;
        if (string.Equals(error, RpcAuthReasons.FingerprintMismatch, StringComparison.Ordinal))
        {
            FailFingerprint();
            return;
        }

        if (string.Equals(error, "invalid join code", StringComparison.Ordinal))
        {
            FailureMessage = "Wrong or missing join code";
            FocusField = JoinField.JoinCode;
            return;
        }

        if (string.Equals(error, "lobby is full", StringComparison.Ordinal))
        {
            FailureMessage = "The lobby is full (6 players)";
            return;
        }

        if (string.Equals(error, "name already in use", StringComparison.Ordinal))
        {
            FailureMessage = "That name is already in use";
            FocusField = JoinField.Name;
            return;
        }

        if (string.IsNullOrWhiteSpace(error))
        {
            FailUnreachable(host, port);
            return;
        }

        FailureMessage = $"Could not join: {error}";
    }

    private void FailUnreachable(string host, int port)
    {
        CloseChannel();
        ClearMatch();
        Screen = ClientScreen.Join;
        FailureMessage = $"Could not reach the server at {host}:{port}";
        FocusField = null;
        _readyPending = false;
    }

    private void FailFingerprint()
    {
        CloseChannel();
        ClearMatch();
        Screen = ClientScreen.Join;
        FailureMessage = "Server fingerprint does not match";
        FocusField = null;
        _readyPending = false;
    }

    private void FailStore()
    {
        CloseChannel();
        ClearMatch();
        Screen = ClientScreen.Join;
        FailureMessage = "Could not read the saved server fingerprint";
        FocusField = null;
        _readyPending = false;
    }

    private static bool IsFingerprintMismatch(Exception ex)
    {
        for (var current = ex; current is not null; current = current.InnerException)
        {
            if (current.Message.Contains(RpcAuthReasons.FingerprintMismatch, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsFingerprintStoreFailure(Exception ex)
    {
        for (var current = ex; current is not null; current = current.InnerException)
        {
            if (current.Message.Contains(RpcFingerprintStore.UnreadableMessage, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private void ClearMatch()
    {
        PlayerId = 0;
        Lobby = null;
        _players = [];
    }

    private readonly SnapshotBuffer _emptySnapshots = new();

    private static UdpGameClient OpenGameClient(string? fingerprint)
    {
        return new UdpGameClient(fingerprint) { QueueReplies = false };
    }

    private void CloseChannel()
    {
        _client?.Dispose();
        _client = null;
    }

    private static bool TryParsePort(string? raw, out int port)
    {
        return int.TryParse(raw?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out port)
            && port is >= 1 and <= 65535;
    }

    private static string RandomName()
    {
        return $"player-{Guid.NewGuid():N}"[..16];
    }
}
