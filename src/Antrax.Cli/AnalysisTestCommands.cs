namespace Antrax.Cli;

internal static class AnalysisTestCommands
{
    public static int Analysis(ParsedArgs args)
    {
        var logDir = CliDefaults.LogDir(args, "ANTRAX_ANALYSIS_LOG_DIR", "logs/analysis");
        var log = new LogFile(logDir, "analysis.log");
        log.WriteHeader("Antrax static analysis");

        TeeCommand(log, () => ToolCommands.InstallGitHooks(args));
        TeeCommand(log, () => ToolCommands.EnsureTools(args));
        ProcessRunner.PrependPath(Path.Combine(CliDefaults.ToolsDir(args), "bin"));

        if (ProcessRunner.FindOnPath("dotnet") is null)
        {
            log.TeeError("analysis: dotnet is missing. Install a .NET 10 SDK.");
            return 1;
        }

        log.Tee("Building with recommended .NET analyzers and warnings as errors");
        var build = ProcessRunner.Run(
            "dotnet",
            [
                "build", RepoPaths.Combine("Antrax.slnx"), "-c", "Debug", "--nologo",
                "/p:EnableNETAnalyzers=true",
                "/p:AnalysisLevel=latest-recommended",
                "/p:EnforceCodeStyleInBuild=true",
                "/p:TreatWarningsAsErrors=true",
            ]);
        Console.Write(build.Output);
        log.Append(build.Output);
        if (build.ExitCode != 0)
        {
            return build.ExitCode;
        }

        log.Tee("Verifying dotnet format");
        var format = ProcessRunner.Run("dotnet", ["format", RepoPaths.Combine("Antrax.slnx"), "--verify-no-changes", "--verbosity", "minimal"]);
        Console.Write(format.Output);
        log.Append(format.Output);
        if (format.ExitCode != 0)
        {
            return format.ExitCode;
        }

        log.Tee("ANALYSIS_OK");
        log.Tee("finished_utc=" + LogFile.UtcNow());
        log.Tee("logs=" + logDir);
        return 0;
    }

    public static int Tests(ParsedArgs args)
    {
        var logDir = CliDefaults.LogDir(args, "ANTRAX_TEST_LOG_DIR", "logs/tests");
        var log = new LogFile(logDir, "tests.log");
        log.WriteHeader("Antrax unit and end-to-end tests");

        TeeCommand(log, () => ToolCommands.InstallGitHooks(args));
        TeeCommand(log, () => ToolCommands.EnsureTools(args));
        ProcessRunner.PrependPath(Path.Combine(CliDefaults.ToolsDir(args), "bin"));

        if (ProcessRunner.FindOnPath("dotnet") is null)
        {
            log.TeeError("tests: dotnet is missing. Install a .NET 10 SDK.");
            return 1;
        }

        log.Tee("Building Antrax.slnx");
        var build = ProcessRunner.Run("dotnet", ["build", RepoPaths.Combine("Antrax.slnx"), "-c", "Debug", "--nologo"]);
        Console.Write(build.Output);
        log.Append(build.Output);
        if (build.ExitCode != 0)
        {
            return build.ExitCode;
        }

        var serverDll = RepoPaths.Combine("src", "Antrax.Server", "bin", "Debug", "net10.0", "Antrax.Server.dll");
        var env = new Dictionary<string, string?> { ["ANTRAX_SERVER_DLL"] = serverDll };

        log.Tee("Running unit tests");
        var unit = ProcessRunner.Run(
            "dotnet",
            ["test", RepoPaths.Combine("tests", "Antrax.UnitTests", "Antrax.UnitTests.csproj"), "-c", "Debug", "--nologo", "--no-build", "--logger", "console;verbosity=minimal"],
            environment: env);
        Console.Write(unit.Output);
        log.Append(unit.Output);
        if (unit.ExitCode != 0)
        {
            return unit.ExitCode;
        }

        log.Tee("UNIT_TESTS_OK");

        log.Tee("Running end-to-end tests");
        var e2e = ProcessRunner.Run(
            "dotnet",
            ["test", RepoPaths.Combine("tests", "Antrax.EndToEndTests", "Antrax.EndToEndTests.csproj"), "-c", "Debug", "--nologo", "--no-build", "--logger", "console;verbosity=minimal"],
            environment: env);
        Console.Write(e2e.Output);
        log.Append(e2e.Output);
        if (e2e.ExitCode != 0)
        {
            return e2e.ExitCode;
        }

        log.Tee("E2E_TESTS_OK");
        log.Tee("TESTS_OK");
        log.Tee("finished_utc=" + LogFile.UtcNow());
        log.Tee("logs=" + logDir);
        return 0;
    }

    private static void TeeCommand(LogFile log, Func<int> command)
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
}
