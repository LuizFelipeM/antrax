using System.Diagnostics;

namespace Antrax.Cli;

internal static class HarnessPhaseCheck
{
    public static int Run(ParsedArgs args)
    {
        var runtime = new HarnessRuntime(args, clearJoinCode: true);
        var log = new LogFile(runtime.LogDir, "phase-check.log");
        log.WriteHeader("Antrax phase check");
        var clockScale = Scale(args, "test-scale", "ANTRAX_HARNESS_TEST_SCALE", 10);
        var idleScale = Scale(args, "test-idle-scale", "ANTRAX_HARNESS_TEST_IDLE_SCALE", 20);
        try
        {
            log.Tee("Running existing lobby check");
            if (HarnessLobbyCheck.Run(args) != 0)
            {
                throw new CliException("Lobby check failed");
            }

            HarnessEarlyChecks.Require(log, runtime.LogPath("check.log"), "HARNESS_CHECK_OK", "One-client check did not print HARNESS_CHECK_OK");
            HarnessEarlyChecks.Require(log, runtime.LogPath("session-check.log"), "HARNESS_SESSION_CHECK_OK", "Two-player session check did not print HARNESS_SESSION_CHECK_OK");
            HarnessEarlyChecks.Require(log, runtime.LogPath("roster-check.log"), "HARNESS_ROSTER_CHECK_OK", "Six-client roster check did not print HARNESS_ROSTER_CHECK_OK");
            HarnessEarlyChecks.Require(log, runtime.LogPath("lobby-check.log"), "HARNESS_LOBBY_CHECK_OK", "Lobby check did not print HARNESS_LOBBY_CHECK_OK");

            runtime.Prepare(log, installTools: true);
            HarnessRuntime.BuildPlayable(log);

            NamesAndIds(runtime, log);
            Idle(runtime, log, idleScale);
            Drop(runtime, log, clockScale);
            Clock(runtime, log, clockScale);

            log.Tee("HARNESS_PHASE_CHECK_OK");
            log.Tee("finished_utc=" + LogFile.UtcNow());
            log.Tee("logs=" + runtime.LogDir);
            return 0;
        }
        finally
        {
            runtime.Cleanup();
        }
    }

    private static void NamesAndIds(HarnessRuntime runtime, LogFile log)
    {
        var rendezvous = runtime.LogPath("phase-name-rendezvous");
        HarnessEarlyChecks.ResetDir(rendezvous);
        Delete(runtime, "client-phase-name-*.log");
        DeleteFile(runtime.LogPath("client-phase-id-a.log"));
        runtime.StartServer(log);
        runtime.WaitForServerOrFail(log, "Phase");
        var a = Start(runtime, "name-a", "harness-phase-shared", rendezvous, runtime.LogPath("godot-data-phase-name-a"), runtime.LogPath("client-phase-name-a.log"));
        var b = Start(runtime, "name-b", "harness-phase-shared", rendezvous, runtime.LogPath("godot-data-phase-name-b"), runtime.LogPath("client-phase-name-b.log"));
        RequireOk(runtime, log, "name-a", HarnessRuntime.WaitClient(a, 40), runtime.LogPath("client-phase-name-a.log"));
        RequireOk(runtime, log, "name-b", HarnessRuntime.WaitClient(b, 40), runtime.LogPath("client-phase-name-b.log"));
        HarnessEarlyChecks.Require(log, runtime.LogPath("client-phase-name-b.log"), "CLIENT_NAME_REFUSED", "Duplicate display name was not refused");

        var idStatus = runtime.RunGodot(runtime.LogPath("client-phase-id-a.log"), 40, PhaseEnv("id-a", "harness-phase-id", rendezvous, runtime.LogPath("godot-data-phase-id-a")));
        RequireOk(runtime, log, "id-a", idStatus, runtime.LogPath("client-phase-id-a.log"));
        HarnessEarlyChecks.Require(log, runtime.LogPath("client-phase-id-a.log"), "CLIENT_ID_NOT_REUSED", "Player id reuse check did not print CLIENT_ID_NOT_REUSED");
        File.Copy(runtime.LogPath("server.log"), runtime.LogPath("server-phase-identity.log"), overwrite: true);
        runtime.StopServer(log);
    }

    private static void Idle(HarnessRuntime runtime, LogFile log, string idleScale)
    {
        var rendezvous = runtime.LogPath("phase-idle-rendezvous");
        HarnessEarlyChecks.ResetDir(rendezvous);
        runtime.StartServer(log, idleScale: idleScale);
        runtime.WaitForServerOrFail(log, "Phase");
        var status = runtime.RunGodot(runtime.LogPath("client-phase-idle-a.log"), 160, PhaseEnv("idle-a", "harness-phase-idle", rendezvous, runtime.LogPath("godot-data-phase-idle-a")));
        RequireOk(runtime, log, "idle-a", status, runtime.LogPath("client-phase-idle-a.log"));
        HarnessEarlyChecks.Require(log, runtime.LogPath("client-phase-idle-a.log"), "CLIENT_IDLE_TIMEOUT", "Idle client did not observe the 2-minute timeout");
        HarnessEarlyChecks.Require(log, runtime.LogPath("server.log"), "IDLE_TIMEOUT", "Server log is missing IDLE_TIMEOUT");
        if (idleScale != "1" && !TextScan.Contains(runtime.LogPath("server.log"), $"HARNESS_CLOCK phaseScale=1 idleScale={idleScale}"))
        {
            throw new CliException("Idle server did not use the harness idle clock");
        }

        File.Copy(runtime.LogPath("server.log"), runtime.LogPath("server-phase-idle.log"), overwrite: true);
        runtime.StopServer(log);
    }

    private static void Drop(HarnessRuntime runtime, LogFile log, string clockScale)
    {
        var rendezvous = runtime.LogPath("phase-drop-rendezvous");
        HarnessEarlyChecks.ResetDir(rendezvous);
        Delete(runtime, "client-phase-drop-*.log");
        runtime.StartServer(log, clockScale: clockScale);
        runtime.WaitForServerOrFail(log, "Phase");
        var a = Start(runtime, "drop-a", "harness-phase-drop-a", rendezvous, runtime.LogPath("godot-data-phase-drop-a"), runtime.LogPath("client-phase-drop-a.log"));
        var b = Start(runtime, "drop-b", "harness-phase-drop-b", rendezvous, runtime.LogPath("godot-data-phase-drop-b"), runtime.LogPath("client-phase-drop-b.log"));
        if (!HarnessRuntime.WaitForLog(runtime.LogPath("client-phase-drop-a.log"), "CLIENT_MATCH_START", 900))
        {
            HarnessRuntime.FailClient(log, "Live-disconnect client A did not observe match start", runtime.LogPath("client-phase-drop-a.log"));
        }

        var statusA = HarnessRuntime.WaitClient(a, 120);
        File.WriteAllText(Path.Combine(rendezvous, "drop-a.left"), string.Empty);
        var statusB = HarnessRuntime.WaitClient(b, 120);
        RequireOk(runtime, log, "drop-a", statusA, runtime.LogPath("client-phase-drop-a.log"));
        RequireOk(runtime, log, "drop-b", statusB, runtime.LogPath("client-phase-drop-b.log"));
        HarnessEarlyChecks.Require(log, runtime.LogPath("client-phase-drop-b.log"), "CLIENT_SHORT_HANDED", "Remaining live-round client did not stay in the short-handed match");
        File.Copy(runtime.LogPath("server.log"), runtime.LogPath("server-phase-drop.log"), overwrite: true);
        runtime.StopServer(log);
    }

    private static void Clock(HarnessRuntime runtime, LogFile log, string clockScale)
    {
        var rendezvous = runtime.LogPath("phase-clock-rendezvous");
        HarnessEarlyChecks.ResetDir(rendezvous);
        Delete(runtime, "client-phase-clock-*.log");
        DeleteFile(runtime.LogPath("client-phase-late-1.log"));
        runtime.StartServer(log, clockScale: clockScale);
        runtime.WaitForServerOrFail(log, "Phase");
        var a = Start(runtime, "clock-a", "harness-phase-a", rendezvous, runtime.LogPath("godot-data-phase-clock-a"), runtime.LogPath("client-phase-clock-a.log"));
        var b = Start(runtime, "clock-b", "harness-phase-b", rendezvous, runtime.LogPath("godot-data-phase-clock-b"), runtime.LogPath("client-phase-clock-b.log"));
        var late = Start(runtime, "late-1", "harness-phase-late-1", rendezvous, runtime.LogPath("godot-data-phase-late-1"), runtime.LogPath("client-phase-late-1.log"));
        RequireOk(runtime, log, "clock-a", HarnessRuntime.WaitClient(a, 1900), runtime.LogPath("client-phase-clock-a.log"));
        RequireOk(runtime, log, "clock-b", HarnessRuntime.WaitClient(b, 1900), runtime.LogPath("client-phase-clock-b.log"));
        RequireOk(runtime, log, "late-1", HarnessRuntime.WaitClient(late, 1900), runtime.LogPath("client-phase-late-1.log"));

        var clockA = runtime.LogPath("client-phase-clock-a.log");
        HarnessEarlyChecks.Require(log, clockA, "CLIENT_PHASE_CONTROL_REJECTED", "Clock client A did not prove that a client cannot set phase, timer, or score");
        if (!TextScan.Contains(clockA, "CLIENT_MATCH_START") || !TextScan.Contains(clockA, "CLIENT_ROUND_LIVE"))
        {
            throw new CliException("Clock client A did not observe match start and a live round");
        }

        HarnessEarlyChecks.Require(log, clockA, "CLIENT_READY_DURING_MATCH_START", "Clock client A did not change ready during match start");
        HarnessEarlyChecks.Require(log, clockA, "CLIENT_READY_REJECTED_LIVE", "Clock client A did not prove ready is rejected during a live round");
        HarnessEarlyChecks.Require(log, clockA, "CLIENT_TIMER_WIN round=1 conquerScore=0 protectScore=1", "Clock client A did not observe a protect timer win on round 1");
        HarnessEarlyChecks.Require(log, clockA, "CLIENT_INTERMISSION", "Clock client A did not observe intermission");
        if (!TextScan.Contains(clockA, "CLIENT_SIDE_SWAP") || !TextScan.Contains(runtime.LogPath("client-phase-clock-b.log"), "CLIENT_SIDE_SWAP"))
        {
            throw new CliException("Clock clients did not observe a side swap after 2 rounds");
        }

        if (!TextScan.Contains(clockA, "CLIENT_LATE_WAIT") || !TextScan.Contains(clockA, "CLIENT_LATE_PLAY"))
        {
            throw new CliException("Clock client A did not observe the late-join wait and next-round play");
        }

        if (!TextScan.Contains(runtime.LogPath("client-phase-late-1.log"), "CLIENT_LATE_JOIN") || !TextScan.Contains(runtime.LogPath("client-phase-late-1.log"), "CLIENT_LATE_NEXT_ROUND"))
        {
            throw new CliException("Late join client did not wait until the next round");
        }

        if (!TextScan.Contains(clockA, "CLIENT_RETURN_LOBBY") || !TextScan.Contains(runtime.LogPath("client-phase-clock-b.log"), "CLIENT_RETURN_LOBBY"))
        {
            throw new CliException("Clock clients did not return to the lobby after match end");
        }

        HarnessEarlyChecks.Require(log, runtime.LogPath("server.log"), "ROUND_END winner=protect cause=timer", "Server log is missing a protect timer round end");
        HarnessEarlyChecks.Require(log, runtime.LogPath("server.log"), "MATCH_END", "Server log is missing MATCH_END");
        HarnessEarlyChecks.Require(log, runtime.LogPath("server.log"), "RETURN_LOBBY", "Server log is missing RETURN_LOBBY");
        if (clockScale != "1" && !TextScan.Contains(runtime.LogPath("server.log"), $"HARNESS_CLOCK phaseScale={clockScale} idleScale=1"))
        {
            throw new CliException("Phase server did not use the harness clock");
        }

        File.Copy(runtime.LogPath("server.log"), runtime.LogPath("server-phase-clock.log"), overwrite: true);
    }

    private static Process Start(HarnessRuntime runtime, string role, string name, string rendezvous, string dataDir, string clientLog)
    {
        return runtime.StartGodot(clientLog, PhaseEnv(role, name, rendezvous, dataDir));
    }

    private static Dictionary<string, string?> PhaseEnv(string role, string name, string rendezvous, string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        Directory.CreateDirectory(rendezvous);
        return new Dictionary<string, string?>
        {
            ["ANTRAX_HARNESS_MODE"] = "phase",
            ["ANTRAX_HARNESS_ROLE"] = role,
            ["ANTRAX_CLIENT_NAME"] = name,
            ["ANTRAX_RENDEZVOUS_DIR"] = rendezvous,
            ["XDG_DATA_HOME"] = dataDir,
        };
    }

    private static void RequireOk(HarnessRuntime runtime, LogFile log, string label, int status, string clientLog)
    {
        if (status != 0 || !TextScan.Contains(clientLog, "HARNESS_PHASE_OK"))
        {
            HarnessRuntime.FailClient(log, $"Phase client {label} failed (exit {status}). See {clientLog}", clientLog);
        }
    }

    internal static string Scale(ParsedArgs args, string flag, string env, int fallback)
    {
        if (args.Has(flag))
        {
            return args.Get(flag) ?? fallback.ToString();
        }

        var value = Environment.GetEnvironmentVariable(env);
        return string.IsNullOrWhiteSpace(value) ? fallback.ToString() : value;
    }

    private static void Delete(HarnessRuntime runtime, string pattern)
    {
        foreach (var file in Directory.GetFiles(runtime.LogDir, pattern))
        {
            File.Delete(file);
        }
    }

    private static void DeleteFile(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}
