# Antrax

Godot 4 multiplayer game with a dedicated C# server.

Documentation entry point: [docs/index.md](docs/index.md)

## Prerequisites

Before running analysis or the tests, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to build the client. The default tests do not start Godot.

## Agent quick start

```bash
dotnet run --project src/Antrax.Cli -- install-git-hooks
dotnet run --project src/Antrax.Cli -- analysis
dotnet run --project src/Antrax.Cli -- tests
```

The `analysis` command builds `Antrax.slnx` with the recommended analyzers and verifies `dotnet format`.

The `tests` command builds the solution, runs the unit tests, then runs the end-to-end protocol tests. A passing run prints `UNIT_TESTS_OK`, `E2E_TESTS_OK`, and `TESTS_OK`. The unit tests cover session, roster, lobby, phases, arena, combat, bomb, match, client lobby, and match HUD rules without starting Godot. The end-to-end tests cover a short client and server path over the protocol.

CI and the code-review tests gate use `dotnet run --project src/Antrax.Cli -- tests` when the diff touches `src/`, `client/`, `tests/`, `Antrax.slnx`, `Directory.Build.props`, or `global.json`. `src/` includes the CLI. Every other change skips the tests, including workflow files, review rules, and documentation. A classifier failure still runs the tests. CI skips analysis only when the diff changes no code file. Conventional Commits still run. Ordinary CI and review do not run the full harness.

See [docs/cli.md](docs/cli.md) for every command, description, and flag. The join code flag is `--join-code` and `-jc`.

## Full harness

Keep the harness commands for an explicit request:

```bash
dotnet run --project src/Antrax.Cli -- all-checks
```

That command runs every Godot harness check once and prints `HARNESS_ALL_CHECKS_OK`. Use it only when someone asks for the full harness. The individual commands remain in [docs/harness.md](docs/harness.md).

Before opening or updating a pull request, have the `code-review` agent run the review loop in [docs/code-review.md](docs/code-review.md) and put the last review run results in the pull request description.

Portable Windows and Linux client packages, and the Ubuntu server package, are documented in [docs/packages.md](docs/packages.md). Local and online server starts use the Ubuntu-based Docker image in [docs/docker.md](docs/docker.md).

Details: [docs/cli.md](docs/cli.md), [docs/tests.md](docs/tests.md), [docs/harness.md](docs/harness.md), [docs/packages.md](docs/packages.md), [docs/docker.md](docs/docker.md), [docs/code-review.md](docs/code-review.md), and [docs/commits.md](docs/commits.md).
