namespace Antrax.Cli;

internal static class HarnessEarlyChecks
{
    public static int Check(ParsedArgs args)
    {
        var runtime = new HarnessRuntime(args, clearJoinCode: true);
        var log = new LogFile(runtime.LogDir, "check.log");
        log.WriteHeader("Antrax harness check");
        try
        {
            runtime.Prepare(log, installTools: true);
            HarnessRuntime.BuildPlayable(log);
            runtime.StartServer(log);
            var client = ProcessRunner.Run(
                runtime.GodotPath(),
                ["--headless", "--path", RepoPaths.Combine("client")],
                environment: runtime.ClientEnvForDefault(),
                timeoutSeconds: 60,
                stdoutPath: runtime.LogPath("client.log"));
            if (client.ExitCode != 0 || !TextScan.Contains(runtime.LogPath("client.log"), "HARNESS_OK"))
            {
                HarnessRuntime.FailClient(log, $"Client round-trip failed (exit {client.ExitCode}). See {runtime.LogPath("client.log")}", runtime.LogPath("client.log"));
            }

            Console.WriteLine("Client round-trip succeeded");
            Console.WriteLine("Client log: " + runtime.LogPath("client.log"));
            HarnessRuntime.RequireFileMarker(log, runtime.LogPath("server.log"), "JOIN_ACK", "Server log is missing JOIN_ACK");
            HarnessRuntime.RequireFileMarker(log, runtime.LogPath("server.log"), "PONG", "Server log is missing PONG");
            HarnessRuntime.RequireFileMarker(log, runtime.LogPath("client.log"), "HARNESS_OK", "Client log is missing HARNESS_OK");
            log.Tee("HARNESS_CHECK_OK");
            log.Tee("finished_utc=" + LogFile.UtcNow());
            log.Tee("logs=" + runtime.LogDir);
            return 0;
        }
        finally
        {
            runtime.Cleanup();
        }
    }

    public static int Session(ParsedArgs args)
    {
        var runtime = new HarnessRuntime(args, clearJoinCode: true);
        var log = new LogFile(runtime.LogDir, "session-check.log");
        log.WriteHeader("Antrax two-player session check");
        var rendezvous = runtime.LogPath("session-rendezvous");
        try
        {
            log.Tee("Running existing one-client harness check");
            if (Check(args) != 0 || !TextScan.Contains(runtime.LogPath("check.log"), "HARNESS_CHECK_OK"))
            {
                throw new CliException("One-client check did not print HARNESS_CHECK_OK");
            }

            runtime.Prepare(log, installTools: true);
            HarnessRuntime.BuildPlayable(log);
            ResetDir(rendezvous);
            Directory.CreateDirectory(runtime.LogPath("godot-data-a"));
            Directory.CreateDirectory(runtime.LogPath("godot-data-b"));
            runtime.StartServer(log);

            var clientA = runtime.StartGodot(runtime.LogPath("client-a.log"), SessionEnv("a", "harness-client-a", rendezvous, runtime.LogPath("godot-data-a")));
            var clientB = runtime.StartGodot(runtime.LogPath("client-b.log"), SessionEnv("b", "harness-client-b", rendezvous, runtime.LogPath("godot-data-b")));
            var statusA = HarnessRuntime.WaitClient(clientA, 90);
            File.WriteAllText(Path.Combine(rendezvous, "a.left"), string.Empty);
            var statusB = HarnessRuntime.WaitClient(clientB, 90);

            if (statusA != 0 || !TextScan.Contains(runtime.LogPath("client-a.log"), "HARNESS_SESSION_OK"))
            {
                HarnessRuntime.FailClient(log, $"Client A session run failed (exit {statusA}). See {runtime.LogPath("client-a.log")}", runtime.LogPath("client-a.log"));
            }

            if (statusB != 0 || !TextScan.Contains(runtime.LogPath("client-b.log"), "HARNESS_SESSION_OK"))
            {
                HarnessRuntime.FailClient(log, $"Client B session run failed (exit {statusB}). See {runtime.LogPath("client-b.log")}", runtime.LogPath("client-b.log"));
            }

            var playerA = TextScan.FirstValue(Path.Combine(rendezvous, "a.joined"), "playerId=");
            var playerB = TextScan.FirstValue(Path.Combine(rendezvous, "b.joined"), "playerId=");
            if (string.IsNullOrEmpty(playerA) || string.IsNullOrEmpty(playerB))
            {
                throw new CliException("Missing playerId in session rendezvous files");
            }

            if (playerA == playerB)
            {
                throw new CliException("Both clients received the same playerId=" + playerA);
            }

            Require(log, runtime.LogPath("server.log"), $"JOIN_ACK playerId={playerA} name=harness-client-a", "Server log is missing JOIN_ACK for client A");
            Require(log, runtime.LogPath("server.log"), $"JOIN_ACK playerId={playerB} name=harness-client-b", "Server log is missing JOIN_ACK for client B");
            Require(log, runtime.LogPath("server.log"), $"PONG playerId={playerA} id=harness-a-1", "Server log is missing first PONG for client A");
            Require(log, runtime.LogPath("server.log"), $"PONG playerId={playerB} id=harness-b-1", "Server log is missing first PONG for client B");
            Require(log, runtime.LogPath("server.log"), $"SESSION_STATE playerId={playerA} count=2", "Server log is missing two-player SESSION_STATE for client A");
            Require(log, runtime.LogPath("server.log"), $"SESSION_STATE playerId={playerB} count=2", "Server log is missing two-player SESSION_STATE for client B");
            Require(log, runtime.LogPath("server.log"), $"CLIENT_DISCONNECTED playerId={playerA}", "Server log is missing client A disconnect");
            Require(log, runtime.LogPath("server.log"), $"PONG playerId={playerB} id=harness-b-2", "Server log is missing post-disconnect PONG for client B");
            Require(log, runtime.LogPath("client-a.log"), "CLIENT_SESSION_STATE count=2", "Client A log is missing the shared two-player session view");
            Require(log, runtime.LogPath("client-b.log"), "CLIENT_SESSION_STATE count=2", "Client B log is missing the shared two-player session view");
            Require(log, runtime.LogPath("client-b.log"), "CLIENT_PONG id=harness-b-2", "Client B log is missing ping/pong after client A disconnected");

            log.Tee("HARNESS_SESSION_CHECK_OK");
            log.Tee("player_a=" + playerA);
            log.Tee("player_b=" + playerB);
            log.Tee("finished_utc=" + LogFile.UtcNow());
            log.Tee("logs=" + runtime.LogDir);
            return 0;
        }
        finally
        {
            runtime.Cleanup();
        }
    }

    public static int Roster(ParsedArgs args)
    {
        var runtime = new HarnessRuntime(args, clearJoinCode: true);
        var log = new LogFile(runtime.LogDir, "roster-check.log");
        log.WriteHeader("Antrax six-client roster session check");
        var rendezvous = runtime.LogPath("roster-rendezvous");
        try
        {
            log.Tee("Running existing two-player session check");
            if (Session(args) != 0)
            {
                throw new CliException("Two-player session check failed");
            }

            Require(log, runtime.LogPath("check.log"), "HARNESS_CHECK_OK", "One-client check did not print HARNESS_CHECK_OK");
            Require(log, runtime.LogPath("session-check.log"), "HARNESS_SESSION_CHECK_OK", "Two-player session check did not print HARNESS_SESSION_CHECK_OK");

            runtime.Prepare(log, installTools: true);
            HarnessRuntime.BuildPlayable(log);
            ResetDir(rendezvous);
            runtime.StartServer(log);

            var processes = new ProcessHolder[6];
            for (var slot = 1; slot <= 6; slot++)
            {
                var data = runtime.LogPath("godot-data-roster-" + slot);
                Directory.CreateDirectory(data);
                processes[slot - 1] = new ProcessHolder(runtime.StartGodot(
                    runtime.LogPath("client-roster-" + slot + ".log"),
                    new Dictionary<string, string?>
                    {
                        ["ANTRAX_HARNESS_MODE"] = "roster",
                        ["ANTRAX_HARNESS_ROLE"] = slot.ToString(),
                        ["ANTRAX_CLIENT_NAME"] = "harness-client-" + slot,
                        ["ANTRAX_RENDEZVOUS_DIR"] = rendezvous,
                        ["XDG_DATA_HOME"] = data,
                    }));
            }

            var statuses = new int[7];
            statuses[1] = HarnessRuntime.WaitClient(processes[0].Process, 150);
            File.WriteAllText(Path.Combine(rendezvous, "1.left"), string.Empty);
            for (var slot = 2; slot <= 6; slot++)
            {
                statuses[slot] = HarnessRuntime.WaitClient(processes[slot - 1].Process, 150);
            }

            for (var slot = 1; slot <= 6; slot++)
            {
                var clientLog = runtime.LogPath("client-roster-" + slot + ".log");
                if (statuses[slot] != 0 || !TextScan.Contains(clientLog, "HARNESS_ROSTER_OK"))
                {
                    HarnessRuntime.FailClient(log, $"Roster client {slot} failed (exit {statuses[slot]}). See {clientLog}", clientLog);
                }
            }

            var playerIds = new string[7];
            for (var slot = 1; slot <= 6; slot++)
            {
                var joined = Path.Combine(rendezvous, slot + ".joined");
                var playerId = TextScan.FirstValue(joined, "playerId=");
                var name = TextScan.FirstValue(joined, "name=");
                if (string.IsNullOrEmpty(playerId) || string.IsNullOrEmpty(name))
                {
                    throw new CliException($"Missing playerId or name in roster rendezvous file for client {slot}");
                }

                if (name != "harness-client-" + slot)
                {
                    throw new CliException($"Roster client {slot} joined with unexpected name={name}");
                }

                for (var other = 1; other < slot; other++)
                {
                    if (playerIds[other] == playerId)
                    {
                        throw new CliException($"Roster clients {other} and {slot} received the same playerId={playerId}");
                    }
                }

                playerIds[slot] = playerId;
            }

            for (var slot = 1; slot <= 6; slot++)
            {
                var playerId = playerIds[slot];
                var clientLog = runtime.LogPath("client-roster-" + slot + ".log");
                Require(log, runtime.LogPath("server.log"), $"JOIN_ACK playerId={playerId} name=harness-client-{slot}", $"Server log is missing JOIN_ACK for roster client {slot}");
                Require(log, runtime.LogPath("server.log"), $"PONG playerId={playerId} id=harness-{slot}-1", $"Server log is missing first PONG for roster client {slot}");
                Require(log, runtime.LogPath("server.log"), $"SESSION_STATE playerId={playerId} count=6", $"Server log is missing six-player SESSION_STATE for roster client {slot}");
                Require(log, clientLog, "CLIENT_SESSION_STATE count=6", $"Roster client {slot} log is missing the shared six-player session view");
                Require(log, clientLog, $"CLIENT_PONG id=harness-{slot}-1", $"Roster client {slot} log is missing first ping/pong");
            }

            Require(log, runtime.LogPath("server.log"), "CLIENT_DISCONNECTED playerId=" + playerIds[1], "Server log is missing roster client 1 disconnect");
            for (var slot = 2; slot <= 6; slot++)
            {
                var playerId = playerIds[slot];
                var clientLog = runtime.LogPath("client-roster-" + slot + ".log");
                Require(log, runtime.LogPath("server.log"), $"PONG playerId={playerId} id=harness-{slot}-2", $"Server log is missing post-disconnect PONG for roster client {slot}");
                Require(log, clientLog, $"CLIENT_PONG id=harness-{slot}-2", $"Roster client {slot} log is missing ping/pong after client 1 disconnected");
                Require(log, clientLog, "CLIENT_SESSION_STATE_AFTER_LEAVE count=5", $"Roster client {slot} session view after leave is not the remaining five joined clients");
            }

            var joinAckCount = TextScan.CountContains(runtime.LogPath("server.log"), "JOIN_ACK ");
            if (joinAckCount != 6)
            {
                throw new CliException($"Server log has {joinAckCount} JOIN_ACK lines; expected exactly 6 joined clients and no bot fill");
            }

            log.Tee("HARNESS_ROSTER_CHECK_OK");
            for (var slot = 1; slot <= 6; slot++)
            {
                log.Tee($"player_{slot}={playerIds[slot]}");
            }

            log.Tee("finished_utc=" + LogFile.UtcNow());
            log.Tee("logs=" + runtime.LogDir);
            return 0;
        }
        finally
        {
            runtime.Cleanup();
        }
    }

    internal static Dictionary<string, string?> SessionEnv(string role, string name, string rendezvous, string dataDir)
    {
        return new Dictionary<string, string?>
        {
            ["ANTRAX_HARNESS_MODE"] = "session",
            ["ANTRAX_HARNESS_ROLE"] = role,
            ["ANTRAX_CLIENT_NAME"] = name,
            ["ANTRAX_RENDEZVOUS_DIR"] = rendezvous,
            ["XDG_DATA_HOME"] = dataDir,
        };
    }

    internal static void ResetDir(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }

        Directory.CreateDirectory(path);
    }

    internal static void Require(LogFile log, string path, string marker, string message)
    {
        HarnessRuntime.RequireFileMarker(log, path, marker, message);
    }

    private sealed class ProcessHolder
    {
        public ProcessHolder(System.Diagnostics.Process process)
        {
            Process = process;
        }

        public System.Diagnostics.Process Process { get; }
    }
}
