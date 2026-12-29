namespace Antrax.Cli;

internal static class ArgParser
{
    public static bool IsHelpToken(string token)
    {
        return token is "-h" or "--help" or "help";
    }

    public static ParsedArgs Parse(CommandSpec command, IReadOnlyList<string> args)
    {
        var byLong = command.Parameters.ToDictionary(p => p.LongName, StringComparer.Ordinal);
        var byShort = command.Parameters
            .Where(p => p.ShortName is not null)
            .ToDictionary(p => p.ShortName!, StringComparer.Ordinal);

        var values = new Dictionary<string, string?>(StringComparer.Ordinal);
        var present = new HashSet<string>(StringComparer.Ordinal);
        var positionals = new List<string>();

        for (var i = 0; i < args.Count; i++)
        {
            var token = args[i];
            if (token == "--")
            {
                positionals.AddRange(args.Skip(i + 1));
                break;
            }

            if (token is "-h" or "--help")
            {
                present.Add("help");
                continue;
            }

            ParameterSpec? spec = null;
            string? inline = null;
            if (token.StartsWith("--", StringComparison.Ordinal))
            {
                var body = token[2..];
                var eq = body.IndexOf('=', StringComparison.Ordinal);
                var name = eq >= 0 ? body[..eq] : body;
                inline = eq >= 0 ? body[(eq + 1)..] : null;
                if (!byLong.TryGetValue(name, out spec))
                {
                    throw new CliException($"Unknown flag --{name} for {command.Name}. Run help {command.Name}.");
                }
            }
            else if (token.StartsWith('-') && token.Length > 1 && token != "-")
            {
                var name = token[1..];
                if (!byShort.TryGetValue(name, out spec))
                {
                    throw new CliException($"Unknown flag {token} for {command.Name}. Run help {command.Name}.");
                }
            }

            if (spec is null)
            {
                positionals.Add(token);
                continue;
            }

            present.Add(spec.LongName);
            if (!spec.TakesValue)
            {
                values[spec.LongName] = "true";
                continue;
            }

            if (inline is not null)
            {
                values[spec.LongName] = inline;
                continue;
            }

            if (i + 1 >= args.Count)
            {
                throw new CliException($"Flag --{spec.LongName} needs a value.");
            }

            i++;
            values[spec.LongName] = args[i];
        }

        return new ParsedArgs(command, positionals, values, present);
    }
}
