namespace Antrax.Cli;

internal sealed record ParameterSpec(
    string LongName,
    string? ShortName,
    string Description,
    string? DefaultValue = null,
    bool Required = false,
    bool TakesValue = true,
    bool Secret = false);
