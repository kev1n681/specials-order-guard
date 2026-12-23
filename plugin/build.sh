#!/usr/bin/env bash
#
# Baut das Jellyfin-Plugin "SpecialsOrderGuard".
#
# Ergebnis in ./dist/:
#   SpecialsOrderGuard/                 -> Drop-in-Ordner (DLL + meta.json)
#   SpecialsOrderGuard_<Version>.zip    -> ZIP fuer die Installation
#
#   ./build.sh                 -> Tests + Release-Build + ZIP
#   ./build.sh --skip-tests    -> nur Release-Build + ZIP
#   ./build.sh --native        -> lokales .NET SDK statt Docker verwenden
#
# Umgebungsvariablen:
#   JELLYFIN_VERSION (Standard: 12.4.0)  Ziel-Serverversion fuer Jellyfin.Controller/Model
#   DOTNET_SDK_TAG   (Standard: 10.0)    Docker-Tag des SDK-Images
#   PLUGIN_VERSION   (Standard: 1.0.0)   Versionsnummer fuer meta.json und ZIP-Dateiname

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$SCRIPT_DIR"

JELLYFIN_VERSION="${JELLYFIN_VERSION:-12.4.0}"
DOTNET_SDK_TAG="${DOTNET_SDK_TAG:-10.0}"
PLUGIN_VERSION="${PLUGIN_VERSION:-1.0.0}"
DIST_DIR="$SCRIPT_DIR/dist"
SKIP_TESTS=0
NATIVE=0

for arg in "$@"; do
  case "$arg" in
    --skip-tests) SKIP_TESTS=1 ;;
    --native)     NATIVE=1 ;;
    -h|--help)
      sed -n '2,16p' "$0"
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

  cat > "$DIST_DIR/SpecialsOrderGuard/meta.json" <<META
{
  "guid": "9f3b1e7a-6c24-4d5b-b0a1-2e8d4c7f5a19",
  "name": "SpecialsOrderGuard",
  "version": "${PLUGIN_VERSION}.0",
  "targetAbi": "${JELLYFIN_VERSION}.0",
  "framework": "net10.0",
  "description": "Specials pruefen und automatisch korrekt einsortieren",
  "category": "General",
  "owner": "specialsorderguard",
  "artifacts": ["Jellyfin.Plugin.SpecialsOrderGuard.dll"]
}
META

  ZIP_NAME="SpecialsOrderGuard_${PLUGIN_VERSION}.zip"

  if command -v zip >/dev/null 2>&1; then
    (cd "$DIST_DIR" && zip -r -9 -q "$ZIP_NAME" SpecialsOrderGuard)
  elif command -v python3 >/dev/null 2>&1; then
    python3 - "$DIST_DIR" "$PLUGIN_VERSION" <<'PY'
import os, shutil, sys

dist_dir, version = sys.argv[1], sys.argv[2]
shutil.make_archive(
    os.path.join(dist_dir, "SpecialsOrderGuard_%s" % version),
    "zip",
    root_dir=dist_dir,
    base_dir="SpecialsOrderGuard",
)
PY
  else
    echo "Hinweis: 'zip' und 'python3' nicht gefunden - ZIP wurde nicht erstellt." >&2
    echo "         Der Ordner dist/SpecialsOrderGuard/ ist bereits direkt installierbar." >&2
  fi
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

  echo "==> Release-Artefakt + ZIP bauen"
  DOCKER_BUILDKIT=1 docker build \
    --target zip \
    --output "type=local,dest=$DIST_DIR" \
    --build-arg "JELLYFIN_VERSION=$JELLYFIN_VERSION" \
    --build-arg "DOTNET_SDK_TAG=$DOTNET_SDK_TAG" \
    --build-arg "PLUGIN_VERSION=$PLUGIN_VERSION" \
    .
fi

echo
echo "Fertig. Artefakte:"
find "$DIST_DIR" -type f -print | sed 's/^/  /'
echo
echo "Installation mit ZIP:"
echo "  unzip dist/SpecialsOrderGuard_${PLUGIN_VERSION}.zip -d <Jellyfin-Konfigurationsordner>/plugins/"
echo
echo "Installation ohne ZIP (Ordner ist direkt nutzbar):"
echo "  cp -r dist/SpecialsOrderGuard <Jellyfin-Konfigurationsordner>/plugins/"
echo
echo "Bei Jellyfin im Docker-Container:"
echo "  docker cp dist/SpecialsOrderGuard <container>:/config/plugins/"
echo "  docker restart <container>"
echo
echo "Danach Server neu starten und die Konfigurationsseite unter"
echo "Dashboard > Plugins > SpecialsOrderGuard oeffnen."
