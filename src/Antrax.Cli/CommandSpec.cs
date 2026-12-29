namespace Antrax.Cli;

internal sealed record CommandSpec(
    string Name,
    string Description,
    IReadOnlyList<ParameterSpec> Parameters,
    Func<ParsedArgs, int> Handler,
    string? PositionalUsage = null);
