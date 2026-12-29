namespace Antrax.Cli;

internal static class CliDefaults
{
    public static string Host(ParsedArgs args) => FlagOrEnv(args, "host", "ANTRAX_HOST", "127.0.0.1");

    public static string PortText(ParsedArgs args) => FlagOrEnv(args, "port", "ANTRAX_PORT", "17777");

    public static int Port(ParsedArgs args)
    {
        var raw = PortText(args);
        if (!int.TryParse(raw, out var port) || port < 1 || port > 65535)
        {
            throw new CliException($"Invalid --port: {raw}");
        }

        return port;
    }

    public static string ToolsDir(ParsedArgs args) => FlagOrEnv(args, "tools-dir", "ANTRAX_TOOLS_DIR", RepoPaths.HomeLocal());

    public static string? Godot(ParsedArgs args)
    {
        var value = FlagOrEnv(args, "godot", "GODOT", string.Empty);
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    public static string LogDir(ParsedArgs args, string envName, string relativeDefault)
    {
        var fallback = RepoPaths.Combine(relativeDefault.Split('/'));
        return RepoPaths.Resolve(FlagOrEnv(args, "log-dir", envName, fallback));
    }

    public static string HarnessLogDir(ParsedArgs args)
    {
        var fallback = RepoPaths.Combine("logs", "harness");
        if (args.Command.Name is "start-server" or "stop-server" or "run-client" or "check" or "session-check" or "roster-check" or "lobby-check" or "phase-check" or "arena-check" or "combat-check" or "bomb-check" or "match-check" or "client-lobby-check" or "match-hud-check" or "all-checks")
        {
            return LogDir(args, "ANTRAX_LOG_DIR", "logs/harness");
        }

        var env = Environment.GetEnvironmentVariable("ANTRAX_LOG_DIR");
        return string.IsNullOrWhiteSpace(env) ? fallback : RepoPaths.Resolve(env);
    }

    public static string FlagOrEnv(ParsedArgs args, string flag, string envName, string fallback)
    {
        if (args.Has(flag))
        {
            var flagged = args.Get(flag);
            return string.IsNullOrWhiteSpace(flagged) ? fallback : flagged;
        }

        var env = Environment.GetEnvironmentVariable(envName);
        return string.IsNullOrWhiteSpace(env) ? fallback : env;
    }

    public static string? OptionalFlagOrEnv(ParsedArgs args, string flag, string envName)
    {
        if (args.Has(flag))
        {
            return args.Get(flag);
        }

        var env = Environment.GetEnvironmentVariable(envName);
        return string.IsNullOrWhiteSpace(env) ? null : env;
    }
}
