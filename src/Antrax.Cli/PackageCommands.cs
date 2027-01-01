using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Antrax.Cli;

internal static class PackageCommands
{
    private const string TemplatesName = "Godot_v4.8-stable_mono_export_templates.tpz";
    private const string TemplatesUrl = "https://github.com/godotengine/godot/releases/download/4.8-stable/Godot_v4.8-stable_mono_export_templates.tpz";
    private const string TemplatesSha512 = "50110c0834c8a5bd183aba85842d6836798084f22f25874d8289f2a4605e2192b732aba35d9298deb46314765f36f8461526fa655f0660fc58495535b130992c";

    public static int InstallExportTemplates(ParsedArgs args)
    {
        var templatesDir = CliDefaults.FlagOrEnv(
            args,
            "templates-dir",
            "ANTRAX_EXPORT_TEMPLATES_DIR",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share", "godot", "export_templates", "4.8.stable.mono"));
        var tpz = args.Positionals.Count > 0 ? args.Positionals[0] : CliDefaults.OptionalFlagOrEnv(args, "templates-tpz", "ANTRAX_EXPORT_TEMPLATES_TPZ");
        var work = Directory.CreateTempSubdirectory("antrax-templates-");
        try
        {
            var archive = Path.Combine(work.FullName, TemplatesName);
            if (!string.IsNullOrWhiteSpace(tpz))
            {
                File.Copy(tpz, archive, overwrite: true);
            }
            else
            {
                Console.WriteLine("Downloading " + TemplatesName);
                ToolCommands.Download(TemplatesUrl, archive);
            }

            var actual = ToolCommands.Sha512File(archive);
            if (!string.Equals(actual, TemplatesSha512, StringComparison.OrdinalIgnoreCase))
            {
                throw new CliException("install-export-templates: export templates checksum mismatch" + Environment.NewLine + "expected " + TemplatesSha512 + Environment.NewLine + "actual   " + actual);
            }

            Console.WriteLine("Export templates checksum matched");
            var extract = Path.Combine(work.FullName, "extract");
            ZipFile.ExtractToDirectory(archive, extract);
            var templates = Path.Combine(extract, "templates");
            if (!Directory.Exists(templates))
            {
                throw new CliException("install-export-templates: templates folder missing from the archive");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(templatesDir)!);
            if (Directory.Exists(templatesDir))
            {
                Directory.Delete(templatesDir, recursive: true);
            }

            Directory.Move(templates, templatesDir);
            var versionFile = Path.Combine(templatesDir, "version.txt");
            if (!File.Exists(versionFile))
            {
                throw new CliException("install-export-templates: installed templates are missing version.txt");
            }

            Console.WriteLine("Installed export templates to " + templatesDir);
            Console.WriteLine("version=" + File.ReadAllText(versionFile).Trim());
            return 0;
        }
        finally
        {
            work.Delete(recursive: true);
        }
    }

    public static int BuildPackages(ParsedArgs args)
    {
        JoinCode.RefuseIfSet(args, "build-packages: refusing to package while --join-code is set");
        var logDir = CliDefaults.LogDir(args, "ANTRAX_PACKAGE_LOG_DIR", "logs/packages");
        var log = new LogFile(logDir, "packages.log");
        log.WriteHeader("Antrax package build");
        HarnessRuntime.Capture(log, () => ToolCommands.EnsureTools(args));

        if (ProcessRunner.FindOnPath("zip") is null)
        {
            throw new CliException("build-packages: zip is required to write Antrax-windows-x64.zip");
        }

        HarnessRuntime.Capture(log, () => InstallExportTemplates(args));
        ProcessRunner.PrependPath(Path.Combine(CliDefaults.ToolsDir(args), "bin"));
        var godot = ToolCommands.ResolveGodotPath(args);
        var commit = ProcessRunner.Run("git", ["rev-parse", "HEAD"]).Output.Trim();
        log.Tee("commit=" + commit);

        var dist = RepoPaths.Combine("dist");
        var stage = Path.Combine(dist, "stage");
        if (Directory.Exists(stage))
        {
            Directory.Delete(stage, recursive: true);
        }

        foreach (var archive in new[] { "Antrax-windows-x64.zip", "Antrax-linux-x64.tar.gz", "Antrax-server-linux-x64.tar.gz" })
        {
            var path = Path.Combine(dist, archive);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }

        Directory.CreateDirectory(Path.Combine(stage, "windows-x64"));
        Directory.CreateDirectory(Path.Combine(stage, "linux-x64"));
        Directory.CreateDirectory(Path.Combine(stage, "server-linux-x64"));

        var exportEnv = new Dictionary<string, string?> { ["AntraxBuildCommit"] = commit };
        log.Tee("Importing the Godot project");
        AppendGodot(log, godot, ["--headless", "--path", RepoPaths.Combine("client"), "--import"], exportEnv);
        log.Tee("Exporting Windows x64 client");
        AppendGodot(log, godot, ["--headless", "--path", RepoPaths.Combine("client"), "--export-release", "Windows x64", Path.Combine(stage, "windows-x64", "Antrax.exe")], exportEnv);
        log.Tee("Exporting Linux x64 client");
        AppendGodot(log, godot, ["--headless", "--path", RepoPaths.Combine("client"), "--export-release", "Linux x64", Path.Combine(stage, "linux-x64", "Antrax.x86_64")], exportEnv);

        log.Tee("Publishing Ubuntu linux-x64 server");
        var publish = ProcessRunner.Run(
            "dotnet",
            [
                "publish", RepoPaths.Combine("src", "Antrax.Server", "Antrax.Server.csproj"),
                "-c", "Release", "-r", "linux-x64", "--self-contained", "true",
                "-p:PublishTrimmed=false", "-p:InvariantGlobalization=true", "-p:DebugType=None", "-p:DebugSymbols=false",
                "-p:AntraxBuildCommit=" + commit,
                "-o", Path.Combine(stage, "server-linux-x64"), "--nologo",
            ]);
        Console.Write(publish.Output);
        log.Append(publish.Output);
        if (publish.ExitCode != 0)
        {
            return publish.ExitCode;
        }

        RequireFile(Path.Combine(stage, "windows-x64", "Antrax.exe"), logDir);
        RequireFile(Path.Combine(stage, "windows-x64", "Antrax.pck"), logDir);
        RequireFile(Path.Combine(stage, "linux-x64", "Antrax.x86_64"), logDir);
        RequireFile(Path.Combine(stage, "linux-x64", "Antrax.pck"), logDir);
        RequireFile(Path.Combine(stage, "server-linux-x64", "Antrax.Server"), logDir);
        File.Copy(RepoPaths.Combine("playtest-numbers.json"), Path.Combine(stage, "server-linux-x64", "playtest-numbers.json"), overwrite: true);
        File.Copy(RepoPaths.Combine("playtest-numbers.json"), Path.Combine(stage, "windows-x64", "playtest-numbers.json"), overwrite: true);
        File.Copy(RepoPaths.Combine("playtest-numbers.json"), Path.Combine(stage, "linux-x64", "playtest-numbers.json"), overwrite: true);
        if (Directory.GetDirectories(Path.Combine(stage, "windows-x64"), "data_Antrax.Client_*").Length == 0
            && Directory.GetFiles(Path.Combine(stage, "windows-x64"), "data_Antrax.Client_*").Length == 0)
        {
            throw new CliException("build-packages: Windows export is missing the data_Antrax.Client folder");
        }

        if (Directory.GetDirectories(Path.Combine(stage, "linux-x64"), "data_Antrax.Client_*").Length == 0
            && Directory.GetFiles(Path.Combine(stage, "linux-x64"), "data_Antrax.Client_*").Length == 0)
        {
            throw new CliException("build-packages: Linux export is missing the data_Antrax.Client folder");
        }

        MakeExecutable(Path.Combine(stage, "linux-x64", "Antrax.x86_64"));
        MakeExecutable(Path.Combine(stage, "server-linux-x64", "Antrax.Server"));
        AssertNoJoinCodePaths([Path.Combine(stage, "windows-x64"), Path.Combine(stage, "linux-x64"), Path.Combine(stage, "server-linux-x64")], log);

        var zip = ProcessRunner.Run("zip", ["-qry", Path.Combine(dist, "Antrax-windows-x64.zip"), "."], workingDirectory: Path.Combine(stage, "windows-x64"));
        if (zip.ExitCode != 0)
        {
            throw new CliException(zip.Output);
        }

        CreateTarGz(Path.Combine(stage, "linux-x64"), Path.Combine(dist, "Antrax-linux-x64.tar.gz"));
        CreateTarGz(Path.Combine(stage, "server-linux-x64"), Path.Combine(dist, "Antrax-server-linux-x64.tar.gz"));
        AssertNoJoinCodePaths(
            [
                Path.Combine(dist, "Antrax-windows-x64.zip"),
                Path.Combine(dist, "Antrax-linux-x64.tar.gz"),
                Path.Combine(dist, "Antrax-server-linux-x64.tar.gz"),
            ],
            log);

        log.Tee("PACKAGE_BUILD_OK");
        log.Tee("windows=" + Path.Combine(dist, "Antrax-windows-x64.zip"));
        log.Tee("linux=" + Path.Combine(dist, "Antrax-linux-x64.tar.gz"));
        log.Tee("server=" + Path.Combine(dist, "Antrax-server-linux-x64.tar.gz"));
        log.Tee("commit=" + commit);
        log.Tee("finished_utc=" + LogFile.UtcNow());
        log.Tee("logs=" + logDir);
        return 0;
    }

    public static int ExportedClientCheck(ParsedArgs args)
    {
        var client = CliDefaults.OptionalFlagOrEnv(args, "exported-client", "ANTRAX_EXPORTED_CLIENT");
        if (string.IsNullOrWhiteSpace(client) || !File.Exists(client))
        {
            throw new CliException("exported-client-check: set --exported-client to the exported client binary");
        }

        var logDir = CliDefaults.LogDir(args, "ANTRAX_PACKAGE_LOG_DIR", "logs/packages");
        Directory.CreateDirectory(logDir);
        var packaged = CliDefaults.OptionalFlagOrEnv(args, "packaged-server", "ANTRAX_PACKAGED_SERVER");
        var host = CliDefaults.Host(args);
        var port = CliDefaults.PortText(args);
        System.Diagnostics.Process? packagedProcess = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(packaged))
            {
                if (!File.Exists(packaged))
                {
                    throw new CliException("exported-client-check: packaged server not found: " + packaged);
                }

                packagedProcess = ProcessRunner.StartBackground(
                    packaged,
                    [],
                    Path.Combine(logDir, "exported-server.log"),
                    new Dictionary<string, string?>
                    {
                        ["ANTRAX_HOST"] = host,
                        ["ANTRAX_PORT"] = port,
                        ["ANTRAX_JOIN_CODE"] = null,
                    });
            }
            else
            {
                var startLog = Path.Combine(logDir, "exported-server-start.log");
                var original = Console.Out;
                using var writer = new StringWriter();
                int code;
                try
                {
                    Console.SetOut(writer);
                    var harnessLogDir = CliDefaults.HarnessLogDir(args);
                    code = ServerClientCommands.StartServerCore(args, null, null, null, echo: true, logDir: harnessLogDir);
                }
                finally
                {
                    Console.SetOut(original);
                }

                File.WriteAllText(startLog, writer.ToString());
                Console.Write(writer.ToString());
                if (code != 0)
                {
                    return code;
                }
            }

            var ready = false;
            for (var i = 0; i < 50; i++)
            {
                if (!string.IsNullOrWhiteSpace(packaged))
                {
                    if (TextScan.Contains(Path.Combine(logDir, "exported-server.log"), "SERVER_READY"))
                    {
                        ready = true;
                        break;
                    }

                    if (packagedProcess is not null && !ProcessRunner.IsAlive(packagedProcess.Id))
                    {
                        Console.Error.WriteLine("Packaged server failed to start. See " + Path.Combine(logDir, "exported-server.log"));
                        TextScan.Dump(Path.Combine(logDir, "exported-server.log"));
                        return 1;
                    }
                }
                else if (TextScan.Contains(Path.Combine(CliDefaults.HarnessLogDir(args), "server.log"), "SERVER_READY"))
                {
                    ready = true;
                    break;
                }

                Thread.Sleep(100);
            }

            if (!ready)
            {
                throw new CliException("Timed out waiting for SERVER_READY");
            }

            MakeExecutable(client);
            var clientLog = Path.Combine(logDir, "exported-client.log");
            var result = ProcessRunner.Run(
                client,
                ["--headless"],
                environment: new Dictionary<string, string?>
                {
                    ["ANTRAX_HOST"] = host,
                    ["ANTRAX_PORT"] = port,
                    ["ANTRAX_JOIN_CODE"] = null,
                    ["ANTRAX_FINGERPRINT"] = Antrax.Rpc.RpcFingerprintPin.TryReadFromFile(
                        string.IsNullOrWhiteSpace(packaged)
                            ? Path.Combine(CliDefaults.HarnessLogDir(args), "server.log")
                            : Path.Combine(logDir, "exported-server.log")),
                    ["ANTRAX_SERVER_LOG"] = string.IsNullOrWhiteSpace(packaged)
                        ? Path.Combine(CliDefaults.HarnessLogDir(args), "server.log")
                        : Path.Combine(logDir, "exported-server.log"),
                },
                timeoutSeconds: 60,
                stdoutPath: clientLog);
            var serverLog = string.IsNullOrWhiteSpace(packaged)
                ? Path.Combine(CliDefaults.HarnessLogDir(args), "server.log")
                : Path.Combine(logDir, "exported-server.log");
            if (result.ExitCode == 0
                && TextScan.Contains(clientLog, "HARNESS_OK")
                && TextScan.Contains(serverLog, "JOIN_ACK")
                && TextScan.Contains(serverLog, "PONG"))
            {
                Console.WriteLine("EXPORTED_CLIENT_CHECK_OK");
                Console.WriteLine("client=" + client);
                Console.WriteLine("logs=" + logDir);
                return 0;
            }

            Console.Error.WriteLine($"Exported client check failed (exit {result.ExitCode}). See {clientLog}");
            TextScan.Dump(clientLog);
            return 1;
        }
        finally
        {
            if (packagedProcess is not null)
            {
                ProcessRunner.KillTree(packagedProcess);
                packagedProcess.Dispose();
            }

            ServerClientCommands.StopServerCore(CliDefaults.HarnessLogDir(args));
        }
    }

    public static int AssertNoJoinCode(ParsedArgs args)
    {
        if (args.Positionals.Count < 1)
        {
            Console.Error.WriteLine("usage: dotnet run --project src/Antrax.Cli -- assert-no-join-code path [path...]");
            return 1;
        }

        foreach (var path in args.Positionals)
        {
            ScanPath(path);
        }

        Console.WriteLine("PACKAGE_JOIN_CODE_ABSENT");
        return 0;
    }

    internal static void AssertNoJoinCodePaths(IEnumerable<string> paths, LogFile? log)
    {
        foreach (var path in paths)
        {
            ScanPath(path);
        }

        if (log is null)
        {
            Console.WriteLine("PACKAGE_JOIN_CODE_ABSENT");
        }
        else
        {
            log.Tee("PACKAGE_JOIN_CODE_ABSENT");
        }
    }

    private static void ScanPath(string path)
    {
        if (Directory.Exists(path))
        {
            foreach (var file in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
            {
                ScanFile(file);
            }

            return;
        }

        if (!File.Exists(path))
        {
            throw new CliException("assert-no-join-code: missing " + path);
        }

        if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            var tmp = Directory.CreateTempSubdirectory("antrax-scan-");
            try
            {
                ZipFile.ExtractToDirectory(path, tmp.FullName);
                ScanPath(tmp.FullName);
            }
            finally
            {
                tmp.Delete(recursive: true);
            }

            return;
        }

        if (path.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase))
        {
            var tmp = Directory.CreateTempSubdirectory("antrax-scan-");
            try
            {
                ExtractTarGz(path, tmp.FullName);
                ScanPath(tmp.FullName);
            }
            finally
            {
                tmp.Delete(recursive: true);
            }

            return;
        }

        ScanFile(path);
    }

    private static void ScanFile(string file)
    {
        var text = File.ReadAllText(file, Encoding.Latin1);
        if (text.Contains("ANTRAX_JOIN_CODE=", StringComparison.Ordinal))
        {
            throw new CliException("assert-no-join-code: " + file + " contains ANTRAX_JOIN_CODE=");
        }

        if (Regex.IsMatch(text, "\"joinCode\"\\s*:\\s*\"[^\"]+\""))
        {
            throw new CliException("assert-no-join-code: " + file + " contains a joinCode value");
        }
    }

    private static void AppendGodot(LogFile log, string godot, string[] arguments, Dictionary<string, string?> env)
    {
        var result = ProcessRunner.Run(godot, arguments, environment: env);
        log.Append(result.Output);
        if (result.ExitCode != 0)
        {
            throw new CliException("Godot export failed. See " + log.Path, result.ExitCode);
        }
    }

    private static void RequireFile(string path, string logDir)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            throw new CliException("build-packages: missing " + path + Environment.NewLine + "See " + Path.Combine(logDir, "packages.log"));
        }
    }

    private static void MakeExecutable(string path)
    {
        if (!OperatingSystem.IsWindows() && File.Exists(path))
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        }
    }

    private static void CreateTarGz(string sourceDir, string destination)
    {
        var tar = ProcessRunner.Run("tar", ["-C", sourceDir, "-czf", destination, "."]);
        if (tar.ExitCode != 0)
        {
            throw new CliException(tar.Output);
        }
    }

    private static void ExtractTarGz(string archive, string destination)
    {
        var tar = ProcessRunner.Run("tar", ["-xzf", archive, "-C", destination]);
        if (tar.ExitCode != 0)
        {
            throw new CliException(tar.Output);
        }
    }
}
