using System.Diagnostics;

namespace Antrax.Cli;

internal sealed class HarnessRuntime
{
    public HarnessRuntime(ParsedArgs args, bool clearJoinCode)
    {
        Args = args;
        LogDir = CliDefaults.HarnessLogDir(args);
        Directory.CreateDirectory(LogDir);
        Host = CliDefaults.Host(args);
        Port = CliDefaults.Port(args);
        PortText = CliDefaults.PortText(args);
        ToolsDir = CliDefaults.ToolsDir(args);
        ClearJoinCode = clearJoinCode;
        JoinCodeValue = clearJoinCode ? null : JoinCode.FromArgs(args);
        ProcessRunner.PrependPath(Path.Combine(ToolsDir, "bin"));
    }

    public ParsedArgs Args { get; }

    public string LogDir { get; }

    public string Host { get; }

    public int Port { get; }

    public string PortText { get; }

    public string ToolsDir { get; }

    public bool ClearJoinCode { get; }

    public string? JoinCodeValue { get; set; }

    public List<Process> Clients { get; } = [];

    public string LogPath(string name) => Path.Combine(LogDir, name);

    public void Prepare(LogFile log, bool installTools)
    {
        if (installTools)
        {
            Capture(log, () => ToolCommands.InstallGitHooks(Args));
            Capture(log, () => ToolCommands.EnsureTools(Args));
        }

        ProcessRunner.PrependPath(Path.Combine(ToolsDir, "bin"));
        Environment.SetEnvironmentVariable("ANTRAX_HOST", Host);
        Environment.SetEnvironmentVariable("ANTRAX_PORT", PortText);
        if (ClearJoinCode && JoinCodeValue is null)
        {
            Environment.SetEnvironmentVariable("ANTRAX_JOIN_CODE", null);
        }
    }

    public static void BuildPlayable(LogFile log)
    {
        RunLogged(log, "dotnet", ["build", RepoPaths.Combine("src", "Antrax.Protocol", "Antrax.Protocol.csproj"), "-c", "Debug", "--nologo"]);
        RunLogged(log, "dotnet", ["build", RepoPaths.Combine("src", "Antrax.Server", "Antrax.Server.csproj"), "-c", "Debug", "--nologo"]);
        RunLogged(log, "dotnet", ["build", RepoPaths.Combine("client", "Antrax.Client.csproj"), "-c", "Debug", "--nologo"]);
    }

    public void StartServer(LogFile? log, string? clockScale = null, string? idleScale = null)
    {
        var original = Console.Out;
        using var writer = new StringWriter();
        if (log is not null)
        {
            Console.SetOut(writer);
        }

        try
        {
            var code = ServerClientCommands.StartServerCore(Args, clockScale, idleScale, JoinCodeValue, echo: true);
            if (log is not null)
            {
                Console.SetOut(original);
                var text = writer.ToString();
                Console.Write(text);
                log.Append(text);
            }

            if (code != 0)
            {
                throw new CliException("server failed to start", code);
            }
        }
        catch
        {
            Console.SetOut(original);
            throw;
        }
    }

    public void StopServer(LogFile? log = null)
    {
        ServerClientCommands.StopServerCore(LogDir);
        _ = log;
    }

    public void WaitForServerOrFail(LogFile log, string label)
    {
        Environment.SetEnvironmentVariable(Antrax.Rpc.RpcFingerprintPin.ServerLogVariable, LogPath("server.log"));
        if (!ServerClientCommands.WaitForServer(Host, Port))
        {
            log.TeeError($"{label} server is not accepting connections on {Host}:{PortText}");
            TextScan.Dump(LogPath("server.log"));
            throw new CliException(label + " server is not accepting connections");
        }
    }

    public string GodotPath() => ToolCommands.ResolveGodotPath(Args);

    public int RunGodot(string logPath, int timeoutSeconds, Dictionary<string, string?> extra)
    {
        var env = BaseClientEnv();
        foreach (var pair in extra)
        {
            env[pair.Key] = pair.Value;
        }

        var result = ProcessRunner.Run(
            GodotPath(),
            ["--headless", "--path", RepoPaths.Combine("client")],
            environment: env,
            timeoutSeconds: timeoutSeconds,
            stdoutPath: logPath);
        return result.ExitCode;
    }

    public Process StartGodot(string logPath, Dictionary<string, string?> extra)
    {
        var env = BaseClientEnv();
        foreach (var pair in extra)
        {
            env[pair.Key] = pair.Value;
        }

        var process = ProcessRunner.StartBackground(
            GodotPath(),
            ["--headless", "--path", RepoPaths.Combine("client")],
            logPath,
            env);
        Clients.Add(process);
        return process;
    }

    public static int WaitClient(Process process, int timeoutSeconds)
    {
        if (!process.WaitForExit(timeoutSeconds * 1000))
        {
            ProcessRunner.KillTree(process);
            process.WaitForExit();
            return 124;
        }

        return process.ExitCode;
    }

    public void Cleanup()
    {
        StopServer();
        foreach (var client in Clients)
        {
            ProcessRunner.KillTree(client);
            client.Dispose();
        }

        Clients.Clear();
    }

    public static bool WaitForLog(string path, string marker, int attempts = 300)
    {
        for (var i = 0; i < attempts; i++)
        {
            if (TextScan.Contains(path, marker))
            {
                return true;
            }

            Thread.Sleep(100);
        }

        return false;
    }

    public static void RequireFileMarker(LogFile log, string path, string marker, string message)
    {
        if (!TextScan.Contains(path, marker))
        {
            log.TeeError(message);
            throw new CliException(message);
        }
    }

    public static void FailClient(LogFile log, string message, string clientLog)
    {
        log.TeeError(message);
        TextScan.Dump(clientLog);
        throw new CliException(message);
    }

    public static void Capture(LogFile log, Func<int> command)
    {
        var original = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            var code = command();
            Console.SetOut(original);
            var text = writer.ToString();
            Console.Write(text);
            log.Append(text);
            if (code != 0)
            {
                throw new CliException("command failed", code);
            }
        }
        catch
        {
            Console.SetOut(original);
            throw;
        }
    }

    public static void RunLogged(LogFile log, string fileName, IEnumerable<string> arguments)
    {
        var result = ProcessRunner.Run(fileName, arguments);
        Console.Write(result.Output);
        log.Append(result.Output);
        if (result.ExitCode != 0)
        {
            throw new CliException(fileName + " failed", result.ExitCode);
        }
    }

    public Dictionary<string, string?> ClientEnvForDefault() => BaseClientEnv();

    private Dictionary<string, string?> BaseClientEnv()
    {
        return new Dictionary<string, string?>
        {
            ["ANTRAX_HOST"] = Host,
            ["ANTRAX_PORT"] = PortText,
            ["ANTRAX_JOIN_CODE"] = JoinCodeValue,
            ["ANTRAX_FINGERPRINT"] = Antrax.Rpc.RpcFingerprintPin.TryReadFromFile(LogPath("server.log")),
            ["ANTRAX_SERVER_LOG"] = LogPath("server.log"),
        };
    }
}
