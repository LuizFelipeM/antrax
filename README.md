# Antrax

Godot 4 multiplayer game with a dedicated C# server.

Documentation entry point: [docs/index.md](docs/index.md)

## Agent quick start

```bash
./scripts/install-git-hooks.sh
./scripts/harness/run-check.sh
```

`run-check.sh` builds the server and client, runs one headless connect + join ack + ping/pong round-trip, and exits non-zero if that loop fails.

```bash
./scripts/harness/run-session-check.sh
```

`run-session-check.sh` keeps that one-client check green, then runs two headless clients against one dedicated server. Logs land in `logs/harness/`.

Details: [docs/harness.md](docs/harness.md) and [docs/commits.md](docs/commits.md).
