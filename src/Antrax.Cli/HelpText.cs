using System.Text;

namespace Antrax.Cli;

internal static class HelpText
{
    public const string Invoke = "dotnet run --project src/Antrax.Cli --";

    public static string Overview(IReadOnlyList<CommandSpec> commands)
    {
        var builder = new StringBuilder();
        builder.AppendLine("Antrax developer CLI");
        builder.AppendLine();
        builder.AppendLine($"Invoke from the repo root: {Invoke} <command> [flags]");
        builder.AppendLine("Help: help, help <command>, --help, or -h");
        builder.AppendLine();
        builder.AppendLine("Commands:");
        foreach (var command in commands)
        {
            builder.AppendLine($"  {command.Name,-28} {command.Description}");
            if (!string.IsNullOrEmpty(command.PositionalUsage))
            {
                builder.AppendLine($"      {command.PositionalUsage}");
            }

            foreach (var parameter in command.Parameters)
            {
                var names = parameter.ShortName is null
                    ? $"--{parameter.LongName}"
                    : $"--{parameter.LongName}, -{parameter.ShortName}";
                builder.AppendLine($"      {names}: {parameter.Description}");
            }

            builder.AppendLine("      --help, -h: Show this command's help.");
        }

        builder.AppendLine();
        builder.AppendLine("Every command accepts --help and -h. Run help <command> for one command.");
        return builder.ToString();
    }

    public static string ForCommand(CommandSpec command)
    {
        var builder = new StringBuilder();
        builder.AppendLine(command.Name);
        builder.AppendLine($"  {command.Description}");
        builder.AppendLine();
        builder.Append("Usage: ");
        builder.Append(Invoke);
        builder.Append(' ');
        builder.Append(command.Name);
        if (!string.IsNullOrEmpty(command.PositionalUsage))
        {
            builder.Append(' ');
            builder.Append(command.PositionalUsage);
        }

        builder.AppendLine(" [flags]");
        builder.AppendLine();
        builder.AppendLine("Parameters:");
        if (!string.IsNullOrEmpty(command.PositionalUsage))
        {
            builder.AppendLine($"  {command.PositionalUsage}");
            builder.AppendLine("      Positional arguments.");
        }

        foreach (var parameter in command.Parameters)
        {
            var names = parameter.ShortName is null
                ? $"--{parameter.LongName}"
                : $"--{parameter.LongName}, -{parameter.ShortName}";
            var required = parameter.Required ? " Required." : string.Empty;
            var fallback = parameter.DefaultValue is null ? string.Empty : $" Default: {parameter.DefaultValue}.";
            var secret = parameter.Secret ? " The value is never printed." : string.Empty;
            builder.AppendLine($"  {names}");
            builder.AppendLine($"      {parameter.Description}{required}{fallback}{secret}");
        }

        builder.AppendLine("  --help, -h");
        builder.AppendLine("      Show this help.");
        return builder.ToString();
    }
}
