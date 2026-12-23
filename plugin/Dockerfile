# syntax=docker/dockerfile:1
#
# Multi-Stage-Build fuer das Jellyfin-Plugin "SpecialsOrderGuard".
#
# Ergebnisordner: /out/SpecialsOrderGuard/ (nur Plugin-DLL + meta.json + logo.png)
#
# Typische Aufrufe:
#   Tests:      docker build --target test .
#   Ordner:     docker build --target artifacts --output type=local,dest=./dist .
#   Ordner+ZIP: docker build --target zip --output type=local,dest=./dist .
#   Andere Jellyfin-Version: docker build --build-arg JELLYFIN_VERSION=12.0.0 ...
#
# Hinweis: Wer weder Docker noch ein .NET SDK installieren will, nutzt stattdessen die
# GitHub-Actions-Pipeline (.github/workflows/release.yml). Sie erzeugt dasselbe
# Drop-in-Paket als Release-ZIP "SpecialsOrderGuard_v<Version>.zip" und pflegt das
# Jellyfin-Repository (manifest.json) automatisch.
#
# Wichtig: In /out landet ausschliesslich die Plugin-DLL. Jellyfin laedt jede DLL aus dem
# Plugin-Ordner; mitgelieferte Server-Assemblies (Jellyfin.*, Microsoft.Extensions.*)
# fuehren sonst zu Versionskonflikten.

ARG DOTNET_SDK_TAG=10.0
ARG JELLYFIN_VERSION=12.4.0
ARG PLUGIN_VERSION=1.0
ARG PLUGIN_OWNER=specialsorderguard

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
#
# meta.json wird aus assets/meta.json.template erzeugt (gleiche Vorlage wie in der
# GitHub-Actions-Pipeline), logo.png aus assets/logo.png.b64 dekodiert.
# ---------------------------------------------------------------------------
FROM build AS plugin
ARG JELLYFIN_VERSION
ARG PLUGIN_VERSION
ARG PLUGIN_OWNER

RUN dotnet publish Jellyfin.Plugin.SpecialsOrderGuard/Jellyfin.Plugin.SpecialsOrderGuard.csproj \
        -c Release \
        --no-build \
        -o /publish \
        -p:JellyfinVersion=${JELLYFIN_VERSION}

# meta.json erwartet vierstellige Versionen (1.0 -> 1.0.0.0)
RUN VERSION4="$(printf '%s' "$PLUGIN_VERSION" | awk -F. '{printf "%s.%s.%s.%s", $1, ($2==""?"0":$2), ($3==""?"0":$3), ($4==""?"0":$4)}')" \
    && mkdir -p /out/SpecialsOrderGuard \
    && cp /publish/Jellyfin.Plugin.SpecialsOrderGuard.dll /out/SpecialsOrderGuard/ \
    && base64 -d assets/logo.png.b64 > /out/SpecialsOrderGuard/logo.png \
    && sed -e "s/@VERSION@/${VERSION4}/g" \
           -e "s/@TARGET_ABI@/${JELLYFIN_VERSION}.0/g" \
           -e "s/@OWNER@/${PLUGIN_OWNER}/g" \
           assets/meta.json.template > /out/SpecialsOrderGuard/meta.json \
    && ls -la /out/SpecialsOrderGuard

# ---------------------------------------------------------------------------
# Stage: package - zusaetzlich ein installierbares ZIP erzeugen
#
# Das ZIP enthaelt als oberste Ebene den Ordner "SpecialsOrderGuard/", damit
# ein Entpacken nach /config/plugins direkt /config/plugins/SpecialsOrderGuard/
# ergibt (Jellyfin erwartet den Ordnernamen = Plugin-Name).
# ---------------------------------------------------------------------------
FROM alpine:3.20 AS package
ARG PLUGIN_VERSION

RUN apk add --no-cache zip

COPY --from=plugin /out/ /out/

WORKDIR /out
RUN zip -r -9 -q /out/SpecialsOrderGuard_${PLUGIN_VERSION}.zip SpecialsOrderGuard \
    && ls -la /out

# ---------------------------------------------------------------------------
# Stage: zip - ein Aufruf, beide Artefakte
#   dist/SpecialsOrderGuard/          -> Drop-in-Ordner (DLL + meta.json + logo.png)
#   dist/SpecialsOrderGuard_1.0.zip   -> transportables ZIP (gleicher Inhalt)
# ---------------------------------------------------------------------------
FROM scratch AS zip
COPY --from=package /out/ /

# ---------------------------------------------------------------------------
# Stage: artifacts - nur der Drop-in-Ordner (schlankes Ziel, wie bisher)
# ---------------------------------------------------------------------------
FROM scratch AS artifacts
COPY --from=plugin /out/ /
