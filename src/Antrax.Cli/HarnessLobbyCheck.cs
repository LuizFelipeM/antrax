using System.Diagnostics;
using System.Globalization;

namespace Antrax.Cli;

internal static class HarnessLobbyCheck
{
    public static int Run(ParsedArgs args)
    {
        var runtime = new HarnessRuntime(args, clearJoinCode: true);
        var log = new LogFile(runtime.LogDir, "lobby-check.log");
        log.WriteHeader("Antrax lobby check");
        try
        {
            log.Tee("Running existing six-client roster check");
            if (HarnessEarlyChecks.Roster(args) != 0)
            {
                throw new CliException("Six-client roster check failed");
            }

            HarnessEarlyChecks.Require(log, runtime.LogPath("check.log"), "HARNESS_CHECK_OK", "One-client check did not print HARNESS_CHECK_OK");
            HarnessEarlyChecks.Require(log, runtime.LogPath("session-check.log"), "HARNESS_SESSION_CHECK_OK", "Two-player session check did not print HARNESS_SESSION_CHECK_OK");
            HarnessEarlyChecks.Require(log, runtime.LogPath("roster-check.log"), "HARNESS_ROSTER_CHECK_OK", "Six-client roster check did not print HARNESS_ROSTER_CHECK_OK");

            runtime.Prepare(log, installTools: true);
            HarnessRuntime.BuildPlayable(log);

            string? sideA = null;
            string? sideB = null;

            RunEvenStart(runtime, log, out sideA, out sideB);
            RunOddStay(runtime, log, "odd", 3, "client-lobby-odd-", "harness-lobby-odd-", "Odd lobby client", "Odd player count started a match", "server-lobby-odd.log");
            RunOddStay(runtime, log, "odd5", 5, "client-lobby-odd5-", "harness-lobby-odd5-", "Five-player lobby client", "Five-player lobby started a match", "server-lobby-odd5.log");
            RunEvenStartPhase(runtime, log, "quad", 4, 2);
            RunEvenStartPhase(runtime, log, "hex", 6, 3);
            RunCap(runtime, log);
            RunLate(runtime, log);
            RunDropStart(runtime, log);
            RunDrop(runtime, log);

            log.Tee("HARNESS_LOBBY_CHECK_OK");
            log.Tee("start_side_a=" + sideA);
            log.Tee("start_side_b=" + sideB);
            log.Tee("finished_utc=" + LogFile.UtcNow());
            log.Tee("logs=" + runtime.LogDir);
            return 0;
        }
        finally
        {
            runtime.Cleanup();
        }
    }

    private static void RunEvenStart(HarnessRuntime runtime, LogFile log, out string sideA, out string sideB)
    {
        DeleteMatching(runtime.LogDir, "client-lobby-*.log");
        var rendezvous = runtime.LogPath("lobby-start-rendezvous");
        HarnessEarlyChecks.ResetDir(rendezvous);
        runtime.StartServer(log);
        runtime.WaitForServerOrFail(log, "Lobby");

        var a = StartLobby(runtime, "start-a", "harness-lobby-a", rendezvous, runtime.LogPath("godot-data-lobby-a"), runtime.LogPath("client-lobby-a.log"));
        var b = StartLobby(runtime, "start-b", "harness-lobby-b", rendezvous, runtime.LogPath("godot-data-lobby-b"), runtime.LogPath("client-lobby-b.log"));
        var statusA = HarnessRuntime.WaitClient(a, 150);
        var statusB = HarnessRuntime.WaitClient(b, 150);
        RequireOk(runtime, log, "start-a", statusA, runtime.LogPath("client-lobby-a.log"));
        RequireOk(runtime, log, "start-b", statusB, runtime.LogPath("client-lobby-b.log"));

        Require(log, runtime.LogPath("client-lobby-a.log"), "CLIENT_SIDE_REJECTED", "Start client A did not prove that a client cannot choose a side");
        Require(log, runtime.LogPath("client-lobby-a.log"), "CLIENT_UNREADY", "Start client A did not clear ready");
        Require(log, runtime.LogPath("client-lobby-b.log"), "CLIENT_SAW_PEER_CLEAR", "Start client B did not observe clear ready");
        if (!TextScan.Contains(runtime.LogPath("client-lobby-a.log"), "CLIENT_MATCH_START count=2") || !TextScan.Contains(runtime.LogPath("client-lobby-b.log"), "CLIENT_MATCH_START count=2"))
        {
            throw new CliException("Even-side start clients did not observe a 1v1 match start");
        }

        if (!TextScan.Contains(runtime.LogPath("client-lobby-a.log"), "assigned=false") || !TextScan.Contains(runtime.LogPath("client-lobby-b.log"), "assigned=false"))
        {
            throw new CliException("Lobby clients saw a side assignment before the match was about to start");
        }

        sideA = SideFromMatchStart(runtime.LogPath("client-lobby-a.log"));
        sideB = SideFromMatchStart(runtime.LogPath("client-lobby-b.log"));
        if (sideA is not ("conquer" or "protect"))
        {
            throw new CliException("Start client A received invalid side=" + sideA);
        }

        if (sideB is not ("conquer" or "protect"))
        {
            throw new CliException("Start client B received invalid side=" + sideB);
        }

        if (sideA == sideB)
        {
            throw new CliException("Even-side start assigned both players to " + sideA);
        }

        Require(log, runtime.LogPath("server.log"), "MATCH_START count=2 conquer=1 protect=1", "Server log is missing even-side MATCH_START");
        File.Copy(runtime.LogPath("server.log"), runtime.LogPath("server-lobby-start.log"), overwrite: true);
        runtime.StopServer(log);
    }

    private static void RunOddStay(HarnessRuntime runtime, LogFile log, string prefix, int count, string logPrefix, string namePrefix, string failLabel, string startedMatch, string serverCopy)
    {
        var rendezvous = runtime.LogPath("lobby-" + prefix + "-rendezvous");
        HarnessEarlyChecks.ResetDir(rendezvous);
        DeleteMatching(runtime.LogDir, logPrefix + "*.log");
        runtime.StartServer(log);
        runtime.WaitForServerOrFail(log, "Lobby");
        var processes = new Process[count];
        for (var slot = 1; slot <= count; slot++)
        {
            processes[slot - 1] = StartLobby(
                runtime,
                prefix + "-" + slot,
                namePrefix + slot,
                rendezvous,
                runtime.LogPath("godot-data-lobby-" + prefix + "-" + slot),
                runtime.LogPath(logPrefix + slot + ".log"));
        }

        for (var slot = 1; slot <= count; slot++)
        {
            if (!HarnessRuntime.WaitForLog(runtime.LogPath(logPrefix + slot + ".log"), $"CLIENT_ODD_STAY count={count} phase=lobby"))
            {
                HarnessRuntime.FailClient(log, $"{failLabel} {slot} did not stay in the lobby", runtime.LogPath(logPrefix + slot + ".log"));
            }
        }

        if (TextScan.Contains(runtime.LogPath("server.log"), "MATCH_START"))
        {
            throw new CliException(startedMatch);
        }

        File.WriteAllText(Path.Combine(rendezvous, "release"), string.Empty);
        for (var slot = 1; slot <= count; slot++)
        {
            var status = HarnessRuntime.WaitClient(processes[slot - 1], 150);
            RequireOk(runtime, log, prefix + "-" + slot, status, runtime.LogPath(logPrefix + slot + ".log"));
        }

        File.Copy(runtime.LogPath("server.log"), runtime.LogPath(serverCopy), overwrite: true);
        runtime.StopServer(log);
    }

    private static void RunEvenStartPhase(HarnessRuntime runtime, LogFile log, string prefix, int count, int half)
    {
        var rendezvous = runtime.LogPath("lobby-" + prefix + "-rendezvous");
        HarnessEarlyChecks.ResetDir(rendezvous);
        DeleteMatching(runtime.LogDir, "client-lobby-" + prefix + "-*.log");
        runtime.StartServer(log);
        runtime.WaitForServerOrFail(log, "Lobby");
        var processes = new Process[count];
        for (var slot = 1; slot <= count; slot++)
        {
            processes[slot - 1] = StartLobby(
                runtime,
                prefix + "-" + slot,
                "harness-lobby-" + prefix + "-" + slot,
                rendezvous,
                runtime.LogPath("godot-data-lobby-" + prefix + "-" + slot),
                runtime.LogPath("client-lobby-" + prefix + "-" + slot + ".log"));
        }

        for (var slot = 1; slot <= count; slot++)
        {
            var clientLog = runtime.LogPath("client-lobby-" + prefix + "-" + slot + ".log");
            var status = HarnessRuntime.WaitClient(processes[slot - 1], 150);
            RequireOk(runtime, log, prefix + "-" + slot, status, clientLog);
            Require(log, clientLog, $"CLIENT_LOBBY_STATE phase=lobby count={count} assigned=false", $"{count}-player start client {slot} saw a side assignment before the match was about to start");
            Require(log, clientLog, $"CLIENT_MATCH_START count={count}", $"{count}-player start client {slot} did not observe a match start");
        }

        var conquer = 0;
        var protect = 0;
        for (var slot = 1; slot <= count; slot++)
        {
            var side = SideFromMatchStart(runtime.LogPath("client-lobby-" + prefix + "-" + slot + ".log"));
            if (side == "conquer")
            {
                conquer++;
            }
            else if (side == "protect")
            {
                protect++;
            }
            else
            {
                throw new CliException($"{count}-player start client {slot} received invalid side={side}");
            }
        }

        if (conquer != half || protect != half)
        {
            throw new CliException($"{count}-player start assigned conquer={conquer} protect={protect}; expected {half}v{half}");
        }

        Require(log, runtime.LogPath("server.log"), $"MATCH_START count={count} conquer={half} protect={half}", $"Server log is missing {count}-player MATCH_START");
        File.Copy(runtime.LogPath("server.log"), runtime.LogPath("server-lobby-" + prefix + ".log"), overwrite: true);
        runtime.StopServer(log);
    }

    private static void RunCap(HarnessRuntime runtime, LogFile log)
    {
        var rendezvous = runtime.LogPath("lobby-cap-rendezvous");
        HarnessEarlyChecks.ResetDir(rendezvous);
        DeleteMatching(runtime.LogDir, "client-lobby-cap-*.log");
        runtime.StartServer(log);
        runtime.WaitForServerOrFail(log, "Lobby");
        var processes = new Process[7];
        for (var slot = 1; slot <= 6; slot++)
        {
            processes[slot - 1] = StartLobby(runtime, "cap-" + slot, "harness-lobby-cap-" + slot, rendezvous, runtime.LogPath("godot-data-lobby-cap-" + slot), runtime.LogPath("client-lobby-cap-" + slot + ".log"));
        }

        processes[6] = StartLobby(runtime, "cap-7", "harness-lobby-cap-7", rendezvous, runtime.LogPath("godot-data-lobby-cap-7"), runtime.LogPath("client-lobby-cap-7.log"));
        if (!HarnessRuntime.WaitForLog(runtime.LogPath("client-lobby-cap-7.log"), "CLIENT_JOIN_REFUSED"))
        {
            HarnessRuntime.FailClient(log, "Seventh lobby client was not refused", runtime.LogPath("client-lobby-cap-7.log"));
        }

        Require(log, runtime.LogPath("server.log"), "JOIN_REFUSED", "Server log is missing JOIN_REFUSED for the seventh join");
        var joinAckCount = TextScan.CountContains(runtime.LogPath("server.log"), "JOIN_ACK ");
        if (joinAckCount != 6)
        {
            throw new CliException($"Full lobby server log has {joinAckCount} JOIN_ACK lines; expected exactly 6");
        }

        for (var slot = 1; slot <= 6; slot++)
        {
            if (!HarnessRuntime.WaitForLog(runtime.LogPath("client-lobby-cap-" + slot + ".log"), "CLIENT_FULL_LOBBY_HELD count=6"))
            {
                HarnessRuntime.FailClient(log, $"Full lobby client {slot} did not keep a six-player lobby after the seventh join", runtime.LogPath("client-lobby-cap-" + slot + ".log"));
            }
        }

        File.WriteAllText(Path.Combine(rendezvous, "release"), string.Empty);
        for (var slot = 1; slot <= 7; slot++)
        {
            var status = HarnessRuntime.WaitClient(processes[slot - 1], 150);
            RequireOk(runtime, log, "cap-" + slot, status, runtime.LogPath("client-lobby-cap-" + slot + ".log"));
        }

        File.Copy(runtime.LogPath("server.log"), runtime.LogPath("server-lobby-cap.log"), overwrite: true);
        runtime.StopServer(log);
    }

    private static void RunLate(HarnessRuntime runtime, LogFile log)
    {
        var rendezvous = runtime.LogPath("lobby-late-rendezvous");
        HarnessEarlyChecks.ResetDir(rendezvous);
        DeleteMatching(runtime.LogDir, "client-lobby-hold-*.log");
        DeleteMatching(runtime.LogDir, "client-lobby-late-*.log");
        runtime.StartServer(log);
        runtime.WaitForServerOrFail(log, "Lobby");
        var processes = new List<Process>
        {
            StartLobby(runtime, "hold-a", "harness-lobby-hold-a", rendezvous, runtime.LogPath("godot-data-lobby-hold-a"), runtime.LogPath("client-lobby-hold-a.log")),
            StartLobby(runtime, "hold-b", "harness-lobby-hold-b", rendezvous, runtime.LogPath("godot-data-lobby-hold-b"), runtime.LogPath("client-lobby-hold-b.log")),
        };

        if (!HarnessRuntime.WaitForLog(runtime.LogPath("client-lobby-hold-a.log"), "CLIENT_MATCH_START count=2"))
        {
            HarnessRuntime.FailClient(log, "Late-join hold client A did not observe a 1v1 match start", runtime.LogPath("client-lobby-hold-a.log"));
        }

        if (!HarnessRuntime.WaitForLog(runtime.LogPath("client-lobby-hold-b.log"), "CLIENT_MATCH_START count=2"))
        {
            HarnessRuntime.FailClient(log, "Late-join hold client B did not observe a 1v1 match start", runtime.LogPath("client-lobby-hold-b.log"));
        }

        if (!HarnessRuntime.WaitForLog(runtime.LogPath("server.log"), "MATCH_START count=2 conquer=1 protect=1"))
        {
            throw new CliException("Late-join server log is missing even-side MATCH_START");
        }

        for (var slot = 1; slot <= 4; slot++)
        {
            processes.Add(StartLobby(runtime, "late-" + slot, "harness-lobby-late-" + slot, rendezvous, runtime.LogPath("godot-data-lobby-late-" + slot), runtime.LogPath("client-lobby-late-" + slot + ".log")));
        }

        for (var slot = 1; slot <= 4; slot++)
        {
            var clientLog = runtime.LogPath("client-lobby-late-" + slot + ".log");
            if (!HarnessRuntime.WaitForLog(clientLog, "CLIENT_LATE_JOIN"))
            {
                HarnessRuntime.FailClient(log, $"Late join client {slot} was not accepted after match start", clientLog);
            }

            var lateLine = File.ReadLines(clientLog).First(line => line.Contains("CLIENT_LATE_JOIN ", StringComparison.Ordinal));
            var lateSide = Field(lateLine, "side=");
            var lateConquer = Field(lateLine, "conquer=");
            var lateProtect = Field(lateLine, "protect=");
            if (lateSide is not ("conquer" or "protect"))
            {
                HarnessRuntime.FailClient(log, $"Late join client {slot} did not receive a side", clientLog);
            }

            if (string.IsNullOrEmpty(lateConquer) || string.IsNullOrEmpty(lateProtect))
            {
                HarnessRuntime.FailClient(log, $"Late join client {slot} did not report side counts", clientLog);
            }

            var conquer = int.Parse(lateConquer, CultureInfo.InvariantCulture);
            var protect = int.Parse(lateProtect, CultureInfo.InvariantCulture);
            if (Math.Abs(conquer - protect) > 1)
            {
                throw new CliException($"Late join client {slot} left sides conquer={conquer} protect={protect}; difference is greater than one");
            }

            var priorConquer = conquer;
            var priorProtect = protect;
            if (lateSide == "conquer")
            {
                priorConquer--;
            }
            else
            {
                priorProtect--;
            }

            if (priorConquer < priorProtect && lateSide != "conquer")
            {
                throw new CliException($"Late join client {slot} joined {lateSide} while conquer was smaller");
            }

            if (priorProtect < priorConquer && lateSide != "protect")
            {
                throw new CliException($"Late join client {slot} joined {lateSide} while protect was smaller");
            }
        }

        Require(log, runtime.LogPath("server.log"), "LATE_JOIN ", "Server log is missing LATE_JOIN after match start");
        var lateJoinCount = TextScan.CountContains(runtime.LogPath("server.log"), "LATE_JOIN ");
        if (lateJoinCount != 4)
        {
            throw new CliException($"Late-join server log has {lateJoinCount} LATE_JOIN lines; expected 4");
        }

        foreach (var line in File.ReadLines(runtime.LogPath("server.log")))
        {
            if (line.Contains("LATE_JOIN ", StringComparison.Ordinal) && !line.Contains("side=conquer", StringComparison.Ordinal) && !line.Contains("side=protect", StringComparison.Ordinal))
            {
                throw new CliException("A late join was accepted without a conquer or protect side");
            }
        }

        var firstLate = File.ReadLines(runtime.LogPath("server.log")).First(line => line.Contains("LATE_JOIN ", StringComparison.Ordinal));
        if (!firstLate.Contains("count=3", StringComparison.Ordinal))
        {
            throw new CliException("First late join after 1v1 did not produce a three-player started match");
        }

        if (!firstLate.Contains("conquer=2 protect=1", StringComparison.Ordinal) && !firstLate.Contains("conquer=1 protect=2", StringComparison.Ordinal))
        {
            throw new CliException("First late join after 1v1 was not 2v1");
        }

        foreach (var role in new[] { "hold-a", "hold-b" })
        {
            if (!HarnessRuntime.WaitForLog(runtime.LogPath("client-lobby-" + role + ".log"), "CLIENT_LATE_HOLD count=6 phase=started conquer=3 protect=3"))
            {
                HarnessRuntime.FailClient(log, $"Late-join hold client {role} did not observe a filled 3v3 roster", runtime.LogPath("client-lobby-" + role + ".log"));
            }
        }

        processes.Add(StartLobby(runtime, "late-7", "harness-lobby-late-7", rendezvous, runtime.LogPath("godot-data-lobby-late-7"), runtime.LogPath("client-lobby-late-7.log")));
        if (!HarnessRuntime.WaitForLog(runtime.LogPath("client-lobby-late-7.log"), "CLIENT_JOIN_REFUSED"))
        {
            HarnessRuntime.FailClient(log, "Seventh join after match start was not refused", runtime.LogPath("client-lobby-late-7.log"));
        }

        Require(log, runtime.LogPath("server.log"), "JOIN_REFUSED", "Server log is missing JOIN_REFUSED for the seventh join after match start");
        var joinAckCount = TextScan.CountContains(runtime.LogPath("server.log"), "JOIN_ACK ");
        if (joinAckCount != 6)
        {
            throw new CliException($"Late-join server log has {joinAckCount} JOIN_ACK lines; expected exactly 6");
        }

        foreach (var role in new[] { "hold-a", "hold-b" })
        {
            if (!HarnessRuntime.WaitForLog(runtime.LogPath("client-lobby-" + role + ".log"), "CLIENT_LATE_FULL_HELD count=6"))
            {
                HarnessRuntime.FailClient(log, $"Late-join hold client {role} did not keep six started players after the seventh join", runtime.LogPath("client-lobby-" + role + ".log"));
            }
        }

        for (var slot = 1; slot <= 4; slot++)
        {
            if (!HarnessRuntime.WaitForLog(runtime.LogPath("client-lobby-late-" + slot + ".log"), "CLIENT_LATE_JOIN_HELD"))
            {
                HarnessRuntime.FailClient(log, $"Late join client {slot} did not keep the six-player started roster after the seventh join", runtime.LogPath("client-lobby-late-" + slot + ".log"));
            }
        }

        File.WriteAllText(Path.Combine(rendezvous, "release"), string.Empty);
        foreach (var process in processes)
        {
            var status = HarnessRuntime.WaitClient(process, 150);
            if (status != 0)
            {
                throw new CliException($"Late-join lobby client failed (exit {status})");
            }
        }

        RequireOk(runtime, log, "hold-a", 0, runtime.LogPath("client-lobby-hold-a.log"));
        RequireOk(runtime, log, "hold-b", 0, runtime.LogPath("client-lobby-hold-b.log"));
        foreach (var slot in new[] { 1, 2, 3, 4, 7 })
        {
            RequireOk(runtime, log, "late-" + slot, 0, runtime.LogPath("client-lobby-late-" + slot + ".log"));
        }

        File.Copy(runtime.LogPath("server.log"), runtime.LogPath("server-lobby-late.log"), overwrite: true);
        runtime.StopServer(log);
    }

    private static void RunDropStart(HarnessRuntime runtime, LogFile log)
    {
        var rendezvous = runtime.LogPath("lobby-dropstart-rendezvous");
        HarnessEarlyChecks.ResetDir(rendezvous);
        DeleteMatching(runtime.LogDir, "client-lobby-dropstart-*.log");
        runtime.StartServer(log);
        runtime.WaitForServerOrFail(log, "Lobby");
        var a = StartLobby(runtime, "dropstart-a", "harness-lobby-dropstart-a", rendezvous, runtime.LogPath("godot-data-lobby-dropstart-a"), runtime.LogPath("client-lobby-dropstart-a.log"));
        var b = StartLobby(runtime, "dropstart-b", "harness-lobby-dropstart-b", rendezvous, runtime.LogPath("godot-data-lobby-dropstart-b"), runtime.LogPath("client-lobby-dropstart-b.log"));
        if (!HarnessRuntime.WaitForLog(runtime.LogPath("client-lobby-dropstart-a.log"), "CLIENT_MATCH_START count=2"))
        {
            HarnessRuntime.FailClient(log, "Started-disconnect client A did not observe a 1v1 match start", runtime.LogPath("client-lobby-dropstart-a.log"));
        }

        if (!HarnessRuntime.WaitForLog(runtime.LogPath("client-lobby-dropstart-b.log"), "CLIENT_MATCH_START count=2"))
        {
            HarnessRuntime.FailClient(log, "Started-disconnect client B did not observe a 1v1 match start", runtime.LogPath("client-lobby-dropstart-b.log"));
        }

        var statusA = HarnessRuntime.WaitClient(a, 150);
        File.WriteAllText(Path.Combine(rendezvous, "dropstart-a.left"), string.Empty);
        var statusB = HarnessRuntime.WaitClient(b, 150);
        RequireOk(runtime, log, "dropstart-a", statusA, runtime.LogPath("client-lobby-dropstart-a.log"));
        RequireOk(runtime, log, "dropstart-b", statusB, runtime.LogPath("client-lobby-dropstart-b.log"));
        Require(log, runtime.LogPath("client-lobby-dropstart-b.log"), "CLIENT_STARTED_LEAVE count=1 phase=started", "Remaining started client did not stay in the short-handed match");
        Require(log, runtime.LogPath("client-lobby-dropstart-b.log"), "CLIENT_PONG id=harness-dropstart-b", "Remaining started client could not ping after the disconnect");
        File.Copy(runtime.LogPath("server.log"), runtime.LogPath("server-lobby-dropstart.log"), overwrite: true);
        runtime.StopServer(log);
    }

    private static void RunDrop(HarnessRuntime runtime, LogFile log)
    {
        var rendezvous = runtime.LogPath("lobby-drop-rendezvous");
        HarnessEarlyChecks.ResetDir(rendezvous);
        DeleteMatching(runtime.LogDir, "client-lobby-drop-*.log");
        runtime.StartServer(log);
        runtime.WaitForServerOrFail(log, "Lobby");
        var a = StartLobby(runtime, "drop-a", "harness-lobby-drop-a", rendezvous, runtime.LogPath("godot-data-lobby-drop-a"), runtime.LogPath("client-lobby-drop-a.log"));
        var b = StartLobby(runtime, "drop-b", "harness-lobby-drop-b", rendezvous, runtime.LogPath("godot-data-lobby-drop-b"), runtime.LogPath("client-lobby-drop-b.log"));
        var statusA = HarnessRuntime.WaitClient(a, 150);
        File.WriteAllText(Path.Combine(rendezvous, "drop-a.left"), string.Empty);
        var statusB = HarnessRuntime.WaitClient(b, 150);
        RequireOk(runtime, log, "drop-a", statusA, runtime.LogPath("client-lobby-drop-a.log"));
        RequireOk(runtime, log, "drop-b", statusB, runtime.LogPath("client-lobby-drop-b.log"));
        Require(log, runtime.LogPath("client-lobby-drop-b.log"), "CLIENT_LOBBY_AFTER_LEAVE count=1", "Remaining lobby client did not see the disconnected player removed");
        Require(log, runtime.LogPath("client-lobby-drop-b.log"), "CLIENT_SINGLE_STAY count=1 phase=lobby", "Remaining lobby client did not stay in the lobby with one player");
        Require(log, runtime.LogPath("client-lobby-drop-b.log"), "CLIENT_PONG id=harness-drop-b", "Remaining lobby client could not ping after the disconnect");
        if (TextScan.Contains(runtime.LogPath("server.log"), "MATCH_START"))
        {
            throw new CliException("Lobby disconnect phase started a match");
        }

        File.Copy(runtime.LogPath("server.log"), runtime.LogPath("server-lobby-drop.log"), overwrite: true);
    }

    private static Process StartLobby(HarnessRuntime runtime, string role, string name, string rendezvous, string dataDir, string clientLog)
    {
        Directory.CreateDirectory(dataDir);
        Directory.CreateDirectory(rendezvous);
        return runtime.StartGodot(clientLog, new Dictionary<string, string?>
        {
            ["ANTRAX_HARNESS_MODE"] = "lobby",
            ["ANTRAX_HARNESS_ROLE"] = role,
            ["ANTRAX_CLIENT_NAME"] = name,
            ["ANTRAX_RENDEZVOUS_DIR"] = rendezvous,
            ["XDG_DATA_HOME"] = dataDir,
        });
    }

    private static void RequireOk(HarnessRuntime runtime, LogFile log, string label, int status, string clientLog)
    {
        if (status != 0 || !TextScan.Contains(clientLog, "HARNESS_LOBBY_OK"))
        {
            HarnessRuntime.FailClient(log, $"Lobby client {label} failed (exit {status}). See {clientLog}", clientLog);
        }
    }

    private static void Require(LogFile log, string path, string marker, string message)
    {
        HarnessEarlyChecks.Require(log, path, marker, message);
    }

    private static string SideFromMatchStart(string path)
    {
        var line = File.ReadLines(path).First(current => current.Contains("CLIENT_MATCH_START", StringComparison.Ordinal));
        var token = line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[^1];
        return token.StartsWith("side=", StringComparison.Ordinal) ? token[5..] : token;
    }

    private static string Field(string line, string prefix)
    {
        foreach (var part in line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.StartsWith(prefix, StringComparison.Ordinal))
            {
                return part[prefix.Length..];
            }
        }

        return string.Empty;
    }

    private static void DeleteMatching(string directory, string pattern)
    {
        foreach (var file in Directory.GetFiles(directory, pattern))
        {
            File.Delete(file);
        }
    }
}
