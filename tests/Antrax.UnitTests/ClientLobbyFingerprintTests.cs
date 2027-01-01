using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Antrax.Client;
using Antrax.Rpc;

namespace Antrax.UnitTests;

public sealed class ClientLobbyFingerprintTests
{
    [Fact]
    public async Task LobbyJoinSavesTheFingerprintAndDoesNotReuseItForAnotherHost()
    {
        var previousDir = Environment.GetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable);
        var previousPin = Environment.GetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable);
        var previousLog = Environment.GetEnvironmentVariable(RpcFingerprintPin.ServerLogVariable);
        var directory = Path.Combine(Path.GetTempPath(), "antrax-lobby-fingerprint-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            Environment.SetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable, directory);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable, null);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.ServerLogVariable, Path.Combine(directory, "missing-server.log"));

            await using var first = await FingerprintTestServer.StartAsync();
            await using var second = await FingerprintTestServer.StartAsync();
            Assert.NotEqual(first.Fingerprint, second.Fingerprint);

            using var session = new ClientLobbySession
            {
                Name = "ada",
                Host = "127.0.0.1",
                PortText = first.Port.ToString(CultureInfo.InvariantCulture),
            };
            await session.JoinAsync();
            Assert.Equal(ClientScreen.Lobby, session.Screen);
            Assert.Null(session.FailureMessage);
            Assert.Equal("", session.Fingerprint);
            Assert.True(RpcFingerprintStore.TryRead("127.0.0.1", first.Port, out var savedFirst));
            Assert.Equal(first.Fingerprint, savedFirst);

            session.Leave();
            session.Name = "beau";
            session.Host = "127.0.0.1";
            session.PortText = second.Port.ToString(CultureInfo.InvariantCulture);
            await session.JoinAsync();
            Assert.Equal(ClientScreen.Lobby, session.Screen);
            Assert.Null(session.FailureMessage);
            Assert.True(RpcFingerprintStore.TryRead("127.0.0.1", second.Port, out var savedSecond));
            Assert.Equal(second.Fingerprint, savedSecond);

            session.Leave();
            await first.StopAsync();
            await using var restarted = await FingerprintTestServer.StartAsync(first.Port, first.IdentityPath);
            Assert.Equal(first.Fingerprint, restarted.Fingerprint);
            session.Name = "cam";
            session.Host = "127.0.0.1";
            session.PortText = first.Port.ToString(CultureInfo.InvariantCulture);
            await session.JoinAsync();
            Assert.Equal(ClientScreen.Lobby, session.Screen);
            Assert.True(RpcFingerprintStore.TryRead("127.0.0.1", first.Port, out var savedRestart));
            Assert.Equal(first.Fingerprint, savedRestart);

            session.Leave();
            await restarted.StopAsync();
            await using var replaced = await FingerprintTestServer.StartAsync(first.Port);
            Assert.NotEqual(first.Fingerprint, replaced.Fingerprint);
            session.Name = "dee";
            session.Host = "127.0.0.1";
            session.PortText = first.Port.ToString(CultureInfo.InvariantCulture);
            await session.JoinAsync();
            Assert.Equal(ClientScreen.Join, session.Screen);
            Assert.Equal("Server fingerprint does not match", session.FailureMessage);
            Assert.DoesNotContain("JOIN_ACK", replaced.Log, StringComparison.Ordinal);

            session.Leave();
            await replaced.StopAsync();
            await using var newer = await FingerprintTestServer.StartAsync(first.Port, buildId: "next-build");
            Assert.NotEqual(first.Fingerprint, newer.Fingerprint);
            session.Name = "eve";
            session.Host = "127.0.0.1";
            session.PortText = first.Port.ToString(CultureInfo.InvariantCulture);
            await session.JoinAsync();
            Assert.Equal(ClientScreen.Lobby, session.Screen);
            Assert.Null(session.FailureMessage);
            Assert.True(RpcFingerprintStore.TryRead("127.0.0.1", first.Port, out var savedNewer));
            Assert.Equal(newer.Fingerprint, savedNewer);
        }
        finally
        {
            Environment.SetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable, previousDir);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable, previousPin);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.ServerLogVariable, previousLog);
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task StaleDockerCheckLogDoesNotBlockALoopbackJoin()
    {
        var previousDir = Environment.GetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable);
        var previousPin = Environment.GetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable);
        var previousLog = Environment.GetEnvironmentVariable(RpcFingerprintPin.ServerLogVariable);
        var previousCwd = Directory.GetCurrentDirectory();
        var repo = Path.Combine(Path.GetTempPath(), "antrax-lobby-docker-log-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(repo, "logs", "docker"));
        File.WriteAllText(Path.Combine(repo, "Antrax.slnx"), "");
        using var stale = RpcServerIdentity.Create();
        File.WriteAllText(
            Path.Combine(repo, "logs", "docker", "server.log"),
            $"SERVER_FINGERPRINT {stale.FingerprintHex}\nSERVER_READY host=0.0.0.0 port=17777\n");
        var storeDir = Path.Combine(repo, "store");
        Directory.CreateDirectory(storeDir);
        try
        {
            Environment.SetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable, storeDir);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable, null);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.ServerLogVariable, null);
            Directory.SetCurrentDirectory(repo);

            await using var server = await FingerprintTestServer.StartAsync();
            Assert.NotEqual(stale.FingerprintHex, server.Fingerprint);
            using var session = new ClientLobbySession
            {
                Name = "ada",
                Host = "127.0.0.1",
                PortText = server.Port.ToString(CultureInfo.InvariantCulture),
            };
            await session.JoinAsync();
            Assert.Equal(ClientScreen.Lobby, session.Screen);
            Assert.True(RpcFingerprintStore.TryRead("127.0.0.1", server.Port, out var saved));
            Assert.Equal(server.Fingerprint, saved);
        }
        finally
        {
            Directory.SetCurrentDirectory(previousCwd);
            Environment.SetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable, previousDir);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable, previousPin);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.ServerLogVariable, previousLog);
            Directory.Delete(repo, recursive: true);
        }
    }

    [Fact]
    public async Task LegacySavedFingerprintWithoutABuildIdIsClearedAndPinnedAgain()
    {
        var previousDir = Environment.GetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable);
        var previousPin = Environment.GetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable);
        var previousLog = Environment.GetEnvironmentVariable(RpcFingerprintPin.ServerLogVariable);
        var directory = Path.Combine(Path.GetTempPath(), "antrax-legacy-fingerprint-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            Environment.SetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable, directory);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable, null);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.ServerLogVariable, Path.Combine(directory, "missing-server.log"));

            await using var server = await FingerprintTestServer.StartAsync();
            using var stale = RpcServerIdentity.Create();
            Assert.NotEqual(stale.FingerprintHex, server.Fingerprint);
            File.WriteAllText(
                Path.Combine(directory, "server-fingerprints.json"),
                $"{{\"127.0.0.1:{server.Port}\":\"{stale.FingerprintHex}\"}}");
            Assert.True(RpcFingerprintStore.SavedEntryLacksBuildId("127.0.0.1", server.Port));

            using var session = new ClientLobbySession
            {
                Name = "ada",
                Host = "127.0.0.1",
                PortText = server.Port.ToString(CultureInfo.InvariantCulture),
            };
            await session.JoinAsync();
            Assert.Equal(ClientScreen.Lobby, session.Screen);
            Assert.Null(session.FailureMessage);
            Assert.True(RpcFingerprintStore.TryRead("127.0.0.1", server.Port, out var saved, out var version));
            Assert.Equal(server.Fingerprint, saved);
            Assert.Equal(RpcBuildId.Current, version);
            Assert.False(RpcFingerprintStore.SavedEntryLacksBuildId("127.0.0.1", server.Port));

            session.Leave();
            await server.StopAsync();
            await using var replaced = await FingerprintTestServer.StartAsync(server.Port);
            Assert.NotEqual(server.Fingerprint, replaced.Fingerprint);
            session.Name = "beau";
            await session.JoinAsync();
            Assert.Equal(ClientScreen.Join, session.Screen);
            Assert.Equal("Server fingerprint does not match", session.FailureMessage);
            Assert.DoesNotContain("JOIN_ACK", replaced.Log, StringComparison.Ordinal);
            Assert.True(RpcFingerprintStore.TryRead("127.0.0.1", replaced.Port, out var kept));
            Assert.Equal(server.Fingerprint, kept);
        }
        finally
        {
            Environment.SetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable, previousDir);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable, previousPin);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.ServerLogVariable, previousLog);
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task UnreadableFingerprintStoreReturnsToTheJoinScreen()
    {
        var previousDir = Environment.GetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable);
        var directory = Path.Combine(Path.GetTempPath(), "antrax-bad-fingerprint-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            Environment.SetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable, directory);
            File.WriteAllText(Path.Combine(directory, "server-fingerprints.json"), "{not-json");
            using var session = new ClientLobbySession
            {
                Name = "ada",
                Host = "203.0.113.10",
                PortText = "17777",
            };
            await session.JoinAsync();
            Assert.Equal(ClientScreen.Join, session.Screen);
            Assert.Equal("Could not read the saved server fingerprint", session.FailureMessage);
        }
        finally
        {
            Environment.SetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable, previousDir);
            Directory.Delete(directory, recursive: true);
        }
    }
}

internal sealed class FingerprintTestServer : IAsyncDisposable
{
    private readonly Process _process;

    private FingerprintTestServer(Process process, int port, string fingerprint, string identityPath, StringBuilder log)
    {
        _process = process;
        Port = port;
        Fingerprint = fingerprint;
        IdentityPath = identityPath;
        LogBuilder = log;
    }

    public int Port { get; }

    public string Fingerprint { get; }

    public string IdentityPath { get; }

    public string Log => LogBuilder.ToString();

    private StringBuilder LogBuilder { get; }

    public static async Task<FingerprintTestServer> StartAsync(int? port = null, string? identityPath = null, string? buildId = null)
    {
        var chosen = port ?? FreePort();
        identityPath ??= Path.Combine(Path.GetTempPath(), "antrax-lobby-identity-" + Guid.NewGuid().ToString("N"));
        var start = new ProcessStartInfo
        {
            FileName = "dotnet",
            ArgumentList = { "exec", ServerDllPath() },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.Environment["ANTRAX_HOST"] = "127.0.0.1";
        start.Environment["ANTRAX_PORT"] = chosen.ToString(CultureInfo.InvariantCulture);
        start.Environment[RpcServerIdentity.PathVariable] = identityPath;
        start.Environment.Remove("ANTRAX_JOIN_CODE");
        start.Environment.Remove(RpcBuildId.EnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(buildId))
        {
            start.Environment[RpcBuildId.EnvironmentVariable] = buildId;
        }
        var process = Process.Start(start) ?? throw new InvalidOperationException("server process did not start");
        var log = new StringBuilder();
        var fingerprint = "";
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (!timeout.IsCancellationRequested)
        {
            var line = await process.StandardOutput.ReadLineAsync(timeout.Token);
            if (line is null)
            {
                break;
            }

            log.AppendLine(line);
            if (line.StartsWith("SERVER_FINGERPRINT ", StringComparison.Ordinal))
            {
                fingerprint = line["SERVER_FINGERPRINT ".Length..].Trim();
            }

            if (line.Contains("SERVER_READY", StringComparison.Ordinal))
            {
                _ = DrainAsync(process, log);
                return new FingerprintTestServer(process, chosen, fingerprint, identityPath, log);
            }
        }

        process.Kill(entireProcessTree: true);
        throw new InvalidOperationException("server did not print SERVER_READY");
    }

    public async Task StopAsync()
    {
        if (!_process.HasExited)
        {
            _process.Kill(entireProcessTree: true);
            await _process.WaitForExitAsync();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        _process.Dispose();
    }

    private static async Task DrainAsync(Process process, StringBuilder log)
    {
        try
        {
            while (await process.StandardOutput.ReadLineAsync() is { } line)
            {
                log.AppendLine(line);
            }
        }
        catch (Exception)
        {
        }
    }

    private static int FreePort()
    {
        using var socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)socket.Client.LocalEndPoint!).Port;
    }

    private static string ServerDllPath()
    {
        var configured = Environment.GetEnvironmentVariable("ANTRAX_SERVER_DLL");
        if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured))
        {
            return configured;
        }

        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var built = Path.Combine(directory.FullName, "src", "Antrax.Server", "bin", "Debug", "net10.0", "Antrax.Server.dll");
            if (File.Exists(built))
            {
                return built;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException("Build the server before the fingerprint lobby test.");
    }
}
