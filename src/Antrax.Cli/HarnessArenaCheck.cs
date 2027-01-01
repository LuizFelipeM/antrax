using System.Diagnostics;

namespace Antrax.Cli;

internal static class HarnessArenaCheck
{
    public static int Run(ParsedArgs args)
    {
        var runtime = new HarnessRuntime(args, clearJoinCode: true);
        var log = new LogFile(runtime.LogDir, "arena-check.log");
        log.WriteHeader("Antrax arena check");
        var clockScale = HarnessPhaseCheck.Scale(args, "test-scale", "ANTRAX_HARNESS_TEST_SCALE", 10);
        try
        {
            log.Tee("Running existing phase check");
            if (HarnessPhaseCheck.Run(args) != 0)
            {
                throw new CliException("Phase check failed");
            }

            HarnessEarlyChecks.Require(log, runtime.LogPath("check.log"), "HARNESS_CHECK_OK", "One-client check did not print HARNESS_CHECK_OK");
            HarnessEarlyChecks.Require(log, runtime.LogPath("session-check.log"), "HARNESS_SESSION_CHECK_OK", "Two-player session check did not print HARNESS_SESSION_CHECK_OK");
            HarnessEarlyChecks.Require(log, runtime.LogPath("roster-check.log"), "HARNESS_ROSTER_CHECK_OK", "Six-client roster check did not print HARNESS_ROSTER_CHECK_OK");
            HarnessEarlyChecks.Require(log, runtime.LogPath("lobby-check.log"), "HARNESS_LOBBY_CHECK_OK", "Lobby check did not print HARNESS_LOBBY_CHECK_OK");
            HarnessEarlyChecks.Require(log, runtime.LogPath("phase-check.log"), "HARNESS_PHASE_CHECK_OK", "Phase check did not print HARNESS_PHASE_CHECK_OK");

            runtime.Prepare(log, installTools: true);
            HarnessRuntime.BuildPlayable(log);

            Camera(runtime, log);
            Play(runtime, log);
            Late(runtime, log, clockScale);
            Swap(runtime, log);
            Drop(runtime, log, clockScale);

            log.Tee("HARNESS_ARENA_CHECK_OK");
            log.Tee("finished_utc=" + LogFile.UtcNow());
            log.Tee("logs=" + runtime.LogDir);
            return 0;
        }
        finally
        {
            runtime.Cleanup();
        }
    }

    private static void Camera(HarnessRuntime runtime, LogFile log)
    {
        var rendezvous = runtime.LogPath("arena-camera-rendezvous");
        HarnessEarlyChecks.ResetDir(rendezvous);
        var status = runtime.RunGodot(runtime.LogPath("client-arena-camera.log"), 40, ArenaEnv("camera", "harness-arena-camera", rendezvous, runtime.LogPath("godot-data-arena-camera")));
        RequireOk(runtime, log, "camera", status, runtime.LogPath("client-arena-camera.log"));
        var cameraLog = runtime.LogPath("client-arena-camera.log");
        HarnessEarlyChecks.Require(log, cameraLog, "CLIENT_ISOMETRIC_CAMERA yaw=45 pitchDown=36 height=21.5", "Camera client did not prove the match isometric camera");
        if (!TextScan.Contains(cameraLog, "CLIENT_SEMI_FIXED_CAMERA") || !TextScan.Contains(cameraLog, "CLIENT_NO_PLACEHOLDER_CAMERA"))
        {
            throw new CliException("Camera client did not prove the semi-fixed camera");
        }

        HarnessEarlyChecks.Require(log, cameraLog, "CLIENT_CAMERA_STABLE", "Camera client did not prove a stable camera for a still cursor");
    }

    private static void Play(HarnessRuntime runtime, LogFile log)
    {
        var rendezvous = runtime.LogPath("arena-play-rendezvous");
        HarnessEarlyChecks.ResetDir(rendezvous);
        Delete(runtime, "client-arena-play-*.log");
        runtime.StartServer(log);
        runtime.WaitForServerOrFail(log, "Arena");
        var a = Start(runtime, "play-a", "harness-arena-a", rendezvous, runtime.LogPath("godot-data-arena-play-a"), runtime.LogPath("client-arena-play-a.log"));
        var b = Start(runtime, "play-b", "harness-arena-b", rendezvous, runtime.LogPath("godot-data-arena-play-b"), runtime.LogPath("client-arena-play-b.log"));
        RequireOk(runtime, log, "play-a", HarnessRuntime.WaitClient(a, 90), runtime.LogPath("client-arena-play-a.log"));
        RequireOk(runtime, log, "play-b", HarnessRuntime.WaitClient(b, 90), runtime.LogPath("client-arena-play-b.log"));
        var aLog = runtime.LogPath("client-arena-play-a.log");
        var bLog = runtime.LogPath("client-arena-play-b.log");
        if (!TextScan.Contains(aLog, "CLIENT_ARENA_SPAWN") || !TextScan.Contains(bLog, "CLIENT_ARENA_SPAWN"))
        {
            throw new CliException("Play clients did not spawn on the shared map");
        }

        if (!TextScan.Contains(aLog, "CLIENT_SHARED_MAP") || !TextScan.Contains(bLog, "CLIENT_SHARED_MAP"))
        {
            throw new CliException("Play clients did not share one map");
        }

        if (!TextScan.Contains(aLog, "CLIENT_WASD") || !TextScan.Contains(aLog, "CLIENT_MOUSE_AIM"))
        {
            throw new CliException("Play client A did not prove WASD movement and mouse aim");
        }

        HarnessEarlyChecks.Require(log, aLog, "CLIENT_ARENA_CONTROL_REJECTED", "Play client A did not prove that a client cannot set position or player id");
        if (!TextScan.Contains(aLog, "CLIENT_SCREEN_MOVE key=W") || !TextScan.Contains(bLog, "CLIENT_SCREEN_MOVE key=W"))
        {
            throw new CliException("Play clients did not prove that W moves up the screen");
        }

        HarnessEarlyChecks.Require(log, aLog, "CLIENT_COVER_BLOCK", "Play client A did not prove cover collision");
        if (TextScan.Contains(runtime.LogPath("server.log"), "HARNESS_CLOCK"))
        {
            throw new CliException("The default server unexpectedly used the harness clock");
        }

        HarnessEarlyChecks.Require(log, aLog, "CLIENT_WALL_BLOCK", "Play client A did not prove outer-wall collision");
        HarnessEarlyChecks.Require(log, aLog, "CLIENT_MATCH_START_MOVE", "Play client A did not move during match start");
        HarnessEarlyChecks.Require(log, aLog, "CLIENT_SKILL_MAP", "Play client A did not record the reserved skill input map");
        File.Copy(runtime.LogPath("server.log"), runtime.LogPath("server-arena-play.log"), overwrite: true);
        runtime.StopServer(log);
    }

    private static void Late(HarnessRuntime runtime, LogFile log, string clockScale)
    {
        var rendezvous = runtime.LogPath("arena-late-rendezvous");
        HarnessEarlyChecks.ResetDir(rendezvous);
        Delete(runtime, "client-arena-late-*.log");
        runtime.StartServer(log, clockScale: clockScale);
        runtime.WaitForServerOrFail(log, "Arena");
        var a = Start(runtime, "late-hold-a", "harness-arena-late-a", rendezvous, runtime.LogPath("godot-data-arena-late-a"), runtime.LogPath("client-arena-late-hold-a.log"));
        var b = Start(runtime, "late-hold-b", "harness-arena-late-b", rendezvous, runtime.LogPath("godot-data-arena-late-b"), runtime.LogPath("client-arena-late-hold-b.log"));
        var late = Start(runtime, "late-1", "harness-arena-late-1", rendezvous, runtime.LogPath("godot-data-arena-late-1"), runtime.LogPath("client-arena-late-1.log"));
        RequireOk(runtime, log, "late-hold-a", HarnessRuntime.WaitClient(a, 420), runtime.LogPath("client-arena-late-hold-a.log"));
        RequireOk(runtime, log, "late-hold-b", HarnessRuntime.WaitClient(b, 420), runtime.LogPath("client-arena-late-hold-b.log"));
        RequireOk(runtime, log, "late-1", HarnessRuntime.WaitClient(late, 420), runtime.LogPath("client-arena-late-1.log"));
        HarnessEarlyChecks.Require(log, runtime.LogPath("client-arena-late-1.log"), "CLIENT_LATE_WAIT_MAP", "Late join client played on the map during the current round");
        if (!TextScan.Contains(runtime.LogPath("client-arena-late-1.log"), "CLIENT_LATE_SPAWN")
            || !TextScan.Contains(runtime.LogPath("client-arena-late-hold-a.log"), "CLIENT_LATE_NEXT_MAP")
            || !TextScan.Contains(runtime.LogPath("client-arena-late-hold-b.log"), "CLIENT_LATE_NEXT_MAP"))
        {
            throw new CliException("Late join client did not spawn on the next round");
        }

        File.Copy(runtime.LogPath("server.log"), runtime.LogPath("server-arena-late.log"), overwrite: true);
        runtime.StopServer(log);
    }

    private static void Swap(HarnessRuntime runtime, LogFile log)
    {
        var rendezvous = runtime.LogPath("arena-swap-rendezvous");
        HarnessEarlyChecks.ResetDir(rendezvous);
        Delete(runtime, "client-arena-swap-*.log");
        runtime.StartServer(log);
        runtime.WaitForServerOrFail(log, "Arena");
        var a = Start(runtime, "swap-a", "harness-arena-swap-a", rendezvous, runtime.LogPath("godot-data-arena-swap-a"), runtime.LogPath("client-arena-swap-a.log"));
        var b = Start(runtime, "swap-b", "harness-arena-swap-b", rendezvous, runtime.LogPath("godot-data-arena-swap-b"), runtime.LogPath("client-arena-swap-b.log"));
        RequireOk(runtime, log, "swap-a", HarnessRuntime.WaitClient(a, 700), runtime.LogPath("client-arena-swap-a.log"));
        RequireOk(runtime, log, "swap-b", HarnessRuntime.WaitClient(b, 700), runtime.LogPath("client-arena-swap-b.log"));
        if (!TextScan.Contains(runtime.LogPath("client-arena-swap-a.log"), "CLIENT_SWAP_SPAWN") || !TextScan.Contains(runtime.LogPath("client-arena-swap-b.log"), "CLIENT_SWAP_SPAWN"))
        {
            throw new CliException("Swap clients did not spawn for the new role after the side swap");
        }

        File.Copy(runtime.LogPath("server.log"), runtime.LogPath("server-arena-swap.log"), overwrite: true);
        runtime.StopServer(log);
    }

    private static void Drop(HarnessRuntime runtime, LogFile log, string clockScale)
    {
        var rendezvous = runtime.LogPath("arena-drop-rendezvous");
        HarnessEarlyChecks.ResetDir(rendezvous);
        Delete(runtime, "client-arena-drop-*.log");
        runtime.StartServer(log, clockScale: clockScale);
        runtime.WaitForServerOrFail(log, "Arena");
        var a = Start(runtime, "drop-a", "harness-arena-drop-a", rendezvous, runtime.LogPath("godot-data-arena-drop-a"), runtime.LogPath("client-arena-drop-a.log"));
        var b = Start(runtime, "drop-b", "harness-arena-drop-b", rendezvous, runtime.LogPath("godot-data-arena-drop-b"), runtime.LogPath("client-arena-drop-b.log"));
        if (!HarnessRuntime.WaitForLog(runtime.LogPath("client-arena-drop-a.log"), "CLIENT_DISCONNECT", 900))
        {
            HarnessRuntime.FailClient(log, "Disconnect client A did not leave the live round", runtime.LogPath("client-arena-drop-a.log"));
        }

        var statusA = HarnessRuntime.WaitClient(a, 120);
        File.WriteAllText(Path.Combine(rendezvous, "drop-a.left"), string.Empty);
        var statusB = HarnessRuntime.WaitClient(b, 120);
        RequireOk(runtime, log, "drop-a", statusA, runtime.LogPath("client-arena-drop-a.log"));
        RequireOk(runtime, log, "drop-b", statusB, runtime.LogPath("client-arena-drop-b.log"));
        HarnessEarlyChecks.Require(log, runtime.LogPath("client-arena-drop-b.log"), "CLIENT_SHORT_HANDED", "Remaining arena client did not stay in the short-handed match");
        if (clockScale != "1" && !TextScan.Contains(runtime.LogPath("server.log"), $"HARNESS_CLOCK phaseScale={clockScale} idleScale=1"))
        {
            throw new CliException("Arena server did not use the harness clock");
        }
    }

    private static Process Start(HarnessRuntime runtime, string role, string name, string rendezvous, string dataDir, string clientLog)
    {
        return runtime.StartGodot(clientLog, ArenaEnv(role, name, rendezvous, dataDir));
    }

    private static Dictionary<string, string?> ArenaEnv(string role, string name, string rendezvous, string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        Directory.CreateDirectory(rendezvous);
        return new Dictionary<string, string?>
        {
            ["ANTRAX_HARNESS_MODE"] = "arena",
            ["ANTRAX_HARNESS_ROLE"] = role,
            ["ANTRAX_CLIENT_NAME"] = name,
            ["ANTRAX_RENDEZVOUS_DIR"] = rendezvous,
            ["XDG_DATA_HOME"] = dataDir,
        };
    }

    private static void RequireOk(HarnessRuntime runtime, LogFile log, string label, int status, string clientLog)
    {
        if (status != 0 || !TextScan.Contains(clientLog, "HARNESS_ARENA_OK"))
        {
            HarnessRuntime.FailClient(log, $"Arena client {label} failed (exit {status}). See {clientLog}", clientLog);
        }
    }

    private static void Delete(HarnessRuntime runtime, string pattern)
    {
        foreach (var file in Directory.GetFiles(runtime.LogDir, pattern))
        {
            File.Delete(file);
        }
    }
}
