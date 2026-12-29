namespace Antrax.Cli;

internal static class JoinCode
{
    public const int MinimumLength = 8;

    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return value.Trim();
    }

    public static string? FromArgs(ParsedArgs args)
    {
        if (args.Has("join-code"))
        {
            return Normalize(args.Get("join-code"));
        }

        return Normalize(Environment.GetEnvironmentVariable("ANTRAX_JOIN_CODE"));
    }

    public static bool IsSet(ParsedArgs args)
    {
        return FromArgs(args) is not null;
    }

    public static void RequireMinimum(string? code, string command)
    {
        if (code is null)
        {
            throw new CliException($"{command}: --join-code is required and is passed in at start");
        }

        if (code.Length < MinimumLength)
        {
            throw new CliException($"{command}: --join-code must be at least {MinimumLength} characters");
        }
    }

    public static void RefuseIfSet(ParsedArgs args, string message)
    {
        if (IsSet(args))
        {
            throw new CliException(message);
        }
    }
}
