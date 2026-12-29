using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Antrax.Cli;

internal static class HarnessLaterChecks
{
    public static int Combat(ParsedArgs args)
    {
        var runtime = new HarnessRuntime(args, clearJoinCode: true);
        var log = new LogFile(runtime.LogDir, "combat-check.log");
        log.WriteHeader("Antrax combat check");
        var clockScale = HarnessPhaseCheck.Scale(args, "combat-scale", "ANTRAX_HARNESS_COMBAT_SCALE", 4);
        try
        {
            log.Tee("Running existing arena check");
            if (HarnessArenaCheck.Run(args) != 0 || !TextScan.Contains(runtime.LogPath("arena-check.log"), "HARNESS_ARENA_CHECK_OK"))
            {
                throw new CliException("Arena check did not print HARNESS_ARENA_CHECK_OK");
            }

            runtime.Prepare(log, installTools: false);
            runtime.StartServer(log, clockScale: clockScale);
            var dataDir = runtime.LogPath("godot-data-combat");
            Directory.CreateDirectory(dataDir);
            var clientLog = runtime.LogPath("client-combat.log");
            var status = runtime.RunGodot(clientLog, 180, new Dictionary<string, string?>
            {
                ["ANTRAX_HARNESS_MODE"] = "combat",
                ["XDG_DATA_HOME"] = dataDir,
            });
            File.Copy(runtime.LogPath("server.log"), runtime.LogPath("server-combat.log"), overwrite: true);
            if (status != 0 || !TextScan.Contains(clientLog, "HARNESS_COMBAT_OK"))
            {
                HarnessRuntime.FailClient(log, $"Combat client failed (exit {status}). See {clientLog}", clientLog);
            }

            foreach (var marker in new[]
                     {
                         "CLIENT_COMBAT_CONTROL_REJECTED", "CLIENT_COMBAT_PICK", "CLIENT_COMBAT_SKILLS", "CLIENT_COMBAT_FALLBACK",
                         "CLIENT_COMBAT_LATE", "CLIENT_COMBAT_SPEED", "CLIENT_COMBAT_RANGE", "CLIENT_COMBAT_COVER",
                         "CLIENT_COMBAT_FRIENDLY_FIRE", "CLIENT_COMBAT_ATTACKS", "CLIENT_COMBAT_DEATH", "CLIENT_COMBAT_ELIMINATION",
                         "CLIENT_COMBAT_RESET", "CLIENT_COMBAT_DISCONNECT",
                     })
            {
                if (!TextScan.Contains(clientLog, marker))
                {
                    throw new CliException("Combat client did not print " + marker);
                }

                foreach (var line in File.ReadLines(clientLog))
                {
                    if (line.Contains(marker, StringComparison.Ordinal))
                    {
                        log.Tee(line);
                    }
                }
            }

            log.Tee("HARNESS_COMBAT_CHECK_OK");
            log.Tee("finished_utc=" + LogFile.UtcNow());
            log.Tee("logs=" + runtime.LogDir);
            return 0;
        }
        finally
        {
            runtime.Cleanup();
        }
    }

    public static int Bomb(ParsedArgs args)
    {
        var runtime = new HarnessRuntime(args, clearJoinCode: true);
        var log = new LogFile(runtime.LogDir, "bomb-check.log");
        log.WriteHeader("Antrax bomb check");
        var clockScale = HarnessPhaseCheck.Scale(args, "bomb-scale", "ANTRAX_HARNESS_BOMB_SCALE", 4);
        var timerScale = HarnessPhaseCheck.Scale(args, "bomb-timer-scale", "ANTRAX_HARNESS_BOMB_TIMER_SCALE", 10);
        try
        {
            log.Tee("Running existing combat check");
            if (Combat(args) != 0 || !TextScan.Contains(runtime.LogPath("combat-check.log"), "HARNESS_COMBAT_CHECK_OK"))
            {
                throw new CliException("Combat check did not print HARNESS_COMBAT_CHECK_OK");
            }

            runtime.Prepare(log, installTools: false);
            RunBombClient(runtime, log, "bomb", clockScale,
            [
                "CLIENT_BOMB_CONTROL_REJECTED", "CLIENT_BOMB_SPAWN", "CLIENT_BOMB_INPUT", "CLIENT_BOMB_THROW", "CLIENT_BOMB_PICKUP",
                "CLIENT_BOMB_PLANT_INTERRUPT", "CLIENT_BOMB_PLANT site=A", "CLIENT_BOMB_DEFUSE_INTERRUPT", "CLIENT_BOMB_DAMAGE",
                "CLIENT_BOMB_DEFUSE winner", "CLIENT_BOMB_DEATH_DROP", "CLIENT_BOMB_PLANT site=B", "CLIENT_BOMB_POST_PLANT_ELIMINATION",
                "CLIENT_BOMB_DISCONNECT_DROP", "CLIENT_BOMB_DEFUSER_DISCONNECT",
            ]);
            RunBombClient(runtime, log, "bomb-timer", timerScale,
            [
                "CLIENT_BOMB_PLANTED_CONTINUES", "CLIENT_BOMB_SECURE", "CLIENT_BOMB_TIMER",
            ]);

            log.Tee("HARNESS_BOMB_CHECK_OK");
            log.Tee("finished_utc=" + LogFile.UtcNow());
            log.Tee("logs=" + runtime.LogDir);
            return 0;
        }
        finally
        {
            runtime.Cleanup();
        }
    }

    public static int Match(ParsedArgs args)
    {
        var runtime = new HarnessRuntime(args, clearJoinCode: true);
        var log = new LogFile(runtime.LogDir, "match-check.log");
        log.WriteHeader("Antrax match check");
        var clockScale = HarnessPhaseCheck.Scale(args, "match-scale", "ANTRAX_HARNESS_MATCH_SCALE", 6);
        if (!Regex.IsMatch(clockScale, "^[1-8]$"))
        {
            throw new CliException($"Invalid --match-scale: {clockScale} (expected 1 to 8)");
        }

        try
        {
            log.Tee("Running existing bomb check");
            if (Bomb(args) != 0 || !TextScan.Contains(runtime.LogPath("bomb-check.log"), "HARNESS_BOMB_CHECK_OK"))
            {
                throw new CliException("Bomb check did not print HARNESS_BOMB_CHECK_OK");
            }

            runtime.Prepare(log, installTools: false);
            var started = DateTime.UtcNow;
            RunMatch(runtime, log, "1v1", 2, clockScale, []);
            RunMatch(runtime, log, "3v3", 6, clockScale,
            [
                "CLIENT_MATCH_HANDOFF",
                "CLIENT_MATCH_PARTIAL match=3v3 alive=2",
                "CLIENT_MATCH_PARTIAL match=3v3 alive=1",
                "CLIENT_MATCH_DROP",
            ]);
            log.Tee("MATCH_CHECK_SECONDS " + (int)(DateTime.UtcNow - started).TotalSeconds);
            log.Tee("HARNESS_MATCH_CHECK_OK");
            log.Tee("finished_utc=" + LogFile.UtcNow());
            log.Tee("logs=" + runtime.LogDir);
            return 0;
        }
        finally
        {
            runtime.Cleanup();
        }
    }

    public static int ClientLobby(ParsedArgs args)
    {
        var runtime = new HarnessRuntime(args, clearJoinCode: true);
        var log = new LogFile(runtime.LogDir, "client-lobby-check.log");
        log.WriteHeader("Antrax client lobby check");
        var clockScale = HarnessPhaseCheck.Scale(args, "test-scale", "ANTRAX_HARNESS_TEST_SCALE", 10);
        try
        {
            log.Tee("Running existing match check");
            if (Match(args) != 0 || !TextScan.Contains(runtime.LogPath("match-check.log"), "HARNESS_MATCH_CHECK_OK"))
            {
                throw new CliException("Match check did not print HARNESS_MATCH_CHECK_OK");
            }

            runtime.Prepare(log, installTools: true);
            HarnessRuntime.BuildPlayable(log);

            RefuseStart(runtime, log, "loopback-short", "127.0.0.1", "short");
            RefuseStart(runtime, log, "public-missing", "0.0.0.0", string.Empty);
            runtime.JoinCodeValue = null;

            runtime.StartServer(log);
            var mainLog = runtime.LogPath("client-client-lobby-main.log");
            RunLobbyClient(runtime, "main", mainLog, runtime.LogPath("godot-data-client-lobby-main"), null);
            RequireLobbyOk(runtime, log, "main", mainLog);
            foreach (var marker in new[]
                     {
                         "CLIENT_LOBBY_VALIDATION", "CLIENT_LOBBY_UNREACHABLE", "CLIENT_LOBBY_JOIN", "CLIENT_LOBBY_ROSTER",
                         "CLIENT_LOBBY_READY once=1", "CLIENT_LOBBY_UNREADY", "CLIENT_LOBBY_ODD", "CLIENT_LOBBY_OVERLAP",
                         "CLIENT_LOBBY_FIVE", "CLIENT_LOBBY_FULL", "CLIENT_LOBBY_RETRY",
                     })
            {
                RequireMarker(log, mainLog, marker);
            }

            var readyCount = TextScan.CountContains(runtime.LogPath("server.log"), "LOBBY_READY ");
            if (readyCount != 4)
            {
                throw new CliException($"Ready toggle sent {readyCount} ready changes; expected two ready and two unready changes");
            }

            File.Copy(runtime.LogPath("server.log"), runtime.LogPath("server-client-lobby-main.log"), overwrite: true);
            runtime.StopServer(log);

            runtime.StartServer(log, clockScale: clockScale);
            var matchLog = runtime.LogPath("client-client-lobby-match.log");
            RunLobbyClient(runtime, "match", matchLog, runtime.LogPath("godot-data-client-lobby-match"), null);
            RequireLobbyOk(runtime, log, "match", matchLog);
            RequireMarker(log, matchLog, "CLIENT_LOBBY_ARENA");
            RequireMarker(log, matchLog, "CLIENT_LOBBY_LATE");
            RequireMarker(log, matchLog, "CLIENT_LOBBY_RETURN");
            HarnessEarlyChecks.Require(log, runtime.LogPath("server.log"), "RETURN_LOBBY", "Match server log is missing RETURN_LOBBY");
            File.Copy(runtime.LogPath("server.log"), runtime.LogPath("server-client-lobby-match.log"), overwrite: true);
            runtime.StopServer(log);

            var dropDir = runtime.LogPath("client-lobby-drop-rendezvous");
            HarnessEarlyChecks.ResetDir(dropDir);
            runtime.StartServer(log);
            var dropLog = runtime.LogPath("client-client-lobby-drop.log");
            Directory.CreateDirectory(runtime.LogPath("godot-data-client-lobby-drop"));
            var drop = runtime.StartGodot(dropLog, new Dictionary<string, string?>
            {
                ["ANTRAX_HARNESS_MODE"] = "client-lobby",
                ["ANTRAX_HARNESS_ROLE"] = "drop",
                ["ANTRAX_RENDEZVOUS_DIR"] = dropDir,
                ["XDG_DATA_HOME"] = runtime.LogPath("godot-data-client-lobby-drop"),
            });
            if (!HarnessRuntime.WaitForLog(dropLog, "CLIENT_LOBBY_DROP_JOINED"))
            {
                HarnessRuntime.FailClient(log, "Drop client did not join", dropLog);
            }

            runtime.StopServer(log);
            File.WriteAllText(Path.Combine(dropDir, "server-stopped"), string.Empty);
            if (!HarnessRuntime.WaitForLog(dropLog, "CLIENT_LOBBY_LOST"))
            {
                HarnessRuntime.FailClient(log, "Drop client did not report a lost connection", dropLog);
            }

            runtime.StartServer(log);
            File.WriteAllText(Path.Combine(dropDir, "server-back"), string.Empty);
            var dropStatus = HarnessRuntime.WaitClient(drop, 90);
            if (dropStatus != 0)
            {
                HarnessRuntime.FailClient(log, $"Drop client failed (exit {dropStatus})", dropLog);
            }

            RequireLobbyOk(runtime, log, "drop", dropLog);
            RequireMarker(log, dropLog, "CLIENT_LOBBY_DROP_RETRY");
            runtime.StopServer(log);

            var joinCode = "lobby-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
            runtime.JoinCodeValue = joinCode;
            runtime.StartServer(log);
            if (TextScan.Contains(runtime.LogPath("server.log"), joinCode))
            {
                throw new CliException("Server log contained the join code");
            }

            var codeLog = runtime.LogPath("client-client-lobby-code.log");
            RunLobbyClient(runtime, "code", codeLog, runtime.LogPath("godot-data-client-lobby-code"), joinCode);
            RequireLobbyOk(runtime, log, "code", codeLog);
            RequireMarker(log, codeLog, "CLIENT_LOBBY_CODE_MISSING");
            RequireMarker(log, codeLog, "CLIENT_LOBBY_CODE_WRONG");
            RequireMarker(log, codeLog, "CLIENT_LOBBY_CODE_OK");
            RequireMarker(log, codeLog, "CLIENT_LOBBY_CODE_FIELD_REFUSED");
            if (TextScan.Contains(runtime.LogPath("server.log"), joinCode) || TextScan.Contains(codeLog, joinCode))
            {
                throw new CliException("Join code leaked into a client-lobby log");
            }

            if (!TextScan.Matches(runtime.LogPath("server.log"), "JOIN_REFUSED .* reason=join-code"))
            {
                throw new CliException("Server log is missing a join-code refusal");
            }

            File.Copy(runtime.LogPath("server.log"), runtime.LogPath("server-client-lobby-code.log"), overwrite: true);
            runtime.JoinCodeValue = null;
            runtime.StopServer(log);

            log.Tee("HARNESS_CLIENT_LOBBY_CHECK_OK");
            log.Tee("finished_utc=" + LogFile.UtcNow());
            log.Tee("logs=" + runtime.LogDir);
            return 0;
        }
        finally
        {
            runtime.Cleanup();
        }
    }

    public static int MatchHud(ParsedArgs args)
    {
        var runtime = new HarnessRuntime(args, clearJoinCode: true);
        var log = new LogFile(runtime.LogDir, "match-hud-check.log");
        log.WriteHeader("Antrax match HUD check");
        var clockScale = HarnessPhaseCheck.Scale(args, "hud-scale", "ANTRAX_HARNESS_HUD_SCALE", 10);
        if (!int.TryParse(clockScale, NumberStyles.Integer, CultureInfo.InvariantCulture, out var hud) || hud < 1 || hud > 20)
        {
            throw new CliException($"Invalid --hud-scale: {clockScale} (expected 1 to 20)");
        }

        try
        {
            log.Tee("Running existing client lobby check");
            if (ClientLobby(args) != 0 || !TextScan.Contains(runtime.LogPath("client-lobby-check.log"), "HARNESS_CLIENT_LOBBY_CHECK_OK"))
            {
                throw new CliException("Client lobby check did not print HARNESS_CLIENT_LOBBY_CHECK_OK");
            }

            runtime.Prepare(log, installTools: false);
            runtime.StartServer(log, clockScale: clockScale);
            var clientLog = runtime.LogPath("client-match-hud.log");
            var dataDir = runtime.LogPath("godot-data-match-hud");
            Directory.CreateDirectory(dataDir);
            var status = runtime.RunGodot(clientLog, 240, new Dictionary<string, string?>
            {
                ["ANTRAX_HARNESS_MODE"] = "match-hud",
                ["ANTRAX_HARNESS_HUD_SCALE"] = clockScale,
                ["XDG_DATA_HOME"] = dataDir,
            });
            File.Copy(runtime.LogPath("server.log"), runtime.LogPath("server-match-hud.log"), overwrite: true);
            runtime.StopServer();
            if (status != 0 || !TextScan.ContainsExactLine(clientLog, "HARNESS_MATCH_HUD_OK"))
            {
                HarnessRuntime.FailClient(log, $"Match HUD client failed (exit {status}). See {clientLog}", clientLog);
            }

            foreach (var marker in new[]
                     {
                         "CLIENT_HUD_MAPPING", "CLIENT_HUD_START", "CLIENT_HUD_LIVE", "CLIENT_HUD_TEAMS", "CLIENT_HUD_LATE",
                         "CLIENT_HUD_REFUSE", "CLIENT_HUD_SECURE", "CLIENT_HUD_ROUND_END", "CLIENT_HUD_RETURN_BODY",
                         "CLIENT_HUD_DEAD", "CLIENT_HUD_SWAP", "CLIENT_HUD_MATCH_END",
                     })
            {
                if (!TextScan.Contains(clientLog, marker))
                {
                    throw new CliException("Match HUD client did not print " + marker);
                }

                foreach (var line in File.ReadLines(clientLog))
                {
                    if (line.Contains(marker, StringComparison.Ordinal))
                    {
                        log.Tee(line);
                    }
                }
            }

            if (clockScale != "1" && !TextScan.ContainsExactLine(runtime.LogPath("server-match-hud.log"), $"HARNESS_CLOCK phaseScale={clockScale} idleScale=1"))
            {
                throw new CliException("HUD server did not print the clock scale");
            }

            log.Tee("HARNESS_MATCH_HUD_CHECK_OK");
            log.Tee("finished_utc=" + LogFile.UtcNow());
            log.Tee("logs=" + runtime.LogDir);
            return 0;
        }
        finally
        {
            runtime.Cleanup();
        }
    }

    public static int AllChecks(ParsedArgs args)
    {
        var logDir = CliDefaults.HarnessLogDir(args);
        Directory.CreateDirectory(logDir);
        var checks = new (string File, string Marker)[]
        {
            ("check.log", "HARNESS_CHECK_OK"),
            ("session-check.log", "HARNESS_SESSION_CHECK_OK"),
            ("roster-check.log", "HARNESS_ROSTER_CHECK_OK"),
            ("lobby-check.log", "HARNESS_LOBBY_CHECK_OK"),
            ("phase-check.log", "HARNESS_PHASE_CHECK_OK"),
            ("arena-check.log", "HARNESS_ARENA_CHECK_OK"),
            ("combat-check.log", "HARNESS_COMBAT_CHECK_OK"),
            ("bomb-check.log", "HARNESS_BOMB_CHECK_OK"),
            ("match-check.log", "HARNESS_MATCH_CHECK_OK"),
            ("client-lobby-check.log", "HARNESS_CLIENT_LOBBY_CHECK_OK"),
            ("match-hud-check.log", "HARNESS_MATCH_HUD_CHECK_OK"),
        };
        foreach (var check in checks)
        {
            var path = Path.Combine(logDir, check.File);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }

        var code = MatchHud(args);
        if (code != 0)
        {
            return code;
        }

        foreach (var check in checks)
        {
            var path = Path.Combine(logDir, check.File);
            if (!TextScan.ContainsExactLine(path, check.Marker))
            {
                Console.Error.WriteLine(check.File + " is missing " + check.Marker);
                return 1;
            }

            Console.WriteLine("covered " + check.Marker);
        }

        Console.WriteLine("HARNESS_ALL_CHECKS_OK");
        return 0;
    }

    private static void RunBombClient(HarnessRuntime runtime, LogFile log, string mode, string scale, string[] markers)
    {
        runtime.StartServer(log, clockScale: scale);
        var clientLog = runtime.LogPath("client-" + mode + ".log");
        var dataDir = runtime.LogPath("godot-data-" + mode);
        Directory.CreateDirectory(dataDir);
        var status = runtime.RunGodot(clientLog, 270, new Dictionary<string, string?>
        {
            ["ANTRAX_HARNESS_MODE"] = mode,
            ["ANTRAX_HARNESS_BOMB_SCALE"] = scale,
            ["XDG_DATA_HOME"] = dataDir,
        });
        File.Copy(runtime.LogPath("server.log"), runtime.LogPath("server-" + mode + ".log"), overwrite: true);
        runtime.StopServer();
        if (status != 0 || !TextScan.Contains(clientLog, "HARNESS_BOMB_OK"))
        {
            HarnessRuntime.FailClient(log, $"Bomb client {mode} failed (exit {status}). See {clientLog}", clientLog);
        }

        foreach (var marker in markers)
        {
            if (!TextScan.Contains(clientLog, marker))
            {
                throw new CliException($"Bomb client {mode} did not print {marker}");
            }

            foreach (var line in File.ReadLines(clientLog))
            {
                if (line.Contains(marker, StringComparison.Ordinal))
                {
                    log.Tee(line);
                }
            }
        }
    }

    private static void RunMatch(HarnessRuntime runtime, LogFile log, string label, int players, string clockScale, string[] extra)
    {
        var mode = "match-" + label;
        var clientLog = runtime.LogPath("client-" + mode + ".log");
        var serverLog = runtime.LogPath("server-" + mode + ".log");
        var dataDir = runtime.LogPath("godot-data-" + mode);
        Directory.CreateDirectory(dataDir);
        var started = DateTime.UtcNow;
        runtime.StartServer(log, clockScale: clockScale);
        var scale = int.Parse(clockScale, CultureInfo.InvariantCulture);
        var status = runtime.RunGodot(clientLog, 180 + (300 / scale), new Dictionary<string, string?>
        {
            ["ANTRAX_HARNESS_MODE"] = mode,
            ["ANTRAX_HARNESS_MATCH_SCALE"] = clockScale,
            ["XDG_DATA_HOME"] = dataDir,
        });
        File.Copy(runtime.LogPath("server.log"), serverLog, overwrite: true);
        runtime.StopServer();
        if (status != 0 || !TextScan.ContainsExactLine(clientLog, "HARNESS_MATCH_OK"))
        {
            TextScan.Dump(clientLog);
            throw new CliException($"Match client {mode} failed (exit {status}). See {clientLog} and {serverLog}");
        }

        var markers = new List<string>
        {
            "CLIENT_MATCH_LOBBY",
            "CLIENT_MATCH_CONTROL_REJECTED",
            "CLIENT_MATCH_START",
            "CLIENT_MATCH_PICKS",
            $"CLIENT_MATCH_PLANT match={label} round=1 site=A",
            $"CLIENT_MATCH_ROUND match={label} round=1 winner=conquer cause=objective score=1-0",
            $"CLIENT_MATCH_ROUND match={label} round=2 winner=conquer cause=elimination score=2-0",
            $"CLIENT_MATCH_SWAP match={label} round=3 score=0-2",
            $"CLIENT_MATCH_PLANT match={label} round=3 site=B",
            $"CLIENT_MATCH_END match={label} round=3 winner=protect cause=objective score=0-3",
            "CLIENT_MATCH_RETURN_LOBBY",
            "CLIENT_MATCH_REMATCH",
        };
        markers.AddRange(extra);
        foreach (var marker in markers)
        {
            if (!TextScan.Contains(clientLog, marker))
            {
                throw new CliException($"Match client {mode} did not print {marker}");
            }

            foreach (var line in File.ReadLines(clientLog))
            {
                if (line.Contains(marker, StringComparison.Ordinal))
                {
                    log.Tee(line);
                }
            }
        }

        if (clockScale != "1")
        {
            RequireExact(serverLog, $"HARNESS_CLOCK phaseScale={clockScale} idleScale=1");
        }

        RequireExact(serverLog, "PHASE phase=round_live round=2 canFight=True conquerScore=1 protectScore=0 winner=conquer cause=objective");
        RequireExact(serverLog, "PHASE phase=round_live round=3 canFight=True conquerScore=0 protectScore=2 winner=conquer cause=elimination");
        RequireExact(serverLog, "PHASE phase=match_end round=3 canFight=False conquerScore=0 protectScore=3 winner=protect cause=objective");
        RequireExact(serverLog, "MATCH_END conquerScore=0 protectScore=3");
        RequireExact(serverLog, "RETURN_LOBBY");
        RequireExact(serverLog, "PHASE phase=return_to_lobby round=3 canFight=False conquerScore=0 protectScore=3 winner=protect cause=objective");
        if (TextScan.Matches(serverLog, @"^PHASE phase=[a-z_]+ round=([4-9]|[1-9][0-9]+)"))
        {
            throw new CliException(serverLog + " shows a round after match end");
        }

        if (File.ReadLines(serverLog).Any(line => line.StartsWith("IDLE_TIMEOUT", StringComparison.Ordinal)))
        {
            throw new CliException(serverLog + " shows an idle timeout");
        }

        var half = players / 2;
        var starts = TextScan.CountExact(serverLog, $"MATCH_START count={players} conquer={half} protect={half}");
        if (starts != 2)
        {
            throw new CliException($"{serverLog} shows {starts} even match starts, expected 2");
        }

        log.Tee($"MATCH_DURATION match={label} seconds={(int)(DateTime.UtcNow - started).TotalSeconds}");
    }

    private static void RefuseStart(HarnessRuntime runtime, LogFile log, string label, string host, string joinCode)
    {
        var refuseLog = runtime.LogPath("server-client-lobby-" + label + ".log");
        var env = new Dictionary<string, string?>
        {
            ["ANTRAX_HOST"] = host,
            ["ANTRAX_PORT"] = runtime.PortText,
            ["ANTRAX_JOIN_CODE"] = joinCode,
        };
        var result = ProcessRunner.Run(
            "dotnet",
            ["run", "--project", RepoPaths.Combine("src", "Antrax.Server", "Antrax.Server.csproj"), "-c", "Debug", "--no-build"],
            environment: env,
            timeoutSeconds: 8,
            stdoutPath: refuseLog);
        if (result.ExitCode == 0 || TextScan.Contains(refuseLog, "SERVER_READY"))
        {
            TextScan.Dump(refuseLog);
            throw new CliException("Server started for " + label);
        }

        if (label == "loopback-short" && TextScan.Contains(refuseLog, "ANTRAX_JOIN_CODE=short"))
        {
            throw new CliException("Server start log for loopback-short contained the join code");
        }

        log.Tee("CLIENT_LOBBY_REFUSE_START " + label);
    }

    private static void RunLobbyClient(HarnessRuntime runtime, string role, string clientLog, string dataDir, string? joinCode)
    {
        Directory.CreateDirectory(dataDir);
        runtime.JoinCodeValue = joinCode;
        runtime.RunGodot(clientLog, 180, new Dictionary<string, string?>
        {
            ["ANTRAX_HARNESS_MODE"] = "client-lobby",
            ["ANTRAX_HARNESS_ROLE"] = role,
            ["XDG_DATA_HOME"] = dataDir,
        });
    }

    private static void RequireLobbyOk(HarnessRuntime runtime, LogFile log, string label, string clientLog)
    {
        if (!TextScan.Contains(clientLog, "HARNESS_CLIENT_LOBBY_OK"))
        {
            HarnessRuntime.FailClient(log, $"Client lobby {label} did not print HARNESS_CLIENT_LOBBY_OK", clientLog);
        }
    }

    private static void RequireMarker(LogFile log, string clientLog, string marker)
    {
        if (!TextScan.Contains(clientLog, marker))
        {
            throw new CliException(clientLog + " is missing " + marker);
        }

        log.Append(marker);
    }

    private static void RequireExact(string path, string line)
    {
        if (!TextScan.ContainsExactLine(path, line))
        {
            throw new CliException(path + " is missing: " + line);
        }
    }
}
