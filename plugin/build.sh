#!/usr/bin/env bash
#
# Baut das Jellyfin-Plugin "SpecialsOrderGuard" und legt das fertige Artefakt
# unter ./dist/SpecialsOrderGuard/ ab.
#
#   ./build.sh                 -> Tests + Release-Build
#   ./build.sh --skip-tests    -> nur Release-Build
#   ./build.sh --native        -> lokales .NET SDK statt Docker verwenden
#
# Umgebungsvariablen:
#   JELLYFIN_VERSION (Standard: 12.4.0)  Ziel-Serverversion fuer Jellyfin.Controller/Model
#   DOTNET_SDK_TAG   (Standard: 10.0)    Docker-Tag des SDK-Images

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$SCRIPT_DIR"

JELLYFIN_VERSION="${JELLYFIN_VERSION:-12.4.0}"
DOTNET_SDK_TAG="${DOTNET_SDK_TAG:-10.0}"
DIST_DIR="$SCRIPT_DIR/dist"
SKIP_TESTS=0
NATIVE=0

for arg in "$@"; do
  case "$arg" in
    --skip-tests) SKIP_TESTS=1 ;;
    --native)     NATIVE=1 ;;
    -h|--help)
      sed -n '2,14p' "$0"
      exit 0
      ;;
    *)
      echo "Unbekannte Option: $arg" >&2
      exit 2
      ;;
  esac
done

rm -rf "$DIST_DIR"
mkdir -p "$DIST_DIR"

if [ "$NATIVE" -eq 1 ]; then
  echo "==> Nativer Build (dotnet SDK erforderlich, JellyfinVersion=$JELLYFIN_VERSION)"

  if ! command -v dotnet >/dev/null 2>&1; then
    echo "dotnet wurde nicht gefunden. Nutze ./build.sh ohne --native (Docker-Build)." >&2
    exit 1
  fi

  if [ "$SKIP_TESTS" -eq 0 ]; then
    dotnet test SpecialsOrderGuard.sln -c Release -p:JellyfinVersion="$JELLYFIN_VERSION"
  fi

  dotnet publish Jellyfin.Plugin.SpecialsOrderGuard/Jellyfin.Plugin.SpecialsOrderGuard.csproj \
    -c Release -o "$DIST_DIR/_publish" -p:JellyfinVersion="$JELLYFIN_VERSION"

  mkdir -p "$DIST_DIR/SpecialsOrderGuard"
  cp "$DIST_DIR/_publish/Jellyfin.Plugin.SpecialsOrderGuard.dll" "$DIST_DIR/SpecialsOrderGuard/"
  rm -rf "$DIST_DIR/_publish"
else
  if ! command -v docker >/dev/null 2>&1; then
    echo "docker wurde nicht gefunden. Nutze ./build.sh --native oder installiere Docker." >&2
    exit 1
  fi

  if [ "$SKIP_TESTS" -eq 0 ]; then
    echo "==> Tests im Container (JellyfinVersion=$JELLYFIN_VERSION)"
    DOCKER_BUILDKIT=1 docker build \
      --target test \
      --build-arg "JELLYFIN_VERSION=$JELLYFIN_VERSION" \
      --build-arg "DOTNET_SDK_TAG=$DOTNET_SDK_TAG" \
      .
  else
    echo "==> Tests uebersprungen"
  fi

  echo "==> Release-Artefakt bauen"
  DOCKER_BUILDKIT=1 docker build \
    --target artifacts \
    --output "type=local,dest=$DIST_DIR" \
    --build-arg "JELLYFIN_VERSION=$JELLYFIN_VERSION" \
    --build-arg "DOTNET_SDK_TAG=$DOTNET_SDK_TAG" \
    .
fi

echo
echo "Fertig. Artefakt:"
find "$DIST_DIR" -type f -print | sed 's/^/  /'
echo
echo "Installation:  Inhalt von dist/SpecialsOrderGuard/ nach <Jellyfin-Konfigurationsordner>/plugins/SpecialsOrderGuard/ kopieren"
echo "               und den Server neu starten."
