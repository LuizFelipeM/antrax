namespace Antrax.Cli;

internal static class WikiCommand
{
    public static int Export(ParsedArgs args)
    {
        var output = args.Positionals.Count > 0
            ? RepoPaths.Resolve(args.Positionals[0])
            : args.Has("output")
                ? RepoPaths.Resolve(args.Get("output")!)
                : RepoPaths.Combine("logs", "wiki-export");

        if (Directory.Exists(output))
        {
            Directory.Delete(output, recursive: true);
        }

        Directory.CreateDirectory(output);
        File.Copy(RepoPaths.Combine("docs", "index.md"), Path.Combine(output, "Home.md"));
        foreach (var page in new[]
                 {
                     "game-concept", "tests", "harness", "commits", "architecture", "contract-and-seams", "two-player-session", "session-up-to-3v3",
                     "lobby", "reconnect", "client-lobby", "godot-rpc-facade", "packages", "docker", "match-and-round-phases", "isometric-arena", "round-objective",
                     "combat-input-death", "character-skills", "economy-and-item-store", "match-hud", "snapshot-sync", "code-review", "publishing", "cli",
                 })
        {
            var source = RepoPaths.Combine("docs", page + ".md");
            if (File.Exists(source))
            {
                File.Copy(source, Path.Combine(output, page + ".md"));
            }
        }

        foreach (var path in Directory.GetFiles(output, "*.md"))
        {
            var text = File.ReadAllText(path);
            text = text.Replace("(index.md)", "(Home.md)", StringComparison.Ordinal);
            text = text.Replace("(index.md#", "(Home.md#", StringComparison.Ordinal);
            File.WriteAllText(path, text);
        }

        Console.WriteLine("Wiki export written to " + output);
        Console.WriteLine("This command does not push or publish. Review the files, then publish only if asked.");
        return 0;
    }
}
