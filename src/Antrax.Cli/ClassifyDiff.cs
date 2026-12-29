namespace Antrax.Cli;

internal static class ClassifyDiff
{
    public static int Run(ParsedArgs args)
    {
        string? baseRev = args.Positionals.Count > 0 ? args.Positionals[0] : args.Get("base");
        string? headRev = args.Positionals.Count > 1 ? args.Positionals[1] : args.Get("head");
        if (args.Positionals.Count is not 0 and not 2)
        {
            Console.Error.WriteLine("usage: dotnet run --project src/Antrax.Cli -- classify-diff [base] [head]");
            return 1;
        }

        if ((args.Has("base") || args.Has("head")) && args.Positionals.Count != 0)
        {
            Console.Error.WriteLine("usage: dotnet run --project src/Antrax.Cli -- classify-diff [base] [head]");
            return 1;
        }

        if (args.Has("base") ^ args.Has("head"))
        {
            Console.Error.WriteLine("usage: dotnet run --project src/Antrax.Cli -- classify-diff [base] [head]");
            return 1;
        }

        var skipAnalysis = false;
        var skipTests = false;
        var changedFiles = string.Empty;
        var reason = string.Empty;
        var diffMode = "three-dot";

        void Emit()
        {
            Console.WriteLine("CI_CLASSIFY_FILES<<EOF");
            if (!string.IsNullOrEmpty(changedFiles))
            {
                Console.WriteLine(changedFiles.TrimEnd());
            }

            Console.WriteLine("EOF");
            Console.WriteLine("skip_analysis=" + (skipAnalysis ? "true" : "false"));
            Console.WriteLine("skip_tests=" + (skipTests ? "true" : "false"));
            Console.WriteLine("reason=" + reason);
            var outputPath = FirstNonEmpty(args.Get("github-output"), Environment.GetEnvironmentVariable("GITHUB_OUTPUT"));
            if (!string.IsNullOrEmpty(outputPath))
            {
                File.AppendAllText(
                    outputPath,
                    "skip_analysis=" + (skipAnalysis ? "true" : "false") + Environment.NewLine
                    + "skip_tests=" + (skipTests ? "true" : "false") + Environment.NewLine
                    + "reason=" + reason + Environment.NewLine);
            }
        }

        int FailClosed(string message)
        {
            skipAnalysis = false;
            skipTests = false;
            reason = message;
            Console.Error.WriteLine("CI classification failed closed: " + reason);
            Emit();
            return 0;
        }

        if (args.Positionals.Count == 2 || (args.Has("base") && args.Has("head")))
        {
            // base and head already set
        }
        else
        {
            var eventName = FirstNonEmpty(args.Get("event"), Environment.GetEnvironmentVariable("GITHUB_EVENT_NAME"), Environment.GetEnvironmentVariable("ANTRAX_CI_EVENT"))
                ?? string.Empty;
            if (eventName == "pull_request")
            {
                baseRev = FirstNonEmpty(args.Get("pr-base"), Environment.GetEnvironmentVariable("ANTRAX_CI_PR_BASE"));
                headRev = FirstNonEmpty(args.Get("pr-head"), Environment.GetEnvironmentVariable("ANTRAX_CI_PR_HEAD"));
                diffMode = "three-dot";
            }
            else if (eventName == "push")
            {
                var before = FirstNonEmpty(args.Get("push-before"), Environment.GetEnvironmentVariable("ANTRAX_CI_PUSH_BEFORE")) ?? string.Empty;
                headRev = FirstNonEmpty(args.Get("sha"), Environment.GetEnvironmentVariable("ANTRAX_CI_SHA"), Environment.GetEnvironmentVariable("GITHUB_SHA"))
                    ?? "HEAD";
                if (string.IsNullOrEmpty(before) || before == "0000000000000000000000000000000000000000")
                {
                    ProcessRunner.Run("git", ["fetch", "--no-tags", "origin", "master"]);
                    var originMaster = ProcessRunner.Run("git", ["rev-parse", "--verify", "origin/master"]);
                    if (originMaster.ExitCode == 0)
                    {
                        var mergeBase = ProcessRunner.Run("git", ["merge-base", "origin/master", headRev]);
                        baseRev = mergeBase.ExitCode == 0 ? mergeBase.Output.Trim() : originMaster.Output.Trim();
                        diffMode = "three-dot";
                    }
                    else
                    {
                        return FailClosed("push has no before commit and origin/master is missing");
                    }
                }
                else
                {
                    baseRev = before;
                    diffMode = "two-dot";
                }
            }
            else
            {
                var originMaster = ProcessRunner.Run("git", ["rev-parse", "--verify", "origin/master"]);
                if (originMaster.ExitCode == 0)
                {
                    baseRev = "origin/master";
                    headRev = "HEAD";
                    diffMode = "three-dot";
                }
                else
                {
                    return FailClosed("no base and head were given");
                }
            }
        }

        if (string.IsNullOrWhiteSpace(baseRev) || string.IsNullOrWhiteSpace(headRev))
        {
            return FailClosed("base or head commit is missing");
        }

        if (!EnsureCommit(baseRev) || !EnsureCommit(headRev))
        {
            return FailClosed($"could not resolve base {baseRev} or head {headRev}");
        }

        ProcessResult diff;
        if (diffMode == "two-dot")
        {
            diff = ProcessRunner.Run("git", ["diff", "--name-only", "--no-renames", baseRev, headRev]);
            if (diff.ExitCode != 0)
            {
                return FailClosed($"git diff {baseRev} {headRev} failed");
            }
        }
        else
        {
            diff = ProcessRunner.Run("git", ["diff", "--name-only", "--no-renames", baseRev + "..." + headRev]);
            if (diff.ExitCode != 0)
            {
                return FailClosed($"git diff {baseRev}...{headRev} failed");
            }
        }

        changedFiles = diff.Output;
        var hasCode = false;
        var hasTestPath = false;
        foreach (var raw in changedFiles.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (IsTestPath(raw))
            {
                hasTestPath = true;
            }

            if (IsDocumentationPath(raw))
            {
                continue;
            }

            hasCode = true;
        }

        skipAnalysis = !hasCode;
        skipTests = !hasTestPath;
        if (skipTests && skipAnalysis)
        {
            reason = "diff changes no code file and touches no test path";
        }
        else if (skipTests)
        {
            reason = "diff touches no test path";
        }
        else if (skipAnalysis)
        {
            reason = "test path change runs the unit and end-to-end tests";
        }
        else
        {
            reason = "test path change runs static analysis and the unit and end-to-end tests";
        }

        Emit();
        return 0;
    }

    internal static bool IsDocumentationPath(string path)
    {
        return path == "README.md"
            || (path.StartsWith("docs/", StringComparison.Ordinal) && path.EndsWith(".md", StringComparison.Ordinal))
            || path.StartsWith(".cursor/skills/", StringComparison.Ordinal)
            || path.StartsWith(".agents/skills/", StringComparison.Ordinal)
            || path == ".cursor/agents/code-review.md"
            || path == ".cursor/rules/pre-pr-review.mdc";
    }

    internal static bool IsTestPath(string path)
    {
        return path.StartsWith("src/", StringComparison.Ordinal)
            || path.StartsWith("client/", StringComparison.Ordinal)
            || path.StartsWith("tests/", StringComparison.Ordinal)
            || path == "Antrax.slnx"
            || path == "Directory.Build.props"
            || path == "global.json";
    }

    private static string? FirstNonEmpty(params string?[] values)
    {
        foreach (var value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return null;
    }

    private static bool EnsureCommit(string rev)
    {
        var exists = ProcessRunner.Run("git", ["cat-file", "-e", rev + "^{commit}"]);
        if (exists.ExitCode == 0)
        {
            return true;
        }

        ProcessRunner.Run("git", ["fetch", "--no-tags", "origin", rev]);
        exists = ProcessRunner.Run("git", ["cat-file", "-e", rev + "^{commit}"]);
        return exists.ExitCode == 0;
    }
}
