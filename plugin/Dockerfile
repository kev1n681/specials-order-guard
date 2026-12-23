# syntax=docker/dockerfile:1
#
# Multi-Stage-Build fuer das Jellyfin-Plugin "SpecialsOrderGuard".
#
# Ergebnisordner:  /out/SpecialsOrderGuard/  (enthaelt nur die Plugin-DLL + meta.json)
#
# Typische Aufrufe:
#   Tests:    docker build --target test .
#   Artefakt: docker build --target artifacts --output type=local,dest=./dist .
#   Andere Jellyfin-Version: docker build --build-arg JELLYFIN_VERSION=12.0.0 ...
#
# Wichtig: In /out landet ausschliesslich die Plugin-DLL. Jellyfin laedt jede DLL aus dem
# Plugin-Ordner; mitgelieferte Server-Assemblies (Jellyfin.*, Microsoft.Extensions.*)
# fuehren sonst zu Versionskonflikten.

ARG DOTNET_SDK_TAG=10.0
ARG JELLYFIN_VERSION=12.4.0

# ---------------------------------------------------------------------------
# Stage: build - restore + compile
# ---------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:${DOTNET_SDK_TAG} AS build
ARG JELLYFIN_VERSION

ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1 \
    DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 \
    NUGET_PACKAGES=/nuget

WORKDIR /src

COPY SpecialsOrderGuard.sln ./
COPY Jellyfin.Plugin.SpecialsOrderGuard/Jellyfin.Plugin.SpecialsOrderGuard.csproj Jellyfin.Plugin.SpecialsOrderGuard/
COPY Jellyfin.Plugin.SpecialsOrderGuard.Tests/Jellyfin.Plugin.SpecialsOrderGuard.Tests.csproj Jellyfin.Plugin.SpecialsOrderGuard.Tests/
COPY build.yaml ./

RUN dotnet restore SpecialsOrderGuard.sln -p:JellyfinVersion=${JELLYFIN_VERSION}

COPY . .

RUN dotnet build SpecialsOrderGuard.sln \
        -c Release \
        --no-restore \
        -p:JellyfinVersion=${JELLYFIN_VERSION}

# ---------------------------------------------------------------------------
# Stage: test - xUnit-Testsuite (ohne lokales .NET SDK ausfuehrbar)
# ---------------------------------------------------------------------------
FROM build AS test
ARG JELLYFIN_VERSION

RUN dotnet test Jellyfin.Plugin.SpecialsOrderGuard.Tests/Jellyfin.Plugin.SpecialsOrderGuard.Tests.csproj \
        -c Release \
        --no-build \
        -p:JellyfinVersion=${JELLYFIN_VERSION} \
        --logger "console;verbosity=normal"

# ---------------------------------------------------------------------------
# Stage: plugin - publish + aufraeumen, nur die Plugin-DLL bleibt uebrig
# ---------------------------------------------------------------------------
FROM build AS plugin
ARG JELLYFIN_VERSION

RUN dotnet publish Jellyfin.Plugin.SpecialsOrderGuard/Jellyfin.Plugin.SpecialsOrderGuard.csproj \
        -c Release \
        --no-build \
        -o /publish \
        -p:JellyfinVersion=${JELLYFIN_VERSION}

RUN mkdir -p /out/SpecialsOrderGuard \
    && cp /publish/Jellyfin.Plugin.SpecialsOrderGuard.dll /out/SpecialsOrderGuard/ \
    && cat > /out/SpecialsOrderGuard/meta.json <<'META'
{
  "guid": "9f3b1e7a-6c24-4d5b-b0a1-2e8d4c7f5a19",
  "name": "SpecialsOrderGuard",
  "version": "1.0.0.0",
  "targetAbi": "12.4.0.0",
  "framework": "net10.0",
  "description": "Specials pruefen und automatisch korrekt einsortieren",
  "category": "General",
  "owner": "specialsorderguard",
  "artifacts": ["Jellyfin.Plugin.SpecialsOrderGuard.dll"]
}
META

RUN ls -la /out/SpecialsOrderGuard

# ---------------------------------------------------------------------------
# Stage: artifacts - exportierbarer Artefakt-Baum (Standardziel)
# ---------------------------------------------------------------------------
FROM scratch AS artifacts
COPY --from=plugin /out/ /
