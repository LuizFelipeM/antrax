using Antrax.Rpc;

namespace Antrax.Cli;

internal static class ServerClientCommands
{
    public static int StartServer(ParsedArgs args)
    {
        return StartServerCore(args, clockScale: OptionalScale(args, "clock-scale", "ANTRAX_HARNESS_CLOCK_SCALE"), idleScale: OptionalScale(args, "idle-scale", "ANTRAX_HARNESS_IDLE_SCALE"), joinCode: JoinCode.FromArgs(args), echo: true);
    }

    public static int StopServer(ParsedArgs args)
    {
        StopServerCore(CliDefaults.HarnessLogDir(args));
        return 0;
    }

    public static int RunClient(ParsedArgs args)
    {
        var logDir = CliDefaults.HarnessLogDir(args);
        Directory.CreateDirectory(logDir);
        ProcessRunner.PrependPath(Path.Combine(CliDefaults.ToolsDir(args), "bin"));
        var godot = ToolCommands.ResolveGodotPath(args);
        var build = ProcessRunner.Run("dotnet", ["build", RepoPaths.Combine("client", "Antrax.Client.csproj"), "-c", "Debug", "--nologo", "-v", "q"]);
        if (build.ExitCode != 0)
        {
            Console.Error.Write(build.Output);
            return build.ExitCode;
        }

        var env = ClientEnvironment(args, JoinCode.FromArgs(args));
        var clientLog = Path.Combine(logDir, "client.log");
        var result = ProcessRunner.Run(godot, ["--headless", "--path", RepoPaths.Combine("client")], environment: env, timeoutSeconds: 60, stdoutPath: clientLog);
        if (result.ExitCode == 0 && TextScan.Contains(clientLog, "HARNESS_OK"))
        {
            Console.WriteLine("Client round-trip succeeded");
            Console.WriteLine("Client log: " + clientLog);
            return 0;
        }

        Console.Error.WriteLine($"Client round-trip failed (exit {result.ExitCode}). See {clientLog}");
        TextScan.Dump(clientLog);
        return 1;
    }

    public static int StartServerCore(ParsedArgs args, string? clockScale, string? idleScale, string? joinCode, bool echo, string? logDir = null)
    {
        logDir ??= CliDefaults.HarnessLogDir(args);
        Directory.CreateDirectory(logDir);
        var pidFile = Path.Combine(logDir, "server.pid");
        var host = CliDefaults.Host(args);
        var port = CliDefaults.PortText(args);
        _ = CliDefaults.Port(args);

        if (File.Exists(pidFile) && int.TryParse(File.ReadAllText(pidFile).Trim(), out var existing) && ProcessRunner.IsAlive(existing))
        {
            if (echo)
            {
                Console.WriteLine("Server already running with pid " + existing);
            }

            return 0;
        }

        var build = ProcessRunner.Run("dotnet", ["build", RepoPaths.Combine("src", "Antrax.Server", "Antrax.Server.csproj"), "-c", "Debug", "--nologo", "-v", "q"]);
        if (build.ExitCode != 0)
        {
            Console.Error.Write(build.Output);
            return 1;
        }

        var env = new Dictionary<string, string?>
        {
            ["ANTRAX_HOST"] = host,
            ["ANTRAX_PORT"] = port,
            ["ANTRAX_JOIN_CODE"] = joinCode,
            ["ANTRAX_HARNESS_CLOCK_SCALE"] = clockScale,
            ["ANTRAX_HARNESS_IDLE_SCALE"] = idleScale,
        };

        var serverLog = Path.Combine(logDir, "server.log");
        var process = ProcessRunner.StartBackground(
            "dotnet",
            ["run", "--project", RepoPaths.Combine("src", "Antrax.Server", "Antrax.Server.csproj"), "-c", "Debug", "--no-build"],
            serverLog,
            env);
        File.WriteAllText(pidFile, process.Id.ToString());

        for (var i = 0; i < 50; i++)
        {
            if (TextScan.Contains(serverLog, "SERVER_READY"))
            {
                if (echo)
                {
                    Console.WriteLine($"Server ready on {host}:{port} (pid {process.Id})");
                    Console.WriteLine("Server log: " + serverLog);
                }

                return 0;
            }

            if (!ProcessRunner.IsAlive(process.Id))
            {
                Console.Error.WriteLine("Server failed to start. See " + serverLog);
                TextScan.Dump(serverLog);
                return 1;
            }

            Thread.Sleep(100);
        }

        Console.Error.WriteLine("Timed out waiting for SERVER_READY. See " + serverLog);
        return 1;
    }

    public static void StopServerCore(string logDir)
    {
        var pidFile = Path.Combine(logDir, "server.pid");
        if (!File.Exists(pidFile))
        {
            return;
        }

        if (int.TryParse(File.ReadAllText(pidFile).Trim(), out var pid) && ProcessRunner.IsAlive(pid))
        {
            ProcessRunner.KillPid(pid);
            for (var i = 0; i < 20; i++)
            {
                if (!ProcessRunner.IsAlive(pid))
                {
                    break;
                }

                Thread.Sleep(100);
            }

            if (ProcessRunner.IsAlive(pid))
            {
                ProcessRunner.KillPid(pid);
            }
        }

        File.Delete(pidFile);
    }

    public static bool WaitForServer(string host, int port)
    {
        for (var i = 0; i < 50; i++)
        {
            var fingerprint = RpcFingerprintPin.TryReadFromEnvironmentOrLogs();
            if (fingerprint is not null)
            {
                try
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                    var client = UdpGameClient.OpenAsync(host, port, fingerprint, timeout.Token).GetAwaiter().GetResult();
                    client.Dispose();
                    return true;
                }
                catch (Exception)
                {
                }
            }

            Thread.Sleep(100);
        }

        return false;
    }

    public static Dictionary<string, string?> ClientEnvironment(ParsedArgs args, string? joinCode)
    {
        return new Dictionary<string, string?>
        {
            ["ANTRAX_HOST"] = CliDefaults.Host(args),
            ["ANTRAX_PORT"] = CliDefaults.PortText(args),
            ["ANTRAX_JOIN_CODE"] = joinCode,
            ["ANTRAX_CLIENT_NAME"] = CliDefaults.OptionalFlagOrEnv(args, "client-name", "ANTRAX_CLIENT_NAME"),
            ["ANTRAX_FINGERPRINT"] = RpcFingerprintPin.TryReadFromEnvironmentOrLogs(),
            ["ANTRAX_SERVER_LOG"] = Path.Combine(CliDefaults.HarnessLogDir(args), "server.log"),
        };
    }

    private static string? OptionalScale(ParsedArgs args, string flag, string env)
    {
        if (args.Has(flag))
        {
            return args.Get(flag);
        }

        return Environment.GetEnvironmentVariable(env);
    }
}
