using System.Diagnostics;
using System.Text;

namespace Antrax.Cli;

internal sealed class ProcessResult
{
    public required int ExitCode { get; init; }

    public required string Output { get; init; }
}

internal static class ProcessRunner
{
    public static ProcessResult Run(
        string fileName,
        IEnumerable<string> arguments,
        string? workingDirectory = null,
        IReadOnlyDictionary<string, string?>? environment = null,
        int? timeoutSeconds = null,
        string? stdoutPath = null,
        bool mergeError = true)
    {
        using var process = Start(fileName, arguments, workingDirectory, environment, redirect: true);
        var output = new StringBuilder();
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                lock (output)
                {
                    output.AppendLine(e.Data);
                }
            }
        };
        if (mergeError)
        {
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is not null)
                {
                    lock (output)
                    {
                        output.AppendLine(e.Data);
                    }
                }
            };
        }

        process.BeginOutputReadLine();
        if (mergeError)
        {
            process.BeginErrorReadLine();
        }

        var exited = timeoutSeconds is null
            ? WaitForever(process)
            : process.WaitForExit(timeoutSeconds.Value * 1000);
        if (!exited)
        {
            KillTree(process);
            process.WaitForExit();
            WriteCaptured(stdoutPath, output.ToString());
            return new ProcessResult { ExitCode = 124, Output = output.ToString() };
        }

        process.WaitForExit();
        var text = output.ToString();
        WriteCaptured(stdoutPath, text);
        return new ProcessResult { ExitCode = process.ExitCode, Output = text };
    }

    public static Process Start(
        string fileName,
        IEnumerable<string> arguments,
        string? workingDirectory = null,
        IReadOnlyDictionary<string, string?>? environment = null,
        bool redirect = false,
        string? stdoutPath = null)
    {
        var start = new ProcessStartInfo
        {
            FileName = fileName,
            WorkingDirectory = workingDirectory ?? RepoPaths.Root,
            RedirectStandardOutput = redirect || stdoutPath is not null,
            RedirectStandardError = redirect || stdoutPath is not null,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        ApplyEnvironment(start, environment);
        var process = Process.Start(start) ?? throw new CliException($"Failed to start {fileName}");
        if (stdoutPath is not null && !redirect)
        {
            var writer = new StreamWriter(stdoutPath, append: false) { AutoFlush = true };
            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data is not null)
                {
                    writer.WriteLine(e.Data);
                }
            };
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is not null)
                {
                    writer.WriteLine(e.Data);
                }
            };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            process.Exited += (_, _) => writer.Dispose();
            process.EnableRaisingEvents = true;
        }

        return process;
    }

    public static Process StartBackground(
        string fileName,
        IEnumerable<string> arguments,
        string stdoutPath,
        IReadOnlyDictionary<string, string?>? environment = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(stdoutPath)!);
        return Start(fileName, arguments, RepoPaths.Root, environment, redirect: false, stdoutPath: stdoutPath);
    }

    public static void KillPid(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            KillTree(process);
        }
        catch (ArgumentException)
        {
        }
        catch (InvalidOperationException)
        {
        }
    }

    public static bool IsAlive(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    public static void KillTree(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
        }
        catch (SystemException)
        {
        }
    }

    public static string? FindOnPath(string name)
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(dir, name);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            if (OperatingSystem.IsWindows())
            {
                var exe = candidate + ".exe";
                if (File.Exists(exe))
                {
                    return exe;
                }
            }
        }

        return null;
    }

    public static void PrependPath(string directory)
    {
        var current = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        if (!current.Split(Path.PathSeparator).Contains(directory, StringComparer.Ordinal))
        {
            Environment.SetEnvironmentVariable("PATH", directory + Path.PathSeparator + current);
        }
    }

    private static bool WaitForever(Process process)
    {
        process.WaitForExit();
        return true;
    }

    private static void WriteCaptured(string? stdoutPath, string text)
    {
        if (stdoutPath is not null)
        {
            File.WriteAllText(stdoutPath, text);
        }
    }

    private static void ApplyEnvironment(ProcessStartInfo start, IReadOnlyDictionary<string, string?>? environment)
    {
        if (environment is null)
        {
            return;
        }

        foreach (var pair in environment)
        {
            if (pair.Value is null)
            {
                start.Environment.Remove(pair.Key);
            }
            else
            {
                start.Environment[pair.Key] = pair.Value;
            }
        }
    }
}
