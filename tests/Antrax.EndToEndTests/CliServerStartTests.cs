using System.Diagnostics;
using System.Text;

namespace Antrax.EndToEndTests;

public sealed class CliServerStartTests
{
    [Fact]
    public void HelpListsServerStartAndTheBuildAndRecreateFlags()
    {
        var overview = RunCli(["help"]);
        Assert.Equal(0, overview.ExitCode);
        Assert.Contains("server-start", overview.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("docker-start", overview.Output, StringComparison.Ordinal);
        Assert.Contains("--build", overview.Output, StringComparison.Ordinal);
        Assert.Contains("--recreate", overview.Output, StringComparison.Ordinal);
        Assert.Contains("--join-code", overview.Output, StringComparison.Ordinal);
        Assert.Contains("-jc", overview.Output, StringComparison.Ordinal);

        var command = RunCli(["help", "server-start"]);
        Assert.Equal(0, command.ExitCode);
        Assert.Contains("server-start", command.Output, StringComparison.Ordinal);
        Assert.Contains("--build", command.Output, StringComparison.Ordinal);
        Assert.Contains("--recreate", command.Output, StringComparison.Ordinal);
        Assert.Contains("--join-code, -jc", command.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("docker-start", command.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void DockerStartIsUnknownAndServerStartAcceptsBuildAndRecreate()
    {
        var renamed = RunCli(["docker-start", "--help"]);
        Assert.NotEqual(0, renamed.ExitCode);
        Assert.Contains("Unknown command: docker-start", renamed.Output, StringComparison.Ordinal);

        var flags = RunCli(["server-start", "--build", "--recreate"]);
        Assert.NotEqual(0, flags.ExitCode);
        Assert.DoesNotContain("Unknown flag", flags.Output, StringComparison.Ordinal);
        Assert.True(
            flags.Output.Contains("server-start: docker is required", StringComparison.Ordinal)
            || flags.Output.Contains("server-start: --join-code is required", StringComparison.Ordinal),
            flags.Output);
        Assert.DoesNotContain("docker-start", flags.Output, StringComparison.Ordinal);
    }

    private static (int ExitCode, string Output) RunCli(IReadOnlyList<string> arguments)
    {
        var root = FindRoot();
        var dll = Path.Combine(root, "src", "Antrax.Cli", "bin", "Debug", "net10.0", "Antrax.Cli.dll");
        Assert.True(File.Exists(dll), "Build the CLI before the end-to-end tests.");

        var start = new ProcessStartInfo
        {
            FileName = "dotnet",
            WorkingDirectory = root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add(dll);
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment.Remove("ANTRAX_JOIN_CODE");

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Failed to start the CLI.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        var output = new StringBuilder();
        output.Append(stdout.GetAwaiter().GetResult());
        output.Append(stderr.GetAwaiter().GetResult());
        return (process.ExitCode, output.ToString());
    }

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Antrax.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not find Antrax.slnx from the test output.");
    }
}
