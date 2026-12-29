using Antrax.Cli;

return CliApp.Run(args);

internal static class CliApp
{
    public static int Run(string[] args)
    {
        try
        {
            if (args.Length == 0 || ArgParser.IsHelpToken(args[0]) && args.Length == 1)
            {
                Console.Write(HelpText.Overview(CommandCatalog.Commands));
                return 0;
            }

            if (args[0] is "-h" or "--help")
            {
                if (args.Length == 1)
                {
                    Console.Write(HelpText.Overview(CommandCatalog.Commands));
                    return 0;
                }

                var helpTarget = CommandCatalog.Find(args[1]);
                if (helpTarget is null)
                {
                    Console.Error.WriteLine("Unknown command: " + args[1]);
                    return 1;
                }

                Console.Write(HelpText.ForCommand(helpTarget));
                return 0;
            }

            var commandName = args[0] == "help" ? "help" : args[0];
            var command = CommandCatalog.Find(commandName);
            if (command is null)
            {
                Console.Error.WriteLine("Unknown command: " + commandName);
                Console.Error.WriteLine("Run: " + HelpText.Invoke + " help");
                return 1;
            }

            var parsed = ArgParser.Parse(command, args.Skip(1).ToArray());
            if (parsed.Has("help"))
            {
                Console.Write(HelpText.ForCommand(command));
                return 0;
            }

            return command.Handler(parsed);
        }
        catch (CliException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return ex.ExitCode;
        }
    }
}
