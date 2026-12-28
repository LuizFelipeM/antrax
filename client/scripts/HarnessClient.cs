using System.Globalization;
using System.Threading.Tasks;
using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

public partial class HarnessClient : Node
{
    public override async void _Ready()
    {
        var exitCode = 1;
        try
        {
            var mode = System.Environment.GetEnvironmentVariable("ANTRAX_HARNESS_MODE");
            if (string.IsNullOrWhiteSpace(mode) && DisplayServer.GetName() != "headless")
            {
                GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://scenes/arena.tscn");
                return;
            }

            if (string.Equals(mode, "session", StringComparison.OrdinalIgnoreCase))
            {
                await RunSessionClientAsync();
                GD.Print("HARNESS_SESSION_OK");
            }
            else if (string.Equals(mode, "roster", StringComparison.OrdinalIgnoreCase))
            {
                await RunRosterClientAsync();
                GD.Print("HARNESS_ROSTER_OK");
            }
            else if (string.Equals(mode, "lobby", StringComparison.OrdinalIgnoreCase))
            {
                await HarnessLobbyClient.RunAsync();
                GD.Print("HARNESS_LOBBY_OK");
            }
            else if (string.Equals(mode, "phase", StringComparison.OrdinalIgnoreCase))
            {
                await HarnessPhaseClient.RunAsync();
                GD.Print("HARNESS_PHASE_OK");
            }
            else if (string.Equals(mode, "arena", StringComparison.OrdinalIgnoreCase))
            {
                await HarnessArenaClient.RunAsync(this);
                GD.Print("HARNESS_ARENA_OK");
            }
            else if (string.Equals(mode, "combat", StringComparison.OrdinalIgnoreCase))
            {
                await HarnessCombatClient.RunAsync(this);
                GD.Print("HARNESS_COMBAT_OK");
            }
            else if (string.Equals(mode, "bomb", StringComparison.OrdinalIgnoreCase))
            {
                await HarnessBombClient.RunAsync(this, timerOnly: false);
                GD.Print("HARNESS_BOMB_OK");
            }
            else if (string.Equals(mode, "bomb-timer", StringComparison.OrdinalIgnoreCase))
            {
                await HarnessBombClient.RunAsync(this, timerOnly: true);
                GD.Print("HARNESS_BOMB_OK");
            }
            else if (string.Equals(mode, "match-1v1", StringComparison.OrdinalIgnoreCase))
            {
                await HarnessMatchClient.RunAsync(2);
                GD.Print("HARNESS_MATCH_OK");
            }
            else if (string.Equals(mode, "match-3v3", StringComparison.OrdinalIgnoreCase))
            {
                await HarnessMatchClient.RunAsync(ProtocolDefaults.FullRosterSize);
                GD.Print("HARNESS_MATCH_OK");
            }
            else if (string.Equals(mode, "client-lobby", StringComparison.OrdinalIgnoreCase))
            {
                await HarnessClientLobby.RunAsync();
                GD.Print("HARNESS_CLIENT_LOBBY_OK");
            }
            else if (string.Equals(mode, "match-hud", StringComparison.OrdinalIgnoreCase))
            {
                await HarnessMatchHudClient.RunAsync(this);
            }
            else
            {
                await RunRoundTripAsync();
                GD.Print("HARNESS_OK");
            }

            exitCode = 0;
        }
        catch (Exception ex)
        {
            GD.PrintErr($"HARNESS_FAIL: {ex.Message}");
            exitCode = 1;
        }

        GetTree().Quit(exitCode);
    }

    private static async Task RunRoundTripAsync()
    {
        var host = System.Environment.GetEnvironmentVariable("ANTRAX_HOST") ?? ProtocolDefaults.Host;
        var port = ReadPort();
        var name = ReadClientName(ProtocolDefaults.HarnessClientName);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));

        GD.Print($"CLIENT_CONNECT host={host} port={port}");
        using var channel = await LineChannel.ConnectAsync(host, port, timeout.Token);

        var joinAck = await JoinAsync(channel, name, timeout.Token);
        GD.Print($"CLIENT_JOIN_ACK playerId={joinAck.PlayerId}");

        const string pingId = "harness-1";
        await PingAsync(channel, pingId, timeout.Token);
        GD.Print($"CLIENT_PONG id={pingId} playerId={joinAck.PlayerId}");
    }

    private static async Task RunSessionClientAsync()
    {
        var role = ReadRequiredEnv("ANTRAX_HARNESS_ROLE");
        if (role is not ("a" or "b"))
        {
            throw new InvalidOperationException($"ANTRAX_HARNESS_ROLE must be 'a' or 'b', got '{role}'");
        }

        var rendezvous = ReadRequiredEnv("ANTRAX_RENDEZVOUS_DIR");
        Directory.CreateDirectory(rendezvous);

        var host = System.Environment.GetEnvironmentVariable("ANTRAX_HOST") ?? ProtocolDefaults.Host;
        var port = ReadPort();
        var defaultName = role == "a" ? ProtocolDefaults.HarnessClientNameA : ProtocolDefaults.HarnessClientNameB;
        var name = ReadClientName(defaultName);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));

        GD.Print($"CLIENT_CONNECT host={host} port={port} role={role} name={name}");
        using var channel = await LineChannel.ConnectAsync(host, port, timeout.Token);

        var joinAck = await JoinAsync(channel, name, timeout.Token);
        var playerId = joinAck.PlayerId!.Value;
        GD.Print($"CLIENT_JOIN_ACK playerId={playerId} name={name}");
        await WriteRendezvousFileAsync(JoinedPath(rendezvous, role), $"playerId={playerId}\nname={name}\n", timeout.Token);

        var peerRole = role == "a" ? "b" : "a";
        await WaitForFileAsync(JoinedPath(rendezvous, peerRole), timeout.Token);
        var selfJoin = ReadJoinedFile(JoinedPath(rendezvous, role));
        var peerJoin = ReadJoinedFile(JoinedPath(rendezvous, peerRole));
        if (selfJoin.PlayerId == peerJoin.PlayerId)
        {
            throw new InvalidOperationException($"Both clients received the same playerId={selfJoin.PlayerId}");
        }

        GD.Print($"CLIENT_PEER_JOIN role={peerRole} playerId={peerJoin.PlayerId} name={peerJoin.Name}");

        var firstPingId = $"harness-{role}-1";
        await PingAsync(channel, firstPingId, timeout.Token);
        GD.Print($"CLIENT_PONG id={firstPingId} playerId={playerId}");

        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.pinged"), firstPingId, timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, $"{peerRole}.pinged"), timeout.Token);

        var expected = new Dictionary<int, string>
        {
            [selfJoin.PlayerId] = selfJoin.Name,
            [peerJoin.PlayerId] = peerJoin.Name,
        };
        var sessionPlayers = await RequestSessionAsync(channel, timeout.Token);
        AssertSessionPlayers(sessionPlayers, expected);
        GD.Print($"CLIENT_SESSION_STATE count={sessionPlayers.Count} playerIds={string.Join(",", sessionPlayers.Select(player => player.PlayerId))}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.session"), "ok", timeout.Token);
        await WaitForFileAsync(Path.Combine(rendezvous, $"{peerRole}.session"), timeout.Token);

        if (role == "a")
        {
            GD.Print("CLIENT_DISCONNECT role=a");
            return;
        }

        await WaitForFileAsync(Path.Combine(rendezvous, "a.left"), timeout.Token);
        await WaitUntilPlayerGoneAsync(channel, selfJoin.PlayerId, peerJoin.PlayerId, timeout.Token);

        const string secondPingId = "harness-b-2";
        await PingAsync(channel, secondPingId, timeout.Token);
        GD.Print($"CLIENT_PONG id={secondPingId} playerId={playerId}");

        var remaining = await RequestSessionAsync(channel, timeout.Token);
        AssertSessionPlayers(
            remaining,
            new Dictionary<int, string> { [selfJoin.PlayerId] = selfJoin.Name });
        GD.Print($"CLIENT_SESSION_STATE_AFTER_LEAVE count={remaining.Count} playerId={selfJoin.PlayerId}");
    }

    private static async Task RunRosterClientAsync()
    {
        var role = ReadRequiredEnv("ANTRAX_HARNESS_ROLE");
        if (!int.TryParse(role, NumberStyles.Integer, CultureInfo.InvariantCulture, out var slot) || slot is < 1 or > ProtocolDefaults.FullRosterSize)
        {
            throw new InvalidOperationException(
                $"ANTRAX_HARNESS_ROLE must be 1..{ProtocolDefaults.FullRosterSize} for the roster harness, got '{role}'");
        }

        var rendezvous = ReadRequiredEnv("ANTRAX_RENDEZVOUS_DIR");
        Directory.CreateDirectory(rendezvous);

        var host = System.Environment.GetEnvironmentVariable("ANTRAX_HOST") ?? ProtocolDefaults.Host;
        var port = ReadPort();
        var name = ReadClientName($"harness-client-{slot}");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));

        GD.Print($"CLIENT_CONNECT host={host} port={port} role={role} name={name}");
        using var channel = await LineChannel.ConnectAsync(host, port, timeout.Token);

        var joinAck = await JoinAsync(channel, name, timeout.Token);
        var playerId = joinAck.PlayerId!.Value;
        GD.Print($"CLIENT_JOIN_ACK playerId={playerId} name={name}");
        await WriteRendezvousFileAsync(JoinedPath(rendezvous, role), $"playerId={playerId}\nname={name}\n", timeout.Token);

        var roster = await WaitForRosterJoinsAsync(rendezvous, timeout.Token);
        AssertUniquePlayerIds(roster);
        var selfJoin = roster[role];
        GD.Print($"CLIENT_ROSTER_JOINED count={roster.Count} playerId={selfJoin.PlayerId}");

        var firstPingId = $"harness-{role}-1";
        await PingAsync(channel, firstPingId, timeout.Token);
        GD.Print($"CLIENT_PONG id={firstPingId} playerId={playerId}");

        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.pinged"), firstPingId, timeout.Token);
        await WaitForRosterMarkersAsync(rendezvous, "pinged", timeout.Token);

        var expected = roster.ToDictionary(pair => pair.Value.PlayerId, pair => pair.Value.Name);
        var sessionPlayers = await RequestSessionAsync(channel, timeout.Token);
        AssertSessionPlayers(sessionPlayers, expected);
        GD.Print($"CLIENT_SESSION_STATE count={sessionPlayers.Count} playerIds={string.Join(",", sessionPlayers.Select(player => player.PlayerId))}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.session"), "ok", timeout.Token);
        await WaitForRosterMarkersAsync(rendezvous, "session", timeout.Token);

        const string leaveRole = "1";
        if (role == leaveRole)
        {
            GD.Print("CLIENT_DISCONNECT role=1");
            return;
        }

        await WaitForFileAsync(Path.Combine(rendezvous, $"{leaveRole}.left"), timeout.Token);
        var goneId = roster[leaveRole].PlayerId;
        await WaitUntilRosterHasPlayersAsync(channel, selfJoin.PlayerId, goneId, ProtocolDefaults.FullRosterSize - 1, timeout.Token);

        var secondPingId = $"harness-{role}-2";
        await PingAsync(channel, secondPingId, timeout.Token);
        GD.Print($"CLIENT_PONG id={secondPingId} playerId={playerId}");

        expected.Remove(goneId);
        var remaining = await RequestSessionAsync(channel, timeout.Token);
        AssertSessionPlayers(remaining, expected);
        GD.Print($"CLIENT_SESSION_STATE_AFTER_LEAVE count={remaining.Count} playerId={selfJoin.PlayerId}");
        await WriteRendezvousFileAsync(Path.Combine(rendezvous, $"{role}.left-check"), "ok", timeout.Token);
        for (var remainSlot = 2; remainSlot <= ProtocolDefaults.FullRosterSize; remainSlot++)
        {
            await WaitForFileAsync(
                Path.Combine(rendezvous, $"{remainSlot.ToString(CultureInfo.InvariantCulture)}.left-check"),
                timeout.Token);
        }
    }

    private static async Task<ProtocolMessage> JoinAsync(LineChannel channel, string name, CancellationToken cancellationToken)
    {
        await channel.SendAsync(
            new ProtocolMessage
            {
                Type = MessageTypes.Join,
                Name = name,
            },
            cancellationToken);

        var joinAck = await channel.ReceiveAsync(cancellationToken);
        if (joinAck.Type != MessageTypes.JoinAck || joinAck.Ok != true || joinAck.PlayerId is null)
        {
            throw new InvalidOperationException($"Expected join_ack, got type={joinAck.Type} ok={joinAck.Ok} error={joinAck.Error}");
        }

        return joinAck;
    }

    private static async Task PingAsync(LineChannel channel, string pingId, CancellationToken cancellationToken)
    {
        await channel.SendAsync(
            new ProtocolMessage
            {
                Type = MessageTypes.Ping,
                Id = pingId,
            },
            cancellationToken);

        var pong = await channel.ReceiveAsync(cancellationToken);
        if (pong.Type != MessageTypes.Pong || pong.Id != pingId)
        {
            throw new InvalidOperationException($"Expected pong id={pingId}, got type={pong.Type} id={pong.Id} error={pong.Error}");
        }
    }

    private static async Task<List<SessionPlayer>> RequestSessionAsync(LineChannel channel, CancellationToken cancellationToken)
    {
        await channel.SendAsync(
            new ProtocolMessage
            {
                Type = MessageTypes.Session,
            },
            cancellationToken);

        var reply = await channel.ReceiveAsync(cancellationToken);
        if (reply.Type != MessageTypes.SessionState || reply.Players is null)
        {
            throw new InvalidOperationException($"Expected session_state, got type={reply.Type} error={reply.Error}");
        }

        return reply.Players;
    }

    private static async Task WaitUntilPlayerGoneAsync(
        LineChannel channel,
        int selfId,
        int goneId,
        CancellationToken cancellationToken)
    {
        await WaitUntilRosterHasPlayersAsync(channel, selfId, goneId, 1, cancellationToken);
    }

    private static async Task WaitUntilRosterHasPlayersAsync(
        LineChannel channel,
        int selfId,
        int goneId,
        int expectedCount,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var players = await RequestSessionAsync(channel, cancellationToken);
            var ids = players.Select(player => player.PlayerId).ToHashSet();
            if (ids.Contains(selfId) && !ids.Contains(goneId) && ids.Count == expectedCount)
            {
                return;
            }

            await Task.Delay(50, cancellationToken);
        }
    }

    private static async Task<Dictionary<string, (int PlayerId, string Name)>> WaitForRosterJoinsAsync(
        string rendezvous,
        CancellationToken cancellationToken)
    {
        var roster = new Dictionary<string, (int PlayerId, string Name)>(StringComparer.Ordinal);
        for (var slot = 1; slot <= ProtocolDefaults.FullRosterSize; slot++)
        {
            var role = slot.ToString(CultureInfo.InvariantCulture);
            var path = JoinedPath(rendezvous, role);
            await WaitForFileAsync(path, cancellationToken);
            roster[role] = ReadJoinedFile(path);
        }

        return roster;
    }

    private static async Task WaitForRosterMarkersAsync(
        string rendezvous,
        string marker,
        CancellationToken cancellationToken)
    {
        for (var slot = 1; slot <= ProtocolDefaults.FullRosterSize; slot++)
        {
            await WaitForFileAsync(Path.Combine(rendezvous, $"{slot}.{marker}"), cancellationToken);
        }
    }

    private static void AssertUniquePlayerIds(Dictionary<string, (int PlayerId, string Name)> roster)
    {
        var seen = new HashSet<int>();
        foreach (var pair in roster)
        {
            if (!seen.Add(pair.Value.PlayerId))
            {
                throw new InvalidOperationException(
                    $"Roster clients received a duplicate playerId={pair.Value.PlayerId}");
            }
        }
    }

    private static void AssertSessionPlayers(List<SessionPlayer> players, Dictionary<int, string> expected)
    {
        if (players.Count != expected.Count)
        {
            throw new InvalidOperationException($"Expected {expected.Count} session players, got {players.Count}");
        }

        var seen = new HashSet<int>();
        foreach (var player in players)
        {
            if (!expected.TryGetValue(player.PlayerId, out var expectedName))
            {
                throw new InvalidOperationException($"Unexpected session playerId={player.PlayerId} name={player.Name}");
            }

            if (!string.Equals(player.Name, expectedName, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Session name mismatch for playerId={player.PlayerId}: expected '{expectedName}', got '{player.Name}'");
            }

            if (!seen.Add(player.PlayerId))
            {
                throw new InvalidOperationException($"Duplicate session playerId={player.PlayerId}");
            }
        }
    }

    private static string JoinedPath(string rendezvous, string role) => Path.Combine(rendezvous, $"{role}.joined");

    private static (int PlayerId, string Name) ReadJoinedFile(string path)
    {
        var lines = File.ReadAllLines(path);
        int? playerId = null;
        string? name = null;
        foreach (var line in lines)
        {
            if (line.StartsWith("playerId=", StringComparison.Ordinal))
            {
                playerId = int.Parse(line["playerId=".Length..], CultureInfo.InvariantCulture);
            }
            else if (line.StartsWith("name=", StringComparison.Ordinal))
            {
                name = line["name=".Length..];
            }
        }

        if (playerId is null || name is null)
        {
            throw new InvalidOperationException($"Invalid join rendezvous file: {path}");
        }

        return (playerId.Value, name);
    }

    private static async Task WriteRendezvousFileAsync(string path, string contents, CancellationToken cancellationToken)
    {
        var tempPath = path + ".tmp";
        await File.WriteAllTextAsync(tempPath, contents, cancellationToken);
        File.Move(tempPath, path, overwrite: true);
    }

    private static async Task WaitForFileAsync(string path, CancellationToken cancellationToken)
    {
        while (!File.Exists(path))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Delay(50, cancellationToken);
        }
    }

    private static string ReadClientName(string fallback)
    {
        var raw = System.Environment.GetEnvironmentVariable("ANTRAX_CLIENT_NAME");
        return string.IsNullOrWhiteSpace(raw) ? fallback : raw;
    }

    private static string ReadRequiredEnv(string name)
    {
        var raw = System.Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(raw))
        {
            throw new InvalidOperationException($"{name} is required for the session harness");
        }

        return raw;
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
