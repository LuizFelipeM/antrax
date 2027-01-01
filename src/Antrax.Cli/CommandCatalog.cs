namespace Antrax.Cli;

internal static class CommandCatalog
{
    private static readonly ParameterSpec Host = new("host", null, "Server bind address and client connect host. localhost is treated as 127.0.0.1.", "127.0.0.1");
    private static readonly ParameterSpec Port = new("port", "p", "UDP port, a whole number from 1 to 65535.", "17777");
    private static readonly ParameterSpec Join = new("join-code", "jc", "Join code. Trimmed. Empty counts as unset. A set code must be at least 8 characters.", Secret: true);
    private static readonly ParameterSpec HarnessLog = new("log-dir", "ld", "Harness log directory.", "logs/harness");
    private static readonly ParameterSpec Tools = new("tools-dir", "td", "Directory where ensure-tools installs Godot.", "~/.local");
    private static readonly ParameterSpec Godot = new("godot", "g", "Path to the Godot .NET binary. Must be executable when set.");
    private static readonly ParameterSpec ClientName = new("client-name", "cn", "Client display name.", "harness-client");
    private static readonly ParameterSpec ClockScale = new("clock-scale", "cs", "Debug-only server phase clock scale, a whole number from 1 to 60.");
    private static readonly ParameterSpec IdleScale = new("idle-scale", "is", "Debug-only idle timeout scale, a whole number from 1 to 60.");

    public static IReadOnlyList<CommandSpec> Commands { get; } =
    [
        new("help", "List every command, or show one command's description and parameters.",
            [],
            Help, "[command]"),
        new("install-git-hooks", "Point this clone at the tracked Conventional Commits hook.",
            [],
            ToolCommands.InstallGitHooks),
        new("analysis", "Install tools, build with recommended analyzers and warnings as errors, then verify dotnet format.",
            [
                new ParameterSpec("log-dir", "ld", "Analysis log directory.", "logs/analysis"),
                Tools,
                Godot,
            ],
            AnalysisTestCommands.Analysis),
        new("tests", "Build the solution and run the unit tests, then the end-to-end protocol tests.",
            [
                new ParameterSpec("log-dir", "ld", "Test log directory.", "logs/tests"),
                Tools,
                Godot,
            ],
            AnalysisTestCommands.Tests),
        new("classify-diff", "Classify a pull request or push diff so CI can skip analysis or the unit and end-to-end tests.",
            [
                new ParameterSpec("base", "b", "Base revision. Give this with --head, or give both as positionals."),
                new ParameterSpec("head", "hd", "Head revision. Give this with --base, or give both as positionals."),
                new ParameterSpec("event", "e", "CI event name. Used when base and head are omitted. pull_request or push."),
                new ParameterSpec("pr-base", "pb", "Pull request base commit."),
                new ParameterSpec("pr-head", "ph", "Pull request head commit."),
                new ParameterSpec("push-before", "pu", "Push before commit."),
                new ParameterSpec("sha", "s", "Push head commit."),
                new ParameterSpec("github-output", "go", "File that receives skip_analysis, skip_tests, and reason."),
            ],
            ClassifyDiff.Run, "[base] [head]"),
        new("ensure-tools", "Install the .NET 10 SDK and Godot 4.8 .NET on Linux when they are missing.",
            [Tools, Godot],
            ToolCommands.EnsureTools),
        new("resolve-godot", "Print the Godot .NET binary path.",
            [Tools, Godot],
            ToolCommands.ResolveGodot),
        new("check", "Build, start the server, run one headless client, and require join ack plus ping/pong.",
            HarnessCommon(),
            HarnessEarlyChecks.Check),
        new("session-check", "Run the one-client check, then prove two headless clients share one server session.",
            HarnessCommon(),
            HarnessEarlyChecks.Session),
        new("roster-check", "Run the earlier checks, then prove six clients share one session and a disconnect leaves five.",
            HarnessCommon(),
            HarnessEarlyChecks.Roster),
        new("lobby-check", "Run the earlier checks, then prove lobby assignment, ready-up, even starts, odd-count stay, seventh-join refusal, late join, and disconnects.",
            HarnessCommon(),
            HarnessLobbyCheck.Run),
        new("phase-check", "Run the earlier checks, then prove names, unused ids, idle timeout, phase clock, side swap, first to 3, and late-join wait.",
            [.. HarnessCommon(), new ParameterSpec("test-scale", "ts", "Phase clock override for phase scenarios.", "10"), new ParameterSpec("test-idle-scale", "ti", "Idle timeout scale override.", "20")],
            HarnessPhaseCheck.Run),
        new("arena-check", "Run the earlier checks, then prove the isometric camera, map, WASD, aim, walls, cover, late join, swap spawns, and live-round disconnect.",
            [.. HarnessCommon(), new ParameterSpec("test-scale", "ts", "Phase clock override for phase scenarios. Arena movement stays real time.", "10")],
            HarnessArenaCheck.Run),
        new("combat-check", "Run the arena check, then prove character picks, speeds, attacks, cover, friendly fire off, death, and elimination.",
            [.. HarnessCommon(), new ParameterSpec("combat-scale", "cb", "Combat-check phase clock.", "4")],
            HarnessLaterChecks.Combat),
        new("bomb-check", "Run the combat check, then prove bomb spawn, pickup, throw, plant, defuse, interrupts, drops, that eliminating protect after a plant does not end the round, secure, and the timer around a plant.",
            [.. HarnessCommon(), new ParameterSpec("bomb-scale", "bs", "Bomb-check main-match phase clock.", "4"), new ParameterSpec("bomb-timer-scale", "bt", "Bomb-check timer-match phase clock.", "10")],
            HarnessLaterChecks.Bomb),
        new("match-check", "Run the bomb check, then play a full 1v1 match and a full 3v3 match from lobby back to lobby.",
            [.. HarnessCommon(), new ParameterSpec("match-scale", "ms", "Match-check phase clock. Whole number from 1 to 8.", "6")],
            HarnessLaterChecks.Match),
        new("client-lobby-check", "Run the match check, then prove the windowed client lobby logic, including join-code refusal and a public bind without a code.",
            [.. HarnessCommon(), new ParameterSpec("test-scale", "ts", "Phase clock for the return-to-lobby scenario.", "10")],
            HarnessLaterChecks.ClientLobby),
        new("match-hud-check", "Run the client-lobby check, then prove match HUD timing, score mapping, team colors, spectating, and refused-action feedback.",
            [.. HarnessCommon(), new ParameterSpec("hud-scale", "hs", "Match-HUD check phase clock. Whole number from 1 to 20.", "10")],
            HarnessLaterChecks.MatchHud),
        new("all-checks", "Run every Godot harness check once and require every check success line.",
            [
                .. HarnessCommon(),
                new ParameterSpec("test-scale", "ts", "Phase clock override used by chained checks.", "10"),
                new ParameterSpec("test-idle-scale", "ti", "Idle timeout scale used by the phase check.", "20"),
                new ParameterSpec("combat-scale", "cb", "Combat-check phase clock.", "4"),
                new ParameterSpec("bomb-scale", "bs", "Bomb-check main-match phase clock.", "4"),
                new ParameterSpec("bomb-timer-scale", "bt", "Bomb-check timer-match phase clock.", "10"),
                new ParameterSpec("match-scale", "ms", "Match-check phase clock. Whole number from 1 to 8.", "6"),
                new ParameterSpec("hud-scale", "hs", "Match-HUD check phase clock. Whole number from 1 to 20.", "10"),
            ],
            HarnessLaterChecks.AllChecks),
        new("start-server", "Build the Debug server and start it in the background.",
            [Host, Port, Join, HarnessLog, ClockScale, IdleScale],
            ServerClientCommands.StartServer),
        new("stop-server", "Stop the background server recorded in server.pid.",
            [HarnessLog],
            ServerClientCommands.StopServer),
        new("run-client", "Build the client and run one headless round-trip. Start the server first.",
            [Host, Port, Join, HarnessLog, Tools, Godot, ClientName],
            ServerClientCommands.RunClient),
        new("install-export-templates", "Download the Godot 4.8 .NET export templates, or copy a local .tpz, check SHA-512, and install them.",
            [
                new ParameterSpec("templates-dir", "et", "Install location for Godot export templates.", "~/.local/share/godot/export_templates/4.8.stable.mono"),
                new ParameterSpec("templates-tpz", "tz", "Optional local .tpz archive."),
            ],
            PackageCommands.InstallExportTemplates, "[tpz-path]"),
        new("build-packages", "Install tools and export templates, export Windows and Linux clients, publish the Ubuntu server, and write archives to dist/.",
            [
                new ParameterSpec("log-dir", "ld", "Package log directory.", "logs/packages"),
                Tools,
                Godot,
                new ParameterSpec("templates-dir", "et", "Install location for Godot export templates.", "~/.local/share/godot/export_templates/4.8.stable.mono"),
                new ParameterSpec("templates-tpz", "tz", "Optional local .tpz passed to template install."),
                Join,
            ],
            PackageCommands.BuildPackages),
        new("exported-client-check", "Start a server and run the one-client round-trip against an exported client in headless mode.",
            [
                new ParameterSpec("exported-client", "ec", "Path to an exported client binary.", Required: true),
                new ParameterSpec("packaged-server", "ps", "Optional packaged Ubuntu server binary. When unset, the check starts the server from source."),
                Host,
                Port,
                new ParameterSpec("log-dir", "ld", "Package log directory.", "logs/packages"),
            ],
            PackageCommands.ExportedClientCheck),
        new("assert-no-join-code", "Fail if a file, directory, zip, or tar.gz contains a join-code value.",
            [],
            PackageCommands.AssertNoJoinCode, "path [path...]"),
        new("server-start", "Build the Ubuntu server image if missing and run it in the foreground on host port 17777.",
            [
                Join with { Required = true },
                new ParameterSpec("image", "i", "Local Docker image tag.", "antrax-server"),
                new ParameterSpec("name", "n", "Container name.", "antrax-server"),
                new ParameterSpec("build", null, "Rebuild the Ubuntu server image before start, even when that image already exists. Maps to Docker Compose --build by always running docker build.", TakesValue: false),
                new ParameterSpec("recreate", null, "Remove an existing container with the same name, then start a new one. Maps to Docker Compose --force-recreate.", TakesValue: false),
            ],
            DockerCommands.Start),
        new("docker-check", "Build the Ubuntu server image and prove a matching join is accepted while a missing or wrong code is refused.",
            [
                new ParameterSpec("log-dir", "ld", "Docker image-check log directory.", "logs/docker"),
                new ParameterSpec("image", "i", "Local Docker image tag.", "antrax-server"),
                Join,
            ],
            DockerCommands.Check),
        new("export-wiki", "Copy wiki-shaped Markdown into an output directory. Does not push or publish.",
            [new ParameterSpec("output", "o", "Output directory.", "logs/wiki-export")],
            WikiCommand.Export, "[output-dir]"),
    ];

    public static CommandSpec? Find(string name)
    {
        return Commands.FirstOrDefault(command => string.Equals(command.Name, name, StringComparison.Ordinal));
    }

    private static ParameterSpec[] HarnessCommon() => [Host, Port, HarnessLog, Tools, Godot];

    private static int Help(ParsedArgs args)
    {
        if (args.Positionals.Count == 0)
        {
            Console.Write(HelpText.Overview(Commands));
            return 0;
        }

        var command = Find(args.Positionals[0]);
        if (command is null)
        {
            throw new CliException("Unknown command: " + args.Positionals[0]);
        }

        Console.Write(HelpText.ForCommand(command));
        return 0;
    }
}
