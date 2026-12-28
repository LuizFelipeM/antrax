using System.Globalization;
using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

/// <summary>
/// Headless check that drives ClientLobbySession through the join screen,
/// lobby view, ready toggle, join code, and retry paths.
/// </summary>
internal static class HarnessClientLobby
{
    public static async Task RunAsync()
    {
        var role = ReadRequired("ANTRAX_HARNESS_ROLE");
        switch (role)
        {
            case "main":
                await RunMainAsync();
                break;
            case "match":
                await RunMatchAsync();
                break;
            case "drop":
                await RunDropAsync();
                break;
            case "code":
                await RunCodeAsync();
                break;
            default:
                throw new InvalidOperationException($"Unknown client-lobby role '{role}'");
        }
    }

    private static async Task RunMainAsync()
    {
        ProveJoinScreenValidation();

        var host = Host();
        var port = Port();
        var closedPort = ReadInt("ANTRAX_CLIENT_LOBBY_CLOSED_PORT", port == 65535 ? port - 1 : port + 1);

        using (var unreachable = Session("away", host, closedPort.ToString(CultureInfo.InvariantCulture), ""))
        {
            await unreachable.JoinAsync();
            Require(unreachable.Screen == ClientScreen.Join, "Unreachable join stayed off the join screen");
            Require(
                unreachable.FailureMessage == $"Could not reach the server at {host}:{closedPort}",
                $"Unreachable message was '{unreachable.FailureMessage}'");
            GD.Print($"CLIENT_LOBBY_UNREACHABLE host={host} port={closedPort}");
        }

        using var first = Session("lobby-a", host, port.ToString(CultureInfo.InvariantCulture), "");
        await first.JoinAsync();
        Require(first.Screen == ClientScreen.Lobby, "First join did not reach the lobby");
        Require(first.Lobby is not null, "First join has no lobby view");
        Require(first.Lobby!.Title == "Lobby 1 / 6", $"Title was '{first.Lobby.Title}'");
        Require(first.Lobby.Status == "Waiting for another player", $"Status was '{first.Lobby.Status}'");
        Require(first.Lobby.Rows.Count == 1 && first.Lobby.Rows[0].Self, "Local player row is missing (you)");
        Require(first.Lobby.Rows[0].Text.Contains("Not ready", StringComparison.Ordinal), "First player was not shown not ready");
        GD.Print($"CLIENT_LOBBY_JOIN playerId={first.PlayerId} status={first.Lobby.Status}");

        using var second = Session("lobby-b", host, port.ToString(CultureInfo.InvariantCulture), "");
        await second.JoinAsync();
        await WaitForLobbyAsync(first, view => view.Rows.Count == 2);
        await WaitForLobbyAsync(second, view => view.Rows.Count == 2);
        Require(first.Lobby!.Status == "Waiting for 2 players to ready up", $"Two-player status was '{first.Lobby.Status}'");
        Require(first.Lobby.Rows.Select(row => row.PlayerId).SequenceEqual(first.Lobby.Rows.Select(row => row.PlayerId).Order()), "Roster is not in playerId order");
        GD.Print($"CLIENT_LOBBY_ROSTER count=2 status={first.Lobby.Status}");

        var readyBefore = first.Lobby.LocalReady;
        var pending = first.ToggleReadyAsync();
        await first.ToggleReadyAsync();
        await pending;
        await WaitForLobbyAsync(first, view => view.LocalReady != readyBefore);
        Require(first.Lobby!.ReadyButtonText == "Unready", "Ready button did not switch to Unready");
        Require(first.Lobby.Status == "Waiting for 1 player to ready up", $"One-ready status was '{first.Lobby.Status}'");
        GD.Print("CLIENT_LOBBY_READY once=1");

        await first.ToggleReadyAsync();
        await WaitForLobbyAsync(first, view => !view.LocalReady);
        Require(first.Lobby!.ReadyButtonText == "Ready", "Unready button did not switch back to Ready");
        GD.Print("CLIENT_LOBBY_UNREADY");

        using var third = Session("lobby-c", host, port.ToString(CultureInfo.InvariantCulture), "");
        await third.JoinAsync();
        await WaitForLobbyAsync(first, view => view.Rows.Count == 3);
        Require(first.Lobby!.Status == "Need one more player for even teams", $"Odd status was '{first.Lobby.Status}'");
        GD.Print($"CLIENT_LOBBY_ODD status={first.Lobby.Status}");

        var overlapRefresh = first.RefreshLobbyAsync();
        var overlapReady = first.ToggleReadyAsync();
        await Task.WhenAll(overlapRefresh, overlapReady);
        Require(first.Screen == ClientScreen.Lobby, "Overlapping lobby refresh and ready dropped the client");
        await WaitForLobbyAsync(first, view => view.LocalReady);
        await first.ToggleReadyAsync();
        await WaitForLobbyAsync(first, view => !view.LocalReady);
        GD.Print("CLIENT_LOBBY_OVERLAP");

        using var fourth = Session("lobby-d", host, port.ToString(CultureInfo.InvariantCulture), "");
        using var fifth = Session("lobby-e", host, port.ToString(CultureInfo.InvariantCulture), "");
        await fourth.JoinAsync();
        await fifth.JoinAsync();
        await WaitForLobbyAsync(first, view => view.Rows.Count == 5);
        Require(first.Lobby!.Status == "Need one more player for even teams", $"Five-player status was '{first.Lobby.Status}'");
        GD.Print($"CLIENT_LOBBY_FIVE status={first.Lobby.Status}");

        fifth.Leave();
        fourth.Leave();
        third.Leave();
        second.Leave();
        first.Leave();
        await WaitUntilEmptyAsync(host, port);

        var holders = new List<ClientLobbySession>();
        try
        {
            for (var i = 1; i <= ProtocolDefaults.FullRosterSize; i++)
            {
                var holder = Session($"full-{i}", host, port.ToString(CultureInfo.InvariantCulture), "");
                holders.Add(holder);
                await holder.JoinAsync();
                Require(holder.Screen == ClientScreen.Lobby, $"Full-lobby holder {i} did not join");
            }

            using var seventh = Session("full-7", host, port.ToString(CultureInfo.InvariantCulture), "");
            await seventh.JoinAsync();
            Require(seventh.Screen == ClientScreen.Join, "Seventh join did not return to the join screen");
            Require(seventh.FailureMessage == "The lobby is full (6 players)", $"Full message was '{seventh.FailureMessage}'");
            GD.Print("CLIENT_LOBBY_FULL");
        }
        finally
        {
            foreach (var holder in holders)
            {
                holder.Dispose();
            }
        }

        await WaitUntilEmptyAsync(host, port);

        using var named = Session("taken", host, port.ToString(CultureInfo.InvariantCulture), "");
        await named.JoinAsync();
        using var duplicate = Session("taken", host, port.ToString(CultureInfo.InvariantCulture), "");
        await duplicate.JoinAsync();
        Require(duplicate.FailureMessage == "That name is already in use", $"Taken-name message was '{duplicate.FailureMessage}'");
        Require(duplicate.FocusField == JoinField.Name, "Taken name did not select the name field");
        duplicate.Name = "taken-2";
        await duplicate.JoinAsync();
        Require(duplicate.Screen == ClientScreen.Lobby, "Retry after a taken name did not join");
        Require(duplicate.PlayerId != named.PlayerId, "Retry reused a playerId");
        GD.Print($"CLIENT_LOBBY_RETRY playerId={duplicate.PlayerId}");
    }

    private static async Task RunMatchAsync()
    {
        var host = Host();
        var port = Port().ToString(CultureInfo.InvariantCulture);
        using var first = Session("match-a", host, port, "");
        using var second = Session("match-b", host, port, "");
        await first.JoinAsync();
        await second.JoinAsync();
        await first.ToggleReadyAsync();
        await second.ToggleReadyAsync();
        await WaitForScreenAsync(first, ClientScreen.Arena);
        await WaitForScreenAsync(second, ClientScreen.Arena);
        GD.Print($"CLIENT_LOBBY_ARENA playerId={first.PlayerId}");

        using var late = Session("match-c", host, port, "");
        await late.JoinAsync();
        Require(late.Screen == ClientScreen.Arena, "Late join did not go straight to the arena");
        GD.Print($"CLIENT_LOBBY_LATE playerId={late.PlayerId}");

        var firstId = first.PlayerId;
        var secondId = second.PlayerId;
        await WaitForLobbyReturnAsync(first, second, late);
        Require(first.PlayerId == firstId && second.PlayerId == secondId, "Return to lobby changed a playerId");
        Require(first.Lobby!.Rows.All(row => !row.Ready), "Return to lobby left a player ready");
        Require(second.Lobby!.Rows.All(row => !row.Ready) && late.Lobby!.Rows.All(row => !row.Ready), "A returned player still showed ready");
        GD.Print($"CLIENT_LOBBY_RETURN count={first.Lobby.Rows.Count}");
    }

    private static async Task RunDropAsync()
    {
        var rendezvous = ReadRequired("ANTRAX_RENDEZVOUS_DIR");
        Directory.CreateDirectory(rendezvous);
        using var session = Session("drop-a", Host(), Port().ToString(CultureInfo.InvariantCulture), "");
        await session.JoinAsync();
        Require(session.Screen == ClientScreen.Lobby, "Drop client did not join");
        await File.WriteAllTextAsync(Path.Combine(rendezvous, "joined"), session.PlayerId.ToString(CultureInfo.InvariantCulture));
        GD.Print($"CLIENT_LOBBY_DROP_JOINED playerId={session.PlayerId}");

        await WaitForFileAsync(Path.Combine(rendezvous, "server-stopped"));
        await session.RefreshLobbyAsync();
        Require(session.Screen == ClientScreen.Join, "Lost connection did not return to the join screen");
        Require(session.FailureMessage == "Connection to the server was lost", $"Lost message was '{session.FailureMessage}'");
        GD.Print("CLIENT_LOBBY_LOST");

        await WaitForFileAsync(Path.Combine(rendezvous, "server-back"));
        await session.JoinAsync();
        Require(session.Screen == ClientScreen.Lobby, "Retry after a lost connection did not join");
        GD.Print($"CLIENT_LOBBY_DROP_RETRY playerId={session.PlayerId}");
    }

    private static async Task RunCodeAsync()
    {
        var host = Host();
        var port = Port().ToString(CultureInfo.InvariantCulture);
        var code = ReadRequired("ANTRAX_JOIN_CODE");

        using (var missing = Session("code-miss", host, port, ""))
        {
            await missing.JoinAsync();
            Require(missing.FailureMessage == "Wrong or missing join code", $"Missing-code message was '{missing.FailureMessage}'");
            Require(missing.FocusField == JoinField.JoinCode, "Missing code did not select the join code field");
            GD.Print("CLIENT_LOBBY_CODE_MISSING");
        }

        using (var wrong = Session("code-wrong", host, port, string.Equals(code.ToUpperInvariant(), code, StringComparison.Ordinal) ? code.ToLowerInvariant() : code.ToUpperInvariant()))
        {
            if (wrong.JoinCode == code)
            {
                wrong.JoinCode = code + "x";
            }

            await wrong.JoinAsync();
            Require(wrong.FailureMessage == "Wrong or missing join code", $"Wrong-code message was '{wrong.FailureMessage}'");
            GD.Print("CLIENT_LOBBY_CODE_WRONG");
        }

        using var accepted = Session("code-ok", host, port, $" {code} ");
        await accepted.JoinAsync();
        Require(accepted.Screen == ClientScreen.Lobby, "Trimmed join code was refused");
        GD.Print($"CLIENT_LOBBY_CODE_OK playerId={accepted.PlayerId}");

        var refused = await accepted.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ping, Id = "code-ping", JoinCode = code });
        Require(refused.Type == MessageTypes.Error && refused.Error == "joinCode is only allowed on join", "joinCode on ping was not refused");
        Require(refused.JoinCode is null, "Server echoed joinCode");
        GD.Print("CLIENT_LOBBY_CODE_FIELD_REFUSED");
    }

    private static void ProveJoinScreenValidation()
    {
        using var empty = Session(" ", "127.0.0.1", "17777", "");
        empty.Name = "   ";
        Require(!empty.TryValidate(out _), "Empty name was accepted");

        using var tooLong = Session("abcdefghijklmnopq", "127.0.0.1", "17777", "");
        Require(!tooLong.TryValidate(out _), "A 17-character name was accepted");

        using var badPort = Session("ok-name", "127.0.0.1", "0", "");
        Require(!badPort.TryValidate(out _), "Port 0 was accepted");

        using var textPort = Session("ok-name", "127.0.0.1", "abc", "");
        Require(!textPort.TryValidate(out _), "A non-numeric port was accepted");

        using var ok = Session("ok-name", "127.0.0.1", "17777", "");
        Require(ok.TryValidate(out _), "Valid join-screen values were rejected");
        GD.Print("CLIENT_LOBBY_VALIDATION");
    }

    private static ClientLobbySession Session(string name, string host, string port, string joinCode)
    {
        return new ClientLobbySession
        {
            Name = name,
            Host = host,
            PortText = port,
            JoinCode = joinCode,
        };
    }

    private static async Task WaitForLobbyAsync(ClientLobbySession session, Func<LobbyView, bool> ready)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!timeout.IsCancellationRequested)
        {
            await session.RefreshLobbyAsync();
            if (session.Lobby is { } view && ready(view))
            {
                return;
            }

            await Task.Delay(ClientLobbySession.LobbyRefreshMilliseconds, timeout.Token);
        }

        throw new TimeoutException("Lobby view did not reach the expected state");
    }

    private static async Task WaitForScreenAsync(ClientLobbySession session, ClientScreen screen)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (session.Screen != screen)
        {
            timeout.Token.ThrowIfCancellationRequested();
            if (session.Screen == ClientScreen.Lobby)
            {
                await session.RefreshLobbyAsync();
            }

            await Task.Delay(50, timeout.Token);
        }
    }

    private static async Task WaitForLobbyReturnAsync(params ClientLobbySession[] sessions)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(180));
        while (sessions.Any(session => session.Screen != ClientScreen.Lobby))
        {
            timeout.Token.ThrowIfCancellationRequested();
            foreach (var session in sessions)
            {
                if (session.Screen == ClientScreen.Arena)
                {
                    var arena = await session.RequestAsync(new ProtocolMessage { Type = MessageTypes.Arena });
                    session.NoteArena(arena);
                    if (session.Screen == ClientScreen.Lobby)
                    {
                        await session.RefreshLobbyAsync();
                    }
                }
                else if (session.Screen == ClientScreen.Lobby)
                {
                    await session.RefreshLobbyAsync();
                }
                else
                {
                    throw new InvalidOperationException($"Match client left play: {session.FailureMessage}");
                }
            }

            await Task.Delay(50, timeout.Token);
        }
    }

    private static async Task WaitUntilEmptyAsync(string host, int port)
    {
        using var probe = Session("probe", host, port.ToString(CultureInfo.InvariantCulture), "");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!timeout.IsCancellationRequested)
        {
            await probe.JoinAsync();
            if (probe.Screen == ClientScreen.Lobby && probe.Lobby?.Rows.Count == 1)
            {
                probe.Leave();
                return;
            }

            probe.Leave();
            await Task.Delay(100, timeout.Token);
        }

        throw new TimeoutException("Lobby did not empty");
    }

    private static async Task WaitForFileAsync(string path)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (!File.Exists(path))
        {
            timeout.Token.ThrowIfCancellationRequested();
            await Task.Delay(50, timeout.Token);
        }
    }

    private static string Host() => System.Environment.GetEnvironmentVariable("ANTRAX_HOST") ?? ProtocolDefaults.Host;

    private static int Port()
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

    private static int ReadInt(string name, int fallback)
    {
        var raw = System.Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return fallback;
        }

        if (!int.TryParse(raw, out var value))
        {
            throw new InvalidOperationException($"Invalid {name}: {raw}");
        }

        return value;
    }

    private static string ReadRequired(string name)
    {
        var raw = System.Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(raw))
        {
            throw new InvalidOperationException($"{name} is required");
        }

        return raw;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
