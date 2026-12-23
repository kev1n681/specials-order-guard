#!/usr/bin/env bash
#
# Baut das Jellyfin-Plugin "SpecialsOrderGuard".
#
# Ergebnis in ./dist/:
#   SpecialsOrderGuard/                 -> Drop-in-Ordner (DLL + meta.json + logo.png)
#   SpecialsOrderGuard_<Version>.zip    -> ZIP fuer die Installation
#
#   ./build.sh                 -> Tests + Release-Build + ZIP
#   ./build.sh --skip-tests    -> nur Release-Build + ZIP
#   ./build.sh --native        -> lokales .NET SDK statt Docker verwenden
#
# Umgebungsvariablen:
#   JELLYFIN_VERSION (Standard: 12.4.0)  Ziel-Serverversion fuer Jellyfin.Controller/Model
#   DOTNET_SDK_TAG   (Standard: 10.0)    Docker-Tag des SDK-Images
#   PLUGIN_VERSION   (Standard: 1.0)     Versionsnummer fuer meta.json und ZIP-Dateiname
#   PLUGIN_OWNER     (Standard: specialsorderguard)  Wert fuer "owner" in meta.json
#
# Wer weder Docker noch ein .NET SDK installieren will: die GitHub-Actions-Pipeline
# (.github/workflows/release.yml) erzeugt dasselbe Paket als Release-ZIP
# "SpecialsOrderGuard_v<Version>.zip" und pflegt das Repository (manifest.json).

set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$SCRIPT_DIR"

JELLYFIN_VERSION="${JELLYFIN_VERSION:-12.4.0}"
DOTNET_SDK_TAG="${DOTNET_SDK_TAG:-10.0}"
PLUGIN_VERSION="${PLUGIN_VERSION:-1.0}"
PLUGIN_OWNER="${PLUGIN_OWNER:-specialsorderguard}"
DIST_DIR="$SCRIPT_DIR/dist"
SKIP_TESTS=0
NATIVE=0

# meta.json erwartet vierstellige Versionen (1.0 -> 1.0.0.0)
PLUGIN_VERSION4="$(printf '%s' "$PLUGIN_VERSION" | awk -F. '{printf "%s.%s.%s.%s", $1, ($2==""?"0":$2), ($3==""?"0":$3), ($4==""?"0":$4)}')"

for arg in "$@"; do
  case "$arg" in
    --skip-tests) SKIP_TESTS=1 ;;
    --native)     NATIVE=1 ;;
    -h|--help)
      # Kopfkommentar (bis zur ersten Leerzeile) ausgeben
      sed -n '2,/^$/p' "$0" | sed '$d'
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

  # logo.png als echte PNG-Datei aus der base64-Vorlage (GNU: -d, macOS/BSD: -D)
  if ! base64 -d assets/logo.png.b64 > "$DIST_DIR/SpecialsOrderGuard/logo.png" 2>/dev/null; then
    base64 -D assets/logo.png.b64 > "$DIST_DIR/SpecialsOrderGuard/logo.png"
  fi

  # meta.json aus derselben Vorlage, die auch die GitHub-Actions-Pipeline nutzt
  sed -e "s/@VERSION@/${PLUGIN_VERSION4}/g" \
      -e "s/@TARGET_ABI@/${JELLYFIN_VERSION}.0/g" \
      -e "s/@OWNER@/${PLUGIN_OWNER}/g" \
      assets/meta.json.template > "$DIST_DIR/SpecialsOrderGuard/meta.json"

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
    --build-arg "PLUGIN_OWNER=$PLUGIN_OWNER" \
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
echo
echo "Ohne lokale Tools (fertiges Release-ZIP + Jellyfin-Repository):"
echo "  Workflow .github/workflows/release.yml starten (Tag v* pushen oder manuell)"
