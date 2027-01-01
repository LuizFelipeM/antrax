# Packages

[Back to index](index.md)

This page records how to build and run the portable Antrax downloads. Players on Windows and Linux install neither the .NET 10 SDK nor Godot 4.8 .NET. Local and online server starts use the Ubuntu-based Docker image in [Server Docker image](docker.md). The host can also run the self-contained Ubuntu server package. Alpine is out of this step.

Before building packages, install a .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100. Godot .NET is required to export the client.

## Downloads

| Package | File | Open |
| --- | --- | --- |
| Windows client | `Antrax-windows-x64.zip` | Extract it and open `Antrax.exe` |
| Linux client | `Antrax-linux-x64.tar.gz` | Extract it and open `Antrax.x86_64` |
| Ubuntu server | `Antrax-server-linux-x64.tar.gz` | Extract it and run `./Antrax.Server` |

Each client archive contains the game executable, the game data file, and a `data_Antrax.Client_...` folder with the .NET 10 runtime. Keep those files together in one folder.

Targets are 64-bit x86 Windows 10 or 11 and a current 64-bit x86 Linux desktop. ARM machines are left out.

The first local export of this packaging change produced a 72 MB Windows client archive, a 65 MB Linux client archive, and a 34 MB Ubuntu server archive. Later commits can change those sizes.

The Windows build is unsigned, so Windows SmartScreen may warn the first time it opens. Choose "More info" and then "Run anyway". Someone with a Windows machine still needs to open the first Windows build once.

## Server

The packaged server is a self-contained `linux-x64` build for Ubuntu. It needs no .NET SDK.

This step does not ship a Windows server package. This step does not ship an Alpine or musl server package. Alpine uses musl, so it would need a separate `linux-musl-x64` build. That choice is left for later.

The packaged server listens on UDP `127.0.0.1:17777` unless `ANTRAX_HOST` or `ANTRAX_PORT` override those values. Packaged clients join over UDP RPC. A server bound beyond loopback needs a join code. Developer starts use `--host`, `--port`, and `--join-code`. See [Client lobby](client-lobby.md) and [Developer CLI](cli.md).

## Join screen

The join screen shows the commit the build came from, as `Build` followed by the commit. A build from source shows the current commit when git is available, otherwise `dev`. The client and the packaged server stamp that same commit. The server presents it during the handshake.

Default host and port stay `127.0.0.1` and `17777` unless `ANTRAX_HOST` or `ANTRAX_PORT` override them. Packaging does not put a playtest server address into the build. Packaging never puts the join code into a build.

## Build

From the repo root:

```bash
dotnet run --project src/Antrax.Cli -- install-export-templates
dotnet run --project src/Antrax.Cli -- build-packages
```

`install-export-templates` downloads the Godot 4.8 .NET export templates and checks their SHA-512 checksum. `build-packages` installs those templates if needed, exports both clients, publishes the Ubuntu server, refuses to package while a join code is set, and writes the archives to `dist/`. A passing build prints `PACKAGE_BUILD_OK`.

`dist/` is ignored by git.

A manually started GitHub Actions workflow, `packages`, builds the same packages from one commit, checks each exported client, and uploads the archives as workflow artifacts. Start it from the Actions tab. It does not publish a GitHub release or pre-release. Publishing a release waits for a later approved step.

## Check an exported client

The packaging workflow runs the existing one-client round-trip against each exported client in headless mode. On Linux it uses the packaged Ubuntu server. On Windows it starts the server from source, because this step does not ship a Windows server.

Local Linux check, after a package build:

```bash
mkdir -p dist/check-linux dist/check-server
tar -xzf dist/Antrax-linux-x64.tar.gz -C dist/check-linux
tar -xzf dist/Antrax-server-linux-x64.tar.gz -C dist/check-server
dotnet run --project src/Antrax.Cli -- exported-client-check \
  --exported-client "$PWD/dist/check-linux/Antrax.x86_64" \
  --packaged-server "$PWD/dist/check-server/Antrax.Server"
```

A passing run prints `EXPORTED_CLIENT_CHECK_OK`. Ordinary checks stay [Tests](tests.md) plus analysis. Do not run the full harness unless someone asks, or unless an exported client needs that extra proof.

## Run a local game

1. Start the Ubuntu server image with a join code, as in [Server Docker image](docker.md):

   ```bash
   dotnet run --project src/Antrax.Cli -- server-start --join-code 'replace-with-your-code'
   ```

2. Extract the client archive for this machine and open the client two or more times.
3. Join each window with a different name, `127.0.0.1`, port `17777`, and the same join code. The client saves the server fingerprint after the first handshake. Stopping and starting the same server keeps that fingerprint. A matching build id still refuses a later fingerprint change. A different build id clears the saved fingerprint and pins the server again. A loopback join may pin the fingerprint from the local server start.

The packaged server archive remains available. Extract `Antrax-server-linux-x64.tar.gz` and run `./Antrax.Server` when Docker is not used. That loopback start needs no join code unless one is set. The server saves its identity under the user data directory and reuses it on the next start.

## Out of this step

- A Windows server package
- An Alpine or musl server package
- Publishing a GitHub release or pre-release
- Putting a playtest server address or a join code into a build
- Creating the São Paulo online server
- The Docker image itself, which is recorded in [Server Docker image](docker.md)

## Related pages

- [Client lobby](client-lobby.md)
- [Server Docker image](docker.md)
- [Architecture](architecture.md)
- [Tests](tests.md)
- [Harness](harness.md)
