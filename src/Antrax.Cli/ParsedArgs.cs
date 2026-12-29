using System.Globalization;

namespace Antrax.Cli;

internal sealed class ParsedArgs
{
    private readonly Dictionary<string, string?> _values;
    private readonly HashSet<string> _present;

    public ParsedArgs(
        CommandSpec command,
        IReadOnlyList<string> positionals,
        Dictionary<string, string?> values,
        HashSet<string> present)
    {
        Command = command;
        Positionals = positionals;
        _values = values;
        _present = present;
    }

    public CommandSpec Command { get; }

    public IReadOnlyList<string> Positionals { get; }

    public bool Has(string longName) => _present.Contains(longName);

    public string? Get(string longName)
    {
        return _values.TryGetValue(longName, out var value) ? value : null;
    }

    public string GetOrDefault(string longName, string fallback)
    {
        var value = Get(longName);
        return string.IsNullOrWhiteSpace(value) ? fallback : value;
    }

    public int GetInt(string longName, int fallback, int min, int max)
    {
        var raw = Get(longName);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return fallback;
        }

        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) || value < min || value > max)
        {
            throw new CliException($"Invalid --{longName}: {raw} (expected {min} to {max})");
        }

        return value;
    }
}
