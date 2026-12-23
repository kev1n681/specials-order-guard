#!/usr/bin/env bash
#
# SpecialsOrderGuard - Deploy auf eine Jellyfin-Docker-Instanz.
#
# Laedt das neueste GitHub-Release-ZIP (das der Release-Workflow gebaut hat),
# kopiert den Inhalt nach /config/plugins/SpecialsOrderGuard/ im Container und
# startet den Container neu. Kein lokales .NET SDK, kein manueller Download.
#
# Benutzung:
#   scripts/deploy.sh                     # Container automatisch suchen
#   JELLYFIN_CONTAINER=jellyfin scripts/deploy.sh
#   JELLYFIN_CONFIG_DIR=/config scripts/deploy.sh   # abweichender Config-Pfad
#
# Danach im Browser Strg+F5.

set -euo pipefail

REPO="${REPO:-kev1n681/specials-order-guard}"
PLUGIN="${PLUGIN:-SpecialsOrderGuard}"
CONFIG_DIR="${JELLYFIN_CONFIG_DIR:-/config}"
CONTAINER="${JELLYFIN_CONTAINER:-}"

die() {
    printf '\nFEHLER: %s\n' "$1" >&2
    exit 1
}

command -v docker >/dev/null 2>&1 || die "docker wurde nicht gefunden."
command -v curl >/dev/null 2>&1 || die "curl wurde nicht gefunden."
command -v unzip >/dev/null 2>&1 || die "unzip wurde nicht gefunden."

if [ -z "$CONTAINER" ]; then
    CONTAINER="$(docker ps --format '{{.Names}} {{.Image}}' \
        | awk 'tolower($2) ~ /jellyfin/ {print $1; exit}')"
fi
[ -n "$CONTAINER" ] \
    || die "Kein laufender Jellyfin-Container gefunden. Bitte JELLYFIN_CONTAINER=<name> setzen."

printf '==> Container: %s\n' "$CONTAINER"

printf '==> Neuestes Release von %s ermitteln\n' "$REPO"
url="$(curl -fsSL "https://api.github.com/repos/${REPO}/releases/latest" \
    | grep -o '"browser_download_url"[[:space:]]*:[[:space:]]*"[^"]*\.zip"' \
    | head -1 \
    | sed 's/.*"\([^"]*\)"$/\1/')"
[ -n "$url" ] || die "Kein Release-ZIP gefunden. Laeuft der Release-Workflow auf GitHub?"

printf '==> ZIP: %s\n' "$url"

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

curl -fsSL "$url" -o "$work/plugin.zip"
unzip -q -o "$work/plugin.zip" -d "$work/plugin"

[ -f "$work/plugin/Jellyfin.Plugin.SpecialsOrderGuard.dll" ] \
    || die "Das ZIP enthaelt keine Plugin-DLL."

version="$(grep -o '"version"[[:space:]]*:[[:space:]]*"[^"]*"' "$work/plugin/meta.json" \
    | head -1 | sed 's/.*"\([^"]*\)"$/\1/')"

printf '==> Installiere Version %s nach %s:/%s/plugins/%s/\n' \
    "${version:-unbekannt}" "$CONTAINER" "${CONFIG_DIR#/}" "$PLUGIN"

docker exec "$CONTAINER" mkdir -p "$CONFIG_DIR/plugins/$PLUGIN"
docker cp "$work/plugin/." "$CONTAINER:$CONFIG_DIR/plugins/$PLUGIN/"

printf '==> Container neu starten\n'
docker restart "$CONTAINER" >/dev/null

printf '\nFertig: %s %s ist installiert.\n' "$PLUGIN" "${version:-}"
printf 'Jetzt im Browser Strg+F5 - im Seitenkopf steht die Build-Kennung der GUI (GUI b...).\n'
