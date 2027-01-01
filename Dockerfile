# Ubuntu-based Antrax server image for local and online starts.
# The join code is passed in at start. It is never copied into this image.
# This file does not publish the image to a registry.

FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
WORKDIR /src
ARG ANTRAX_BUILD_COMMIT=dev

COPY global.json Directory.Build.props playtest.json ./
COPY src/Antrax.Protocol/Antrax.Protocol.csproj src/Antrax.Protocol/
COPY src/Antrax.Rpc/Antrax.Rpc.csproj src/Antrax.Rpc/
COPY src/Antrax.Server/Antrax.Server.csproj src/Antrax.Server/

RUN dotnet restore src/Antrax.Server/Antrax.Server.csproj --nologo

COPY playtest-numbers.json ./
COPY src/Antrax.Protocol/ src/Antrax.Protocol/
COPY src/Antrax.Rpc/ src/Antrax.Rpc/
COPY src/Antrax.Server/ src/Antrax.Server/

RUN dotnet publish src/Antrax.Server/Antrax.Server.csproj \
    -c Release \
    -r linux-x64 \
    --self-contained true \
    -p:PublishTrimmed=false \
    -p:InvariantGlobalization=true \
    -p:DebugType=None \
    -p:DebugSymbols=false \
    -p:AntraxBuildCommit=${ANTRAX_BUILD_COMMIT} \
    -o /out \
    --nologo

FROM ubuntu:24.04

RUN apt-get update \
    && apt-get install -y --no-install-recommends ca-certificates libstdc++6 \
    && rm -rf /var/lib/apt/lists/* \
    && useradd --system --create-home --home-dir /opt/antrax --shell /usr/sbin/nologin antrax

WORKDIR /opt/antrax
COPY --from=build --chown=antrax:antrax /out/ ./
RUN chmod +x ./Antrax.Server \
    && mkdir -p /var/lib/antrax \
    && chown antrax:antrax /var/lib/antrax

# Bind beyond loopback so a published host port can reach the server.
# A server bound this way refuses to start without ANTRAX_JOIN_CODE.
ENV ANTRAX_HOST=0.0.0.0
ENV ANTRAX_PORT=17777
ENV ANTRAX_SERVER_IDENTITY=/var/lib/antrax/server-identity

EXPOSE 17777/udp
USER antrax
ENTRYPOINT ["./Antrax.Server"]
