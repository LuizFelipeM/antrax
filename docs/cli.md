# Developer CLI

[Back to index](index.md)

Developer commands run through one C# console app. The old bash scripts are gone. CI, the docs, and the code-review skill call this CLI.

Before running analysis or the tests, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100.

## Invoke

From the repo root:

```bash
dotnet run --project src/Antrax.Cli -- <command> [flags]
```

`help`, `help <command>`, `--help`, and `-h` list each command, a clear description, and every parameter.

```bash
dotnet run --project src/Antrax.Cli -- help
dotnet run --project src/Antrax.Cli -- help tests
dotnet run --project src/Antrax.Cli -- analysis --help
```

## Flags

Every parameter that used to be an environment variable is a flag. The join code flag is `--join-code` and `-jc`. The CLI never prints the join code.

| Flag | Short | Default | Meaning |
| --- | --- | --- | --- |
| `--host` | | `127.0.0.1` | Server bind address and client connect host |
| `--port` | `-p` | `17777` | UDP port used by the CLI, whole number from 1 to 65535 |
| `--join-code` | `-jc` | unset | Join code. Trimmed. Empty counts as unset. A set code must be at least 8 characters |
| `--log-dir` | `-ld` | command-specific | Log directory for that command |
| `--tools-dir` | `-td` | `~/.local` | Where `ensure-tools` installs Godot |
| `--godot` | `-g` | unset | Optional path to the Godot .NET binary |
| `--client-name` | `-cn` | harness default | Display name for `run-client` |

Run `help <command>` for the flags that command accepts. Log defaults stay `logs/analysis`, `logs/tests`, `logs/harness`, `logs/packages`, and `logs/docker`.

A leftover environment variable is still read when the matching flag is omitted, so an inherited join code still refuses packaging and the Docker image check. Harness checks clear a join code. `start-server` and `server-start` honor `--join-code`. `server-start` also accepts `--build` and `--recreate`.

## Success lines

The CLI keeps the existing success lines, including `ANALYSIS_OK`, `UNIT_TESTS_OK`, `E2E_TESTS_OK`, `TESTS_OK`, `HARNESS_CHECK_OK`, `HARNESS_SESSION_CHECK_OK`, `HARNESS_ROSTER_CHECK_OK`, `HARNESS_LOBBY_CHECK_OK`, `HARNESS_PHASE_CHECK_OK`, `HARNESS_ARENA_CHECK_OK`, `HARNESS_COMBAT_CHECK_OK`, `HARNESS_BOMB_CHECK_OK`, `HARNESS_MATCH_CHECK_OK`, `HARNESS_CLIENT_LOBBY_CHECK_OK`, `HARNESS_MATCH_HUD_CHECK_OK`, `HARNESS_ALL_CHECKS_OK`, `PACKAGE_BUILD_OK`, `EXPORTED_CLIENT_CHECK_OK`, `PACKAGE_JOIN_CODE_ABSENT`, and `DOCKER_SERVER_CHECK_OK`.

## Commands

`help` lists every command. The commands are: `help`, `install-git-hooks`, `analysis`, `tests`, `classify-diff`, `ensure-tools`, `resolve-godot`, `check`, `session-check`, `roster-check`, `lobby-check`, `phase-check`, `arena-check`, `combat-check`, `bomb-check`, `match-check`, `client-lobby-check`, `match-hud-check`, `all-checks`, `start-server`, `stop-server`, `run-client`, `install-export-templates`, `build-packages`, `exported-client-check`, `assert-no-join-code`, `server-start`, `docker-check`, and `export-wiki`.

## Ordinary checks

```bash
dotnet run --project src/Antrax.Cli -- install-git-hooks
dotnet run --project src/Antrax.Cli -- analysis
dotnet run --project src/Antrax.Cli -- tests
```

The full harness is `all-checks`. Run it only when someone explicitly asks. See [Tests](tests.md) and [Harness](harness.md).

## Related pages

- [Tests](tests.md)
- [Harness](harness.md)
- [Packages](packages.md)
- [Server Docker image](docker.md)
- [Code review](code-review.md)
