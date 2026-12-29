using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;

namespace Antrax.Cli;

internal static class ToolCommands
{
    private const string GodotVersion = "4.8-stable";
    private const string GodotZip = "Godot_v4.8-stable_mono_linux_x86_64.zip";
    private const string GodotSha512 = "1f1c74707951bb597000bdeaabf5b2ce3df30db558abb5c6a8acd626893bd2cce17b53bca544e1f5ef7431e24670195220e77c236cf4c6eb84e07b0dd337ca6c";

    public static int InstallGitHooks(ParsedArgs args)
    {
        _ = args;
        if (!Directory.Exists(RepoPaths.Combine(".git")) && !File.Exists(RepoPaths.Combine(".git")))
        {
            var git = ProcessRunner.Run("git", ["rev-parse", "--is-inside-work-tree"]);
            if (git.ExitCode != 0)
            {
                throw new CliException($"install-git-hooks: not a git repository: {RepoPaths.Root}");
            }
        }

        var hook = RepoPaths.Combine(".githooks", "commit-msg");
        if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        }

        var config = ProcessRunner.Run("git", ["config", "core.hooksPath", ".githooks"]);
        if (config.ExitCode != 0)
        {
            throw new CliException("install-git-hooks: git config core.hooksPath failed");
        }

        Console.WriteLine("Git hooks installed: core.hooksPath=.githooks");
        Console.WriteLine("commit-msg will reject messages that are not Conventional Commits.");
        return 0;
    }

    public static int EnsureTools(ParsedArgs args)
    {
        var toolsDir = CliDefaults.ToolsDir(args);
        var godot = CliDefaults.Godot(args);
        ProcessRunner.PrependPath(Path.Combine(toolsDir, "bin"));
        InstallDotnet();
        InstallGodot(toolsDir, godot);

        if (ProcessRunner.FindOnPath("dotnet") is null)
        {
            throw new CliException("ensure-tools: dotnet is still missing");
        }

        if (godot is not null && IsExecutable(godot))
        {
            // Already reported.
        }
        else if (ProcessRunner.FindOnPath("godot") is null)
        {
            throw new CliException("ensure-tools: godot is still missing");
        }

        var dotnetVersion = ProcessRunner.Run("dotnet", ["--version"]);
        Console.WriteLine("dotnet " + dotnetVersion.Output.Trim());
        if (godot is not null && IsExecutable(godot))
        {
            var version = ProcessRunner.Run(godot, ["--version"]);
            Console.WriteLine("godot " + version.Output.Trim());
        }
        else
        {
            var godotPath = ProcessRunner.FindOnPath("godot") ?? throw new CliException("ensure-tools: godot is still missing");
            var version = ProcessRunner.Run(godotPath, ["--version"]);
            Console.WriteLine("godot " + version.Output.Trim());
        }

        return 0;
    }

    public static int ResolveGodot(ParsedArgs args)
    {
        Console.WriteLine(ResolveGodotPath(args));
        return 0;
    }

    public static string ResolveGodotPath(ParsedArgs args)
    {
        var toolsDir = CliDefaults.ToolsDir(args);
        ProcessRunner.PrependPath(Path.Combine(toolsDir, "bin"));
        var godot = CliDefaults.Godot(args);
        if (godot is not null && IsExecutable(godot))
        {
            return godot;
        }

        var onPath = ProcessRunner.FindOnPath("godot");
        if (onPath is not null)
        {
            return onPath;
        }

        var fallback = Path.Combine(toolsDir, "opt", "godot-4.8", "Godot_v4.8-stable_mono_linux.x86_64");
        if (IsExecutable(fallback))
        {
            return fallback;
        }

        throw new CliException("resolve-godot: Godot .NET binary not found. Run dotnet run --project src/Antrax.Cli -- ensure-tools");
    }

    public static bool IsExecutable(string path)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        if (OperatingSystem.IsWindows())
        {
            return true;
        }

        var mode = File.GetUnixFileMode(path);
        return mode.HasFlag(UnixFileMode.UserExecute) || mode.HasFlag(UnixFileMode.GroupExecute) || mode.HasFlag(UnixFileMode.OtherExecute);
    }

    private static void InstallDotnet()
    {
        if (ProcessRunner.FindOnPath("dotnet") is not null)
        {
            var version = ProcessRunner.Run("dotnet", ["--version"]);
            Console.WriteLine("dotnet already installed: " + version.Output.Trim());
            return;
        }

        Console.WriteLine("Installing .NET SDK 10...");
        if (ProcessRunner.FindOnPath("apt-get") is null)
        {
            throw new CliException("ensure-tools: dotnet is missing and apt-get is unavailable. Install the .NET 10 SDK, then retry.");
        }

        RunRequired("sudo", ["apt-get", "update", "-qq"]);
        var install = new ProcessStartInfo
        {
            FileName = "sudo",
            UseShellExecute = false,
        };
        install.ArgumentList.Add("DEBIAN_FRONTEND=noninteractive");
        install.ArgumentList.Add("apt-get");
        install.ArgumentList.Add("install");
        install.ArgumentList.Add("-y");
        install.ArgumentList.Add("--no-install-recommends");
        install.ArgumentList.Add("dotnet-sdk-10.0");
        install.Environment["DEBIAN_FRONTEND"] = "noninteractive";
        using var process = Process.Start(install) ?? throw new CliException("ensure-tools: failed to start apt-get");
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new CliException("ensure-tools: failed to install the .NET 10 SDK");
        }
    }

    private static void InstallGodot(string toolsDir, string? godot)
    {
        if (godot is not null && IsExecutable(godot))
        {
            Console.WriteLine("Using GODOT=" + godot);
            return;
        }

        if (ProcessRunner.FindOnPath("godot") is not null)
        {
            var path = ProcessRunner.FindOnPath("godot")!;
            var version = ProcessRunner.Run(path, ["--version"]);
            var first = version.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
            Console.WriteLine($"godot already on PATH: {path} ({first})");
            return;
        }

        var godotDir = Path.Combine(toolsDir, "opt", "godot-4.8");
        var godotBin = Path.Combine(godotDir, "Godot_v4.8-stable_mono_linux.x86_64");
        var godotLink = Path.Combine(toolsDir, "bin", "godot");
        if (IsExecutable(godotBin))
        {
            Directory.CreateDirectory(Path.Combine(toolsDir, "bin"));
            Link(godotBin, godotLink);
            Console.WriteLine("godot already installed: " + godotBin);
            return;
        }

        Console.WriteLine($"Installing Godot {GodotVersion} .NET (linux x86_64)...");
        InstallGodotRuntimeLibs();
        var tmp = Directory.CreateTempSubdirectory("antrax-godot-");
        try
        {
            var zipPath = Path.Combine(tmp.FullName, GodotZip);
            Download("https://github.com/godotengine/godot/releases/download/" + GodotVersion + "/" + GodotZip, zipPath);
            var actual = Sha512File(zipPath);
            if (!string.Equals(actual, GodotSha512, StringComparison.OrdinalIgnoreCase))
            {
                throw new CliException("ensure-tools: Godot zip checksum mismatch" + Environment.NewLine + "expected " + GodotSha512 + Environment.NewLine + "actual   " + actual);
            }

            var extract = Path.Combine(tmp.FullName, "extract");
            ZipFile.ExtractToDirectory(zipPath, extract);
            Directory.CreateDirectory(Path.Combine(toolsDir, "opt"));
            Directory.CreateDirectory(Path.Combine(toolsDir, "bin"));
            if (Directory.Exists(godotDir))
            {
                Directory.Delete(godotDir, recursive: true);
            }

            Directory.Move(Path.Combine(extract, "Godot_v4.8-stable_mono_linux_x86_64"), godotDir);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(godotBin, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            }

            Link(godotBin, godotLink);
            Console.WriteLine("Installed Godot to " + godotBin);
        }
        finally
        {
            tmp.Delete(recursive: true);
        }
    }

    private static void InstallGodotRuntimeLibs()
    {
        if (ProcessRunner.FindOnPath("apt-get") is null)
        {
            return;
        }

        var install = new ProcessStartInfo { FileName = "sudo", UseShellExecute = false };
        foreach (var arg in new[]
                 {
                     "apt-get", "install", "-y", "--no-install-recommends",
                     "unzip", "ca-certificates", "curl",
                     "libfontconfig1", "libgl1", "libxcursor1", "libxinerama1", "libxrandr2", "libxi6", "libx11-6",
                 })
        {
            install.ArgumentList.Add(arg);
        }

        install.Environment["DEBIAN_FRONTEND"] = "noninteractive";
        using var process = Process.Start(install);
        process?.WaitForExit();
    }

    internal static void Download(string url, string destination)
    {
        using var client = new HttpClient();
        client.Timeout = TimeSpan.FromMinutes(10);
        using var response = client.GetAsync(url).GetAwaiter().GetResult();
        response.EnsureSuccessStatusCode();
        using var input = response.Content.ReadAsStream();
        using var output = File.Create(destination);
        input.CopyTo(output);
    }

    internal static string Sha512File(string path)
    {
        using var stream = File.OpenRead(path);
        var hash = SHA512.HashData(stream);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static void Link(string target, string link)
    {
        if (File.Exists(link) || Directory.Exists(link))
        {
            File.Delete(link);
        }

        File.CreateSymbolicLink(link, target);
    }

    private static void RunRequired(string fileName, IEnumerable<string> arguments)
    {
        var result = ProcessRunner.Run(fileName, arguments);
        if (result.ExitCode != 0)
        {
            throw new CliException(result.Output);
        }
    }
}
