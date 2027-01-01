using Antrax.Cli;

namespace Antrax.UnitTests;

public sealed class CliCommandTests
{
    [Fact]
    public void HelpOverviewListsEveryCommandAndDescription()
    {
        var text = HelpText.Overview(CommandCatalog.Commands);
        foreach (var command in CommandCatalog.Commands)
        {
            Assert.Contains(command.Name, text, StringComparison.Ordinal);
            Assert.Contains(command.Description, text, StringComparison.Ordinal);
            if (!string.IsNullOrEmpty(command.PositionalUsage))
            {
                Assert.Contains(command.PositionalUsage, text, StringComparison.Ordinal);
            }

            foreach (var parameter in command.Parameters)
            {
                Assert.Contains("--" + parameter.LongName, text, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void HelpForEachCommandListsEveryParameter()
    {
        foreach (var command in CommandCatalog.Commands)
        {
            var text = HelpText.ForCommand(command);
            Assert.Contains(command.Description, text, StringComparison.Ordinal);
            Assert.Contains("--help, -h", text, StringComparison.Ordinal);
            if (!string.IsNullOrEmpty(command.PositionalUsage))
            {
                Assert.Contains(command.PositionalUsage, text, StringComparison.Ordinal);
            }
            foreach (var parameter in command.Parameters)
            {
                Assert.Contains("--" + parameter.LongName, text, StringComparison.Ordinal);
                if (parameter.ShortName is not null)
                {
                    Assert.Contains("-" + parameter.ShortName, text, StringComparison.Ordinal);
                }
            }
        }
    }

    [Fact]
    public void JoinCodeUsesLongAndShortFlags()
    {
        var start = CommandCatalog.Find("start-server");
        Assert.NotNull(start);
        var join = start!.Parameters.Single(parameter => parameter.LongName == "join-code");
        Assert.Equal("jc", join.ShortName);
        Assert.True(join.Secret);
        Assert.Contains("--join-code, -jc", HelpText.ForCommand(start), StringComparison.Ordinal);
        Assert.DoesNotContain("replace-with-your-code", HelpText.ForCommand(start), StringComparison.Ordinal);

        var serverStart = CommandCatalog.Find("server-start");
        Assert.NotNull(serverStart);
        var serverJoin = serverStart!.Parameters.Single(parameter => parameter.LongName == "join-code");
        Assert.Equal("jc", serverJoin.ShortName);
        Assert.True(serverJoin.Secret);
        Assert.Contains("--join-code, -jc", HelpText.ForCommand(serverStart), StringComparison.Ordinal);
    }

    [Fact]
    public void ServerStartReplacesDockerStartAndListsBuildAndRecreateFlags()
    {
        Assert.Null(CommandCatalog.Find("docker-start"));
        var command = CommandCatalog.Find("server-start");
        Assert.NotNull(command);
        Assert.Contains("server-start", HelpText.Overview(CommandCatalog.Commands), StringComparison.Ordinal);
        Assert.DoesNotContain("docker-start", HelpText.Overview(CommandCatalog.Commands), StringComparison.Ordinal);
        Assert.Contains(command!.Description, HelpText.ForCommand(command), StringComparison.Ordinal);

        var build = command.Parameters.Single(parameter => parameter.LongName == "build");
        var recreate = command.Parameters.Single(parameter => parameter.LongName == "recreate");
        Assert.False(build.TakesValue);
        Assert.False(recreate.TakesValue);
        Assert.Contains("--build", HelpText.ForCommand(command), StringComparison.Ordinal);
        Assert.Contains("--recreate", HelpText.ForCommand(command), StringComparison.Ordinal);
        Assert.Contains("--join-code", HelpText.ForCommand(command), StringComparison.Ordinal);

        var parsed = ArgParser.Parse(command, ["--join-code", "abcdefgh", "--build", "--recreate"]);
        Assert.True(parsed.Has("join-code"));
        Assert.True(parsed.Has("build"));
        Assert.True(parsed.Has("recreate"));
        var shortJoin = ArgParser.Parse(command, ["-jc", "abcdefgh", "--build"]);
        Assert.True(shortJoin.Has("join-code"));
        Assert.True(shortJoin.Has("build"));
    }

    [Fact]
    public void ServerStartBuildAndRecreateChooseTheDockerOperations()
    {
        Assert.True(DockerCommands.ShouldBuildImage(imageExists: false, buildRequested: false));
        Assert.False(DockerCommands.ShouldBuildImage(imageExists: true, buildRequested: false));
        Assert.True(DockerCommands.ShouldBuildImage(imageExists: true, buildRequested: true));
        Assert.True(DockerCommands.ShouldBuildImage(imageExists: false, buildRequested: true));
        Assert.Equal(["rm", "-f", "antrax-server"], DockerCommands.DockerRemoveArgs("antrax-server"));
    }

    [Fact]
    public void ShortFlagsDoNotCollideInsideACommand()
    {
        foreach (var command in CommandCatalog.Commands)
        {
            var shorts = command.Parameters.Where(parameter => parameter.ShortName is not null).Select(parameter => parameter.ShortName!).ToList();
            Assert.Equal(shorts.Count, shorts.Distinct(StringComparer.Ordinal).Count());
            Assert.DoesNotContain("h", shorts);
        }
    }

    [Fact]
    public void ClassifierTreatsCliAsATestPathAndDocsAsDocumentation()
    {
        Assert.True(ClassifyDiff.IsTestPath("src/Antrax.Cli/Program.cs"));
        Assert.True(ClassifyDiff.IsTestPath("src/Antrax.Server/Program.cs"));
        Assert.False(ClassifyDiff.IsTestPath(".github/workflows/harness.yml"));
        Assert.False(ClassifyDiff.IsTestPath("docs/cli.md"));
        Assert.True(ClassifyDiff.IsDocumentationPath("docs/cli.md"));
        Assert.True(ClassifyDiff.IsDocumentationPath("README.md"));
        Assert.False(ClassifyDiff.IsDocumentationPath(".github/workflows/harness.yml"));
        Assert.False(ClassifyDiff.IsDocumentationPath("src/Antrax.Cli/Program.cs"));
        Assert.False(ClassifyDiff.IsDocumentationPath(".github/workflows/harness.yml"));
        Assert.False(ClassifyDiff.IsTestPath(".github/workflows/packages.yml"));
    }

    [Fact]
    public void JoinCodeNormalizesBlankValues()
    {
        Assert.Null(JoinCode.Normalize("   "));
        Assert.Equal("abcdefgh", JoinCode.Normalize("  abcdefgh  "));
    }
}
