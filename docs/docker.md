# Server Docker image

[Back to index](index.md)

This page records the Ubuntu-based Docker image used to start the Antrax server locally and online. Client downloads stay the Windows and Linux packages in [Packages](packages.md). This step does not containerize the client.

Before building the image, install Docker. The image build uses a .NET 10 SDK inside Docker, so the host does not need that SDK just to build or run the container. Analysis and the default tests still need a host .NET 10 SDK. A `dotnet` runtime alone is not enough, because `global.json` requires SDK 10.0.100.

## Image

| Detail | Rule |
| --- | --- |
| Base | Ubuntu 24.04 |
| Contents | The self-contained `linux-x64` `Antrax.Server` |
| Client | Not included. Players keep using the Windows and Linux client packages |
| Alpine | Out of this step |
| Windows server | Out of this step |
| Local tag | `antrax-server` |
| Join code | Passed in at start with `--join-code` / `-jc`. Never baked into the image |
| Server identity | Stored in the Docker volume `antrax-server-identity` at `/var/lib/antrax/server-identity`. A stop and start, or a new container from the same volume, keeps the same fingerprint. The identity is never baked into the image |
| Listen address | `0.0.0.0:17777` inside the container, UDP |
| Host port | `17777`, the existing default. The published mapping is UDP |

The container binds beyond loopback so the published host port can reach the server. A server bound that way refuses to start without a join code of at least 8 characters. See [Client lobby](client-lobby.md).

This step does not choose a registry or a published image name. Do not push the image to a registry unless the user later approves that. Do not publish a GitHub release for this image unless the user later approves that.

## Build

From the repo root:

```bash
docker build --build-arg ANTRAX_BUILD_COMMIT="$(git rev-parse HEAD)" -t antrax-server .
```

The build publishes the Ubuntu server with the same `linux-x64` self-contained settings as the packaged server. The join code is not a build argument. `server-start` and `docker-check` pass the current git commit as `ANTRAX_BUILD_COMMIT` so the image presents the same build id as the matching client. A manual `docker build` without that argument stamps `dev`.

## Start

Pass the join code at start. The local start command maps host port `17777` to container port `17777`:

```bash
dotnet run --project src/Antrax.Cli -- server-start --join-code 'replace-with-your-code'
```

That command builds `antrax-server` if the local image is missing, then runs it in the foreground. Stop it with Ctrl+C.

`--build` rebuilds the image even when it already exists. This start path uses `docker build` and `docker run`, not Compose. `--build` is the Compose `--build` equivalent: it always runs `docker build`. `--recreate` is the Compose `--force-recreate` equivalent: it runs `docker rm -f` on an existing container with the same name, then starts a new one. Without `--recreate`, an existing container with that name still refuses the start.

```bash
dotnet run --project src/Antrax.Cli -- server-start --join-code 'replace-with-your-code' --build --recreate
```

Players join `127.0.0.1` on a local machine, or the host address for an online start, with port `17777` and the same join code. The client saves the first server fingerprint it sees for that host and port. Stopping the container and starting it again keeps the same fingerprint, so those clients can join again. A matching build id still refuses a different identity, such as a start without that volume. A different build id clears the saved fingerprint and pins the new identity. The server still prints `SERVER_FINGERPRINT` for local pin checks. Client downloads stay the Windows and Linux packages.

The equivalent Docker commands are:

```bash
docker build --build-arg ANTRAX_BUILD_COMMIT="$(git rev-parse HEAD)" -t antrax-server .
docker run --rm --name antrax-server \
  -e ANTRAX_JOIN_CODE='replace-with-your-code' \
  -p 17777:17777/udp \
  -v antrax-server-identity:/var/lib/antrax \
  antrax-server
```

A missing or short join code refuses the start. The start command does not print the join code.

## Check

The image check builds the image, proves it is Ubuntu and not Alpine, proves the join code is not in the image, proves a start without a code is refused, starts the image with a throwaway code, and proves a matching join is accepted while a missing or wrong code is refused:

```bash
dotnet run --project src/Antrax.Cli -- docker-check
```

A passing run prints `DOCKER_SERVER_CHECK_OK`. Ordinary checks stay [Tests](tests.md) plus analysis. Do not run this image check, or the full harness, unless someone asks, or unless this Docker step needs that extra proof.

## Out of this step

- A client container
- An Alpine image
- A Windows server
- Publishing a GitHub release or pre-release
- Pushing the image to a registry
- Choosing a registry or a published image name
- Mapping a host port other than `17777`
- Creating the São Paulo online server

## Related pages

- [Packages](packages.md)
- [Client lobby](client-lobby.md)
- [Architecture](architecture.md)
- [Tests](tests.md)
