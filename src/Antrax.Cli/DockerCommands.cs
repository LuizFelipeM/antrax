using System.Security.Cryptography;
using Antrax.Protocol;
using Antrax.Rpc;

namespace Antrax.Cli;

internal static class DockerCommands
{
    private const int Port = 17777;
    private const string IdentityVolume = "antrax-server-identity:/var/lib/antrax";

    public static int Start(ParsedArgs args)
    {
        if (ProcessRunner.FindOnPath("docker") is null)
        {
            throw new CliException("server-start: docker is required to start the Ubuntu server image");
        }

        var join = JoinCode.FromArgs(args);
        JoinCode.RequireMinimum(join, "server-start");
        var image = CliDefaults.FlagOrEnv(args, "image", "ANTRAX_DOCKER_IMAGE", "antrax-server");
        var name = CliDefaults.FlagOrEnv(args, "name", "ANTRAX_DOCKER_NAME", "antrax-server");
        var names = ProcessRunner.Run("docker", ["ps", "-a", "--format", "{{.Names}}"]);
        var containerExists = names.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Contains(name, StringComparer.Ordinal);
        if (containerExists)
        {
            if (!args.Has("recreate"))
            {
                throw new CliException($"server-start: a container named {name} already exists. Stop it before starting another.");
            }

            var removed = ProcessRunner.Run("docker", DockerRemoveArgs(name));
            Console.Write(removed.Output);
            if (removed.ExitCode != 0)
            {
                return removed.ExitCode;
            }
        }

        var inspect = ProcessRunner.Run("docker", ["image", "inspect", image]);
        if (ShouldBuildImage(inspect.ExitCode == 0, args.Has("build")))
        {
            var build = ProcessRunner.Run("docker", DockerBuildArgs(image));
            Console.Write(build.Output);
            if (build.ExitCode != 0)
            {
                return build.ExitCode;
            }
        }

        Console.WriteLine($"Starting {image} as {name} on host port {Port}");
        Console.WriteLine("Pass the join code on the client join screen. The code is not printed here.");
        using var process = ProcessRunner.Start(
            "docker",
            ["run", "--rm", "--name", name, "-e", "ANTRAX_JOIN_CODE=" + join, "-p", $"{Port}:{Port}/udp", "-v", IdentityVolume, image],
            redirect: false);
        process.WaitForExit();
        return process.ExitCode;
    }

    public static int Check(ParsedArgs args)
    {
        JoinCode.RefuseIfSet(args, "docker-check: refusing to build while --join-code is set");
        var logDir = CliDefaults.LogDir(args, "ANTRAX_DOCKER_LOG_DIR", "logs/docker");
        var image = CliDefaults.FlagOrEnv(args, "image", "ANTRAX_DOCKER_IMAGE", "antrax-server");
        const string name = "antrax-server-check";
        var log = new LogFile(logDir, "image-check.log");
        log.WriteHeader("Antrax Ubuntu server image check");

        if (ProcessRunner.FindOnPath("docker") is null)
        {
            log.TeeError("docker-check: docker is required");
            return 1;
        }

        try
        {
            log.Tee("Building " + image);
            var build = ProcessRunner.Run("docker", DockerBuildArgs(image));
            Console.Write(build.Output);
            log.Append(build.Output);
            if (build.ExitCode != 0)
            {
                return build.ExitCode;
            }

            var osRelease = ProcessRunner.Run("docker", ["run", "--rm", "--entrypoint", "cat", image, "/etc/os-release"]);
            Console.Write(osRelease.Output);
            log.Append(osRelease.Output);
            if (!osRelease.Output.Split('\n').Any(line => line.Trim() == "ID=ubuntu"))
            {
                throw new CliException("docker-check: image is not Ubuntu-based");
            }

            if (osRelease.Output.Contains("alpine", StringComparison.OrdinalIgnoreCase))
            {
                throw new CliException("docker-check: Alpine is out of this step");
            }

            var imageEnv = ProcessRunner.Run("docker", ["image", "inspect", image, "--format", "{{range .Config.Env}}{{println .}}{{end}}"]);
            Console.Write(imageEnv.Output);
            log.Append(imageEnv.Output);
            if (imageEnv.Output.Split('\n').Any(line => line.StartsWith("ANTRAX_JOIN_CODE=", StringComparison.Ordinal)))
            {
                throw new CliException("docker-check: join code is baked into the image environment");
            }

            var imageTar = Path.Combine(logDir, "image-rootfs.tar");
            var rootfs = Directory.CreateTempSubdirectory("antrax-rootfs-");
            try
            {
                if (File.Exists(imageTar))
                {
                    File.Delete(imageTar);
                }

                var created = ProcessRunner.Run("docker", ["create", image]);
                var containerId = created.Output.Trim();
                var export = ProcessRunner.Run("docker", ["export", containerId, "-o", imageTar]);
                ProcessRunner.Run("docker", ["rm", containerId]);
                if (export.ExitCode != 0)
                {
                    throw new CliException(export.Output);
                }

                var extract = ProcessRunner.Run("tar", ["-xf", imageTar, "-C", rootfs.FullName]);
                if (extract.ExitCode != 0)
                {
                    throw new CliException(extract.Output);
                }

                var serverBin = Path.Combine(rootfs.FullName, "opt", "antrax", "Antrax.Server");
                if (!ToolCommands.IsExecutable(serverBin))
                {
                    throw new CliException("docker-check: image is missing Antrax.Server");
                }

                if (Directory.GetFiles(rootfs.FullName, "Antrax.exe", SearchOption.AllDirectories).Length > 0
                    || Directory.GetFiles(rootfs.FullName, "Antrax.x86_64", SearchOption.AllDirectories).Length > 0
                    || Directory.GetFiles(rootfs.FullName, "Antrax.pck", SearchOption.AllDirectories).Length > 0)
                {
                    throw new CliException("docker-check: image contains a client download");
                }

                PackageCommands.AssertNoJoinCodePaths([Path.Combine(rootfs.FullName, "opt", "antrax")], log);
            }
            finally
            {
                rootfs.Delete(recursive: true);
                if (File.Exists(imageTar))
                {
                    File.Delete(imageTar);
                }
            }

            var running = ProcessRunner.Run("docker", ["ps", "--format", "{{.Names}}"]);
            if (running.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Contains(name, StringComparer.Ordinal))
            {
                ProcessRunner.Run("docker", ["rm", "-f", name]);
            }

            log.Tee("Starting without a join code");
            var refuseLog = Path.Combine(logDir, "refuse-missing.log");
            var missing = ProcessRunner.Run("docker", ["run", "--rm", "--name", name, "-p", $"{Port}:{Port}/udp", image], stdoutPath: refuseLog);
            log.Append(File.Exists(refuseLog) ? File.ReadAllText(refuseLog) : missing.Output);
            if (missing.ExitCode == 0)
            {
                throw new CliException("docker-check: image started without a join code");
            }

            if (!TextScan.Contains(refuseLog, "ANTRAX_JOIN_CODE is required when the server is bound beyond loopback")
                && !missing.Output.Contains("ANTRAX_JOIN_CODE is required when the server is bound beyond loopback", StringComparison.Ordinal))
            {
                throw new CliException("docker-check: missing join code did not refuse the start");
            }

            var joinCode = "chk-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
            log.Tee("Starting with a passed-in join code");
            var started = ProcessRunner.Run(
                "docker",
                ["run", "-d", "--name", name, "-e", "ANTRAX_JOIN_CODE=" + joinCode, "-p", $"{Port}:{Port}/udp", "-v", IdentityVolume, image]);
            if (started.ExitCode != 0)
            {
                throw new CliException(started.Output);
            }

            var ready = false;
            for (var i = 0; i < 50; i++)
            {
                var logs = ProcessRunner.Run("docker", ["logs", name]);
                if (logs.Output.Contains("SERVER_READY", StringComparison.Ordinal))
                {
                    ready = true;
                    break;
                }

                var ps = ProcessRunner.Run("docker", ["ps", "--format", "{{.Names}}"]);
                if (!ps.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Contains(name, StringComparer.Ordinal))
                {
                    log.TeeError("docker-check: container exited before SERVER_READY");
                    Console.Error.Write(logs.Output);
                    return 1;
                }

                Thread.Sleep(100);
            }

            if (!ready)
            {
                throw new CliException("docker-check: timed out waiting for SERVER_READY");
            }

            var serverLogs = ProcessRunner.Run("docker", ["logs", name]);
            File.WriteAllText(Path.Combine(logDir, "server.log"), serverLogs.Output);
            if (serverLogs.Output.Contains(joinCode, StringComparison.Ordinal))
            {
                throw new CliException("docker-check: server log contains the join code");
            }

            if (!serverLogs.Output.Contains($"SERVER_READY host=0.0.0.0 port={Port}", StringComparison.Ordinal))
            {
                throw new CliException("docker-check: server did not listen on 0.0.0.0:" + Port);
            }

            var fingerprint = RpcFingerprintPin.ReadFromText(serverLogs.Output)
                ?? throw new CliException("docker-check: server did not print SERVER_FINGERPRINT");
            ProbeJoins(joinCode, fingerprint);
            log.Tee("JOIN_WITH_PASSED_IN_CODE_OK");
            log.Tee("DOCKER_SERVER_CHECK_OK");
            log.Tee("image=" + image);
            log.Tee("port=" + Port);
            log.Tee("finished_utc=" + LogFile.UtcNow());
            log.Tee("logs=" + logDir);
            return 0;
        }
        finally
        {
            ProcessRunner.Run("docker", ["rm", "-f", name]);
        }
    }

    private static void ProbeJoins(string joinCode, string fingerprint)
    {
        var missing = Join("missing-code", joinCode: null, fingerprint);
        if (missing.Ok || missing.Error != "invalid join code")
        {
            throw new CliException("missing join code was not refused");
        }

        var wrong = Join("wrong-code", "wrong-code", fingerprint);
        if (wrong.Ok || wrong.Error != "invalid join code")
        {
            throw new CliException("wrong join code was not refused");
        }

        var accepted = Join("docker-check", joinCode, fingerprint);
        if (!accepted.Ok || accepted.PlayerId <= 0)
        {
            throw new CliException("matching join code was not accepted");
        }
    }

    private static JoinResult Join(string name, string? joinCode, string fingerprint)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var client = UdpGameClient.OpenAsync("127.0.0.1", Port, fingerprint, timeout.Token).GetAwaiter().GetResult();
        try
        {
            return client.JoinAsync(name, joinCode, timeout.Token).GetAwaiter().GetResult();
        }
        finally
        {
            client.Dispose();
        }
    }

    internal static bool ShouldBuildImage(bool imageExists, bool buildRequested)
    {
        return buildRequested || !imageExists;
    }

    internal static string[] DockerRemoveArgs(string name)
    {
        return ["rm", "-f", name];
    }

    private static string[] DockerBuildArgs(string image)
    {
        return ["build", "--build-arg", "ANTRAX_BUILD_COMMIT=" + ReadBuildCommit(), "-t", image, RepoPaths.Root];
    }

    private static string ReadBuildCommit()
    {
        var commit = ProcessRunner.Run("git", ["rev-parse", "HEAD"]).Output.Trim();
        return string.IsNullOrWhiteSpace(commit) ? RpcBuildId.Fallback : commit;
    }
}
