# SpecialsOrderGuard

Ein natives Jellyfin-Server-Plugin (C# / .NET 10, Ziel: Jellyfin 12.4), das Specials
(Season 00 / OVAs / Bonusfolgen) analysiert, auf Vollstaendigkeit und Integritaet prueft und
sie anschliessend **vollautomatisch** ueber Jellyfins native Positionierung
(`AirsBeforeSeasonNumber` / `AirsBeforeEpisodeNumber` / `AirsAfterSeasonNumber`) an die
richtige Stelle der Wiedergabereihenfolge einsortiert.

* **3-Phasen-Workflow**: sammeln (TVDB v4 / TMDB / lokale Analyse / optionale KI) →
  pruefen (Vollstaendigkeit & Integritaet) → planen und schreiben.
* **DryRun** standardmaessig aktiv: es wird nur geplant, nichts geschrieben.
* **JSON-Snapshots** vor jedem Schreibvorgang, Rotation auf die letzten N Snapshots,
  **1-Klick-Rollback** (komplett oder pro Serie).
* **Eingebettete dunkle Konfigurationsseite** mit drei Tabs: Uebersicht & Pruefbericht,
  Einstellungen, Snapshots & Rollback.
* **REST-Endpunkte**, **Scheduled Task** und ein optionaler Library-Update-Hook.
* **Es werden niemals Mediendateien verschoben oder geloescht.** Verdaechtige Eintraege
  werden ausschliesslich gemeldet.

---

## Schnellstart ohne lokale Tools (empfohlen)

Der komplette Build laeuft in **GitHub Actions** - es wird **kein lokales .NET SDK** und
**kein lokales Docker** benoetigt. Ergebnis sind ein fertiges Release-ZIP und ein echtes
Jellyfin-Plugin-Repository. Details: [Abschnitt 2.3](#23-github-actions-release-ohne-lokales-sdk-ohne-docker).

**Schritt 1 - Repository auf GitHub anlegen und hochladen**

```bash
git init
git add .
git commit -m "SpecialsOrderGuard"
git branch -M main
git remote add origin https://github.com/<DEIN-NAME>/<DEIN-REPO>.git
git push -u origin main
```

**Schritt 2 - Release-Workflow starten**

Auf GitHub: *Actions* -> **Release** -> *Run workflow* (Version z. B. `1.0`).
Alternativ einen Tag pushen - dann startet der Workflow automatisch:

```bash
git tag v1.0
git push origin v1.0
```

Der Workflow baut das Plugin, packt `Jellyfin.Plugin.SpecialsOrderGuard.dll`, `meta.json`
und `logo.png` in `SpecialsOrderGuard_v1.0.zip`, berechnet die MD5-Pruefsumme, legt das
Release an und traegt Version, `sourceUrl`, `checksum` und `timestamp` automatisch in die
`manifest.json` ein.

**Schritt 3 - Ergebnis nutzen (beides ist moeglich)**

* **3a - ZIP-Download:** Auf der Release-Seite `SpecialsOrderGuard_v1.0.zip`
  herunterladen, den Inhalt nach
  `<Jellyfin-Konfigurationsordner>/plugins/SpecialsOrderGuard/` entpacken und Jellyfin
  neu starten.
* **3b - Als Repository:** Dashboard -> **Plugins** -> **Repositorien** -> `+` und diese
  URL eintragen:

  ```text
  https://raw.githubusercontent.com/<DEIN-NAME>/<DEIN-REPO>/main/manifest.json
  ```

  Danach erscheint **SpecialsOrderGuard** im Plugin-Katalog und laesst sich - inklusive
  Updates - direkt installieren.

---

## 1. Voraussetzungen

| Komponente | Version |
|---|---|
| Jellyfin Server | 12.4 (`targetAbi 12.4.0.0`) |
| .NET | net10.0 |
| Docker (fuer den Container-Build) | 20.10+ mit BuildKit |

Ein lokales .NET SDK **oder** Docker brauchst du nur, wenn du selbst baust. Empfohlen ist
der Release-Weg ueber GitHub Actions
([Abschnitt 2.3](#23-github-actions-release-ohne-lokales-sdk-ohne-docker)) - dort genuegt
ein GitHub-Account, kompiliert wird auf dem Runner.

Die NuGet-Pakete `Jellyfin.Controller` und `Jellyfin.Model` werden in der Version
`$(JellyfinVersion)` referenziert (Standard `12.4.0`). Fuer andere Serverversionen:

```bash
dotnet build -p:JellyfinVersion=12.0.0
# oder
docker build --build-arg JELLYFIN_VERSION=12.0.0 ...
```

---

## 2. Bauen

### 2.1 Docker (empfohlen, kein lokales .NET SDK noetig)

**Tests ausfuehren:**

```bash
cd plugin
docker build --target test .
```

**Release-Artefakt bauen** (BuildKit erforderlich):

```bash
cd plugin
DOCKER_BUILDKIT=1 docker build \
  --target artifacts \
  --output type=local,dest=./dist \
  --build-arg JELLYFIN_VERSION=12.4.0 \
  .
```

Ergebnis:

```
dist/SpecialsOrderGuard/
├── Jellyfin.Plugin.SpecialsOrderGuard.dll
├── meta.json
└── logo.png
```

**Mit ZIP-Datei** (zusaetzlich ein installierbares Archiv erzeugen):

```bash
cd plugin
DOCKER_BUILDKIT=1 docker build \
  --target zip \
  --output type=local,dest=./dist \
  --build-arg JELLYFIN_VERSION=12.4.0 \
  .
```

Ergebnis:

```
dist/
├── SpecialsOrderGuard/
│   ├── Jellyfin.Plugin.SpecialsOrderGuard.dll
│   ├── meta.json
│   └── logo.png
└── SpecialsOrderGuard_1.0.zip
```

`meta.json` wird aus `assets/meta.json.template` erzeugt (dieselbe Vorlage nutzt auch die
GitHub-Actions-Pipeline), `logo.png` aus `assets/logo.png.b64` dekodiert. Der Ordner
`dist/SpecialsOrderGuard/` entspricht inhaltlich exakt dem Release-ZIP - nur die
Archivstruktur unterscheidet sich (siehe [Abschnitt 3](#3-installation)).

**Ohne BuildKit** (klassischer Weg):

```bash
docker build --target plugin -t specialsorderguard-builder .
docker create --name sog-tmp specialsorderguard-builder
docker cp sog-tmp:/out/SpecialsOrderGuard ./dist/SpecialsOrderGuard
docker rm sog-tmp

# ZIP nachtraeglich erzeugen (falls auf dem Host kein "zip" installiert ist)
docker run --rm -v "$PWD/dist:/dist" alpine:3.20 sh -c \
  "apk add --no-cache zip && cd /dist && zip -r -9 SpecialsOrderGuard_1.0.zip SpecialsOrderGuard"
```

**Oder die Skripte verwenden:**

```bash
./build.sh                 # Tests + Artefakt + ZIP
./build.sh --skip-tests    # nur Artefakt + ZIP
./build.sh --native        # lokales dotnet SDK statt Docker
```

```powershell
.\build.ps1
.\build.ps1 -SkipTests
.\build.ps1 -Native -JellyfinVersion 12.0.0
```

Die Skripte legen immer **beides** an: den Drop-in-Ordner `dist/SpecialsOrderGuard/`
und das ZIP `dist/SpecialsOrderGuard_1.0.zip` - jeweils mit DLL, `meta.json` und
`logo.png`. Version, Ziel-AbI und Owner lassen sich ueberschreiben:

```bash
PLUGIN_VERSION=1.1.0 JELLYFIN_VERSION=12.4.0 ./build.sh
```

Falls weder `zip` noch `python3` vorhanden sind, wird nur der Ordner erzeugt -
dieser ist bereits direkt installierbar.

### 2.2 Direkt mit dem .NET SDK

```bash
cd plugin
dotnet test SpecialsOrderGuard.sln -c Release
dotnet publish Jellyfin.Plugin.SpecialsOrderGuard/Jellyfin.Plugin.SpecialsOrderGuard.csproj \
  -c Release -o ./dist/SpecialsOrderGuard
```

### 2.3 GitHub Actions: Release ohne lokales SDK, ohne Docker

Der Workflow [`.github/workflows/release.yml`](../.github/workflows/release.yml) erzeugt
das fertige Paket. Eine .NET-Assembly kann nicht im Browser entstehen - deshalb passiert
der Build auf einem GitHub-Runner.

**Ausloeser**

| Ausloeser | Version |
|---|---|
| Push auf `main` (jeder Sync) | automatisch: naechste Patch-Version aus `manifest.json` (`1.0.1` -> `1.0.2`) |
| Push eines Tags `v*` | Tag ohne `v`: `v1.2.0` -> `1.2.0` |
| *Actions* -> *Release* -> *Run workflow* | Feld `version` (leer = Auto-Erhoehung wie beim Sync), optional `changelog` |

Der Job laeuft nicht fuer Commits des `github-actions[bot]` - sonst wuerde der
Manifest-Commit am Ende des Workflows einen neuen Release ausloesen (Endlosschleife).

**Ablauf des Workflows**

1. `actions/setup-dotnet` installiert SDK `10.0.x` (passend zu `TargetFramework net10.0`).
2. `dotnet publish -c Release -p:JellyfinVersion=12.4.0`.
3. In ein leeres Staging-Verzeichnis werden **genau drei Dateien** kopiert:
   die Plugin-DLL, `meta.json` (aus `assets/meta.json.template`) und `logo.png`
   (aus `assets/logo.png.b64`). Quelldateien, Server-Assemblies (`Jellyfin.*`,
   `Microsoft.Extensions.*`) und PDB-Dateien landen nie im Paket.
4. Das Logo wird vor dem Packen als echtes PNG geprueft
   (Signatur, Chunk-CRCs, entpackbare Bilddaten).
5. ZIP `SpecialsOrderGuard_v<Version>.zip` - flach, ohne Unterordner - plus
   **MD5-Pruefsumme**. Der Workflow bricht ab, wenn das ZIP nicht exakt 3 Eintraege hat.
6. GitHub-Release mit dem ZIP als Download-Asset (ein erneuter Lauf ersetzt das Asset).
7. `manifest.json` wird um den neuen Versions-Eintrag ergaenzt (`version`, `changelog`,
   `targetAbi`, `sourceUrl`, `checksum`, `timestamp`) und zusammen mit `logo.png`
   automatisch auf den Default-Branch (`main`) zurueck committet.

**Anpassen:** Jellyfin-Version, SDK-Version und Pfade stehen gesammelt im `env`-Block des
Workflows (`JELLYFIN_VERSION`, `DOTNET_SDK_VERSION`, `PLUGIN_NAME`, `PLUGIN_DLL`,
`PLUGIN_PROJECT`, `META_TEMPLATE`, `LOGO_SOURCE`).

**Wichtig:** `manifest.json` ist im Auslieferungszustand leer (`versions: []`). Erst nach
dem ersten Release-Lauf steht eine echte Version mit `sourceUrl` und `checksum` darin -
die Repository-URL also erst danach in Jellyfin eintragen (siehe Schritt 3b oben).

**Oeffentliches Repository:** Die Raw-URL (`raw.githubusercontent.com`) ist nur bei einem
oeffentlichen Repository ohne Anmeldung erreichbar. Ist das Repository privat, funktioniert
der ZIP-Weg (3a) - fuer das Repository muesste Jellyfin zusaetzlich einen Token mitbekommen.

**Dateien, die zur Pipeline gehoeren**

| Datei | Zweck |
|---|---|
| `.github/workflows/release.yml` | Build, ZIP, MD5, Release, Manifest-Update |
| `manifest.json` (Repo-Root) | Jellyfin-Repository, wird vom Workflow gepflegt |
| `plugin/assets/meta.json.template` | einzige Quelle fuer `meta.json` (`@VERSION@`, `@TARGET_ABI@`, `@OWNER@`) |
| `plugin/assets/logo.png.b64` | 256x256-PNG als base64 (Git-freundlich, wird zu `logo.png` dekodiert) |
| `logo.png` (Repo-Root) | wird vom Workflow erzeugt und fuer `imageUrl` verwendet |

---

## 3. Installation

### Variante A: ZIP-Datei

Der Inhalt beider ZIP-Varianten ist identisch (DLL + `meta.json` + `logo.png`), nur die
Ordnerstruktur im Archiv unterscheidet sich:

| ZIP | Struktur im Archiv | Entpacken nach |
|---|---|---|
| `SpecialsOrderGuard_v1.0.zip` (GitHub-Release, empfohlen) | flach, 3 Dateien | `.../plugins/SpecialsOrderGuard/` |
| `SpecialsOrderGuard_1.0.zip` (lokaler Build `--target zip`) | Ordner `SpecialsOrderGuard/` | `.../plugins/` |

**Release-ZIP (Download von der Release-Seite):**

```bash
unzip SpecialsOrderGuard_v1.0.zip -d /pfad/zu/jellyfin/config/plugins/SpecialsOrderGuard/
```

**ZIP selbst bauen:**

```bash
cd plugin
DOCKER_BUILDKIT=1 docker build --target zip --output type=local,dest=./dist .

# ZIP direkt in den Plugin-Ordner entpacken
unzip dist/SpecialsOrderGuard_1.0.zip -d /pfad/zu/jellyfin/config/plugins/
```

Das lokale ZIP enthaelt als oberste Ebene den Ordner `SpecialsOrderGuard/`, deshalb
landet der Inhalt nach dem Entpacken automatisch in
`.../plugins/SpecialsOrderGuard/` - der Ordnername muss dem Plugin-Namen
entsprechen.

**Direkt in einen laufenden Docker-Container** (ohne ZIP):

```bash
docker cp dist/SpecialsOrderGuard <container>:/config/plugins/
docker restart <container>
```

**Oder per Compose-Volume** (siehe `docker-compose.example.yml`):

```yaml
volumes:
  - ./dist/SpecialsOrderGuard:/config/plugins/SpecialsOrderGuard:ro
```

### Variante B: Ordner kopieren

1. Artefakt bauen (siehe oben).
2. Ordner `SpecialsOrderGuard` nach `<Jellyfin-Konfigurationsordner>/plugins/` kopieren.
   Typische Pfade:
   * Linux (Docker): `/config/plugins/SpecialsOrderGuard/`
   * Linux (nativ): `~/.local/share/jellyfin/plugins/SpecialsOrderGuard/`
   * Windows: `%LOCALAPPDATA%\jellyfin\plugins\SpecialsOrderGuard\`
   * macOS: `~/.local/share/jellyfin/plugins/SpecialsOrderGuard/`
3. Jellyfin neu starten.
4. **Dashboard → Plugins → SpecialsOrderGuard → Einstellungen**.

> **Wichtig:** In den Plugin-Ordner gehoert **nur** `Jellyfin.Plugin.SpecialsOrderGuard.dll`
> (plus `meta.json`). Jellyfin laedt jede DLL aus diesem Ordner; mitgelieferte
> Server-Assemblies (`Jellyfin.*`, `Microsoft.Extensions.*`) verursachen sonst
> Versionskonflikte. Deshalb kopiert der Docker-Build gezielt nur die Plugin-DLL.

### Docker-Compose-Beispiel

Siehe [`docker-compose.example.yml`](docker-compose.example.yml):

```yaml
services:
  jellyfin:
    image: jellyfin/jellyfin:12.4
    volumes:
      - ./config:/config
      - ./media:/media
      - ./dist/SpecialsOrderGuard:/config/plugins/SpecialsOrderGuard:ro
```

---

## 4. Funktionsweise

### Phase 1 – Daten sammeln und Positionen aufloesen

Fuer jede ausgewaehlte Serie werden die regulaeren Episoden und alle Items aus
Season 00 gesammelt.

**Specials und regulaere Staffeln werden strikt getrennt.** Als Special gilt ein Item, wenn
sein Name auf ein Special hindeutet (`OVA`, `OAD`, `ONA`, `OAV`, `Special`, `Extra`, `Bonus`,
`Omake`, `NCOP`/`NCED`, `Opening`/`Ending`, `Movie`, `SP …`) oder wenn es in Season 00 liegt
und der Name nicht auf eine regulaere Folge zeigt. Ein `SxxEyy.z`-Name bleibt dabei
Platzierungshinweis (z. B. `Serie - S01E04.5 - OVA`).

Weist der Name dagegen eindeutig auf eine regulaere Folge hin (`S01E05`, `Ep. 12`,
`Folge 12`, freie Nummer wie `05`), wird die Datei **nicht** als Special gefuehrt - auch
dann nicht, wenn Jellyfin die Staffel nicht lesen konnte und sie deshalb unter Season 00
ablegt. Solche Dateien erscheinen im Bericht separat als *ohne Staffelzuordnung*
(`UNASSIGNED_EPISODE`) und erzeugen keine Special-, Duplikat- oder Fehlmeldung.

Danach wird die Zielposition jedes Specials ueber eine Prioritaetskaskade bestimmt:

| Prioritaet | Quelle | Confidence | Erkennung |
|---|---|---|---|
| 1 | **TVDB API v4** | 0,98 | `airsBeforeSeason` / `airsBeforeEpisode` / `airsAfterSeason` der Episode |
| 2 | **TMDB** | 0,85 | Season-00-Episoden, Episodengruppe in absoluter Reihenfolge, Ausstrahlungsdaten |
| 3 | **Lokale Analyse (stark)** | 0,90 | `.nfo`-Tags `airsbefore_season` / `airsbefore_episode` / `airsafter_season`, Dateiname `SxxEyy.z`, bereits gesetzte Airs-Werte |
| 4 | **KI (optional)** | Modellwert | nur wenn 1–3 nichts Eindeutiges liefern und `confidence >= Schwellenwert` |
| 5 | **Lokale Analyse (schwach)** | 0,70 / 0,55 | absolute Episodennummer aus dem Dateinamen bzw. Ausstrahlungsdatum zwischen zwei regulaeren Episoden |

Zusaetzlich werden erwartete Provider-Specials den lokalen Dateien zugeordnet
(Provider-Episoden-ID → Titelaehnlichkeit ≥ 0,75 → Ausstrahlungsdatum ± 3 Tage →
greedy nach Index).

**Bereits integrierte Specials** (z. B. Serien, deren OVAs in die Staffeln eingebaut
wurden): erwartet der Provider einen Special, der lokal nicht in Season 00 liegt, wird
geprueft, ob eine regulaere Episode denselben Titel traegt (Titelaehnlichkeit ≥ 0,85, keine
Platzhaltertitel wie `Special 1`). Trifft das zu, gilt der Special als erledigt: der Bericht
nennt ihn unter *bereits in regulaeren Staffeln enthalten* (`INTEGRATED_SPECIAL`, nur
Hinweis) und die Serie wird nicht wegen eines scheinbar fehlenden Specials
zurueckgehalten.

**Uebersetzung der Zielposition in Jellyfin-Felder:**

| Ziel | Gesetzt |
|---|---|
| nach `S0xE0y`, wenn `S0xE0(y+1)` existiert | `AirsBeforeSeasonNumber = x`, `AirsBeforeEpisodeNumber = y+1` |
| nach `S0xE0y`, wenn es die letzte Folge der Staffel ist | `AirsAfterSeasonNumber = x` |
| nach Staffel `x` | `AirsAfterSeasonNumber = x` |
| vor `S0xE0y` | `AirsBeforeSeasonNumber = x`, `AirsBeforeEpisodeNumber = y` |

Bei mehreren Specials an derselben Position wird deterministisch sortiert:
Reihenfolge-Schluessel → `PremiereDate` → Provider-Episodenindex → Titel → Item-ID.
Daraus werden `IndexNumber` (1…N) und optional `SortName` (`001 - Titel`) vergeben.

### Phase 2 – Vollstaendigkeits- und Integritaetspruefung

Geprueft werden unter anderem:

| Code | Bedeutung |
|---|---|
| `MISSING_SPECIAL` | erwarteter Special fehlt lokal |
| `UNMATCHED_LOCAL` | lokale Datei ohne eindeutige Zuordnung |
| `DUPLICATE_MAPPING` | mehrere Dateien auf dieselbe Provider-Episode |
| `RUNTIME_MISMATCH` | Laufzeit weicht staerker als die Toleranz ab |
| `METADATA_INCOMPLETE` | Overview/PremiereDate fehlt (wenn als Pflicht konfiguriert) |
| `UNREADABLE_FILE` | Datei nicht lesbar |
| `FILE_TOO_SMALL` | kleiner als die Mindestgroesse |
| `NO_VIDEO_STREAM` | kein Video-Stream in der Datei |
| `UNASSIGNED_EPISODE` | Datei ist keine Special-Datei, sondern eine regulaere Folge ohne Staffel-/Episodenzuordnung (nur Hinweis) |
| `INTEGRATED_SPECIAL` | erwarteter Special steckt bereits als regulaere Episode in einer Staffel (nur Hinweis) |
| `AI_UNCERTAIN` | KI-Vorschlag unterhalb des Schwellenwerts |
| `PROVIDER_UNAVAILABLE` | Provider lieferte keine Daten |
| `EPISODE_GAP` | Luecke in der regulaeren Staffelreihenfolge (nur Hinweis) |

Daraus wird ein Ampel-Status abgeleitet:

| Status | Anzeige |
|---|---|
| `CompleteSorted` | Vollstaendig & sortiert |
| `CompleteDryRunReady` | Vollstaendig (Dry-Run bereit) |
| `HoldIncomplete` | Unvollstaendig – zurueckgehalten |
| `WarningRuntimeMismatch` | Warnung / Laufzeitabweichung |
| `ConflictAiUncertain` | Konflikt / KI unsicher |
| `NoSpecials` | Keine Specials |
| `Error` / `Skipped` | Fehler / uebersprungen |

**Policy `StrictAllComplete`** (Standard): eine Serie wird komplett zurueckgehalten, sobald
irgendetwas fehlt oder abweicht.
**Policy `VerifiedOnly`**: alle eindeutig verifizierten Specials werden einsortiert, der Rest
wird als Warnung gemeldet.

**Anzeige im Bericht:** Die Spalte *Specials* zeigt `lokal / erwartet`. Eine gelbe
Zusatzzeile `+N ohne Staffel` bedeutet: N Dateien sehen wie regulaere Folgen aus, sind aber
keiner Staffel zugeordnet - sie zaehlen nicht als Specials und werden im Detailbereich
*Keine Specials - ohne Staffelzuordnung* mit Pfad, vermuteter Position und Begruendung
gelistet. Erwartete, aber lokal fehlende Specials, die bereits in einer Staffel stecken,
erscheinen unter *Bereits in regulaeren Staffeln enthalten*.

### Phase 3 – Schreiben

1. Snapshot der bisherigen Werte als JSON (siehe unten).
2. `DisplaySpecialsWithinSeasons` wird serverseitig aktiviert (abschaltbar), sofern die
   Server-Konfiguration auf der laufenden Version erreichbar ist.
3. Aktualisierung serieweise ueber
   `ILibraryManager.UpdateItemsAsync(items, parent, ItemUpdateType.MetadataEdit, ct)` - die
   Serie ist dabei der Parent, weil Jellyfin 12 dort keinen `null`-Wert mehr akzeptiert.
   Es werden nur die Airs-Felder, `IndexNumber` und (optional) `SortName` gesetzt.
   Alle uebrigen Metadaten bleiben unangetastet.
4. Optional werden die Werte zusaetzlich in die begleitende `.nfo` geschrieben.

---

## 5. Konfiguration

Alle Optionen sind in der eingebetteten Seite unter **Einstellungen** dokumentiert. Die
wichtigsten:

| Option | Standard | Bedeutung |
|---|---|---|
| `DryRun` | `true` | nur planen, nichts schreiben |
| `Policy` | `StrictAllComplete` | Steuerung, wann sortiert werden darf |
| `AutoScanAfterLibraryUpdate` | `false` | entprellter Scan nach Library-Aenderungen |
| `AutoApply` | `false` | automatischer Scan darf schreiben (nur ohne DryRun wirksam) |
| `OverwriteExistingPlacements` | `false` | bereits gesetzte Airs-Werte neu berechnen |
| `LockPlacedFields` | `true` | geschriebene Felder gegen Metadaten-Refresh sperren |
| `NormalizeSpecialSortNames` | `false` | `SortName` als `001 - Titel` schreiben |
| `WriteNfoFiles` | `false` | Airs-Werte zusaetzlich in die `.nfo` schreiben |
| `EnsureDisplaySpecialsWithinSeasons` | `true` | Specials in der Staffelansicht anzeigen |
| `UseTvdb` / `TvdbApiKey` | `true` / leer | TVDB v4 (beste Quelle fuer AirsBefore/AirsAfter) |
| `UseTmdb` / `TmdbApiKey` | `true` / leer | TMDB (Fallback ueber Release-Dates und Episodengruppen) |
| `TmdbUseBearerToken` | `false` | TMDB-Wert als Bearer-Token senden |
| `MetadataLanguage` | `de-DE` | Sprache der Provider-Abfragen |
| `UseAiPlacement` / `AiBaseUrl` / `AiModel` | `false` / `…/v1` / `llama3.1` | OpenAI-kompatibler Endpoint |
| `AiConfidenceThreshold` | `0.80` | ab wann ein KI-Vorschlag uebernommen wird |
| `MinimumFileSizeBytes` | `10 MiB` | Mindestdateigroesse |
| `RuntimeTolerancePercent` | `25` | erlaubte Laufzeitabweichung |
| `IgnoreExtras` / `ExtrasIgnoreRegex` | `true` / Trailer-Regex | Trailer/Teaser/Recap nicht als „fehlend" werten |
| `SelectedLibraryIds` | leer | leer = alle Serien-Bibliotheken |
| `ExcludedSeriesIds`, `AllowedSeriesIds`, `ExcludedSeriesNames` | leer | Serienfilter |
| `CacheTtlHours` | `72` | Gueltigkeit des Provider-Caches |
| `MaxSnapshotCount` | `20` | Rotation der Snapshots |
| `ApiMinRequestIntervalMs` | `350` | Drosselung der Provider-Aufrufe |

Serienspezifische Abweichungen koennen ueber `SeriesOverrides` in der
Konfigurationsdatei (`<Plugin-Konfigurationsordner>/SpecialsOrderGuard.xml`) hinterlegt
werden – Policy, DryRun, Toleranzen, KI-Schwellenwert.

### KI-Endpoint

Der Client spricht die OpenAI-kompatible Route `POST {AiBaseUrl}/chat/completions` mit
`response_format: {"type":"json_object"}`. Erwartet wird ausschliesslich JSON in diesem
Schema (Markdown-Fences werden entfernt):

```json
{ "targetType": "after_episode", "season": 2, "episode": 5, "confidence": 0.87, "reasoning": "..." }
```

Die KI wird **nur** befragt, wenn TVDB und TMDB keine eindeutige Position liefern und keine
starke lokale Position vorliegt. Vorschlaege unterhalb des Schwellenwerts werden verworfen
und als `AI_UNCERTAIN` gemeldet.

---

## 6. Snapshots und Rollback

* Speicherort: `<Plugin-Konfigurationsordner>/SpecialsOrderGuard/snapshots/<id>.json`
* Inhalt pro Eintrag: Item-ID, Serien-/Episodenbezug sowie **Vorher-** und
  **Nachher-Werte** von `AirsBeforeSeasonNumber`, `AirsBeforeEpisodeNumber`,
  `AirsAfterSeasonNumber`, `IndexNumber`, `SortName` und den Feldsperren.
* Vor **jedem** Schreibvorgang wird ein Snapshot angelegt; die Anzahl wird auf
  `MaxSnapshotCount` begrenzt (aelteste zuerst).
* **Rollback** (Tab *Snapshots & Rollback*) stellt einen Snapshot komplett oder nur fuer
  eine einzelne Serie wieder her. Auch dabei wird vorher ein Undo-Snapshot erzeugt.

Zusaetzlich liegt der letzte Pruefbericht unter
`<Plugin-Konfigurationsordner>/SpecialsOrderGuard/last-report.json` und ueberlebt einen
Serverneustart. Der Provider-Cache liegt unter `.../cache/`.

---

## 7. REST-Endpunkte

Alle Endpunkte erfordern Administratorrechte (`RequiresElevation`).

| Methode | Route | Zweck |
|---|---|---|
| `GET` | `SpecialsOrderGuard/Report` | letzter Pruefbericht |
| `GET` | `SpecialsOrderGuard/Status` | Scan-Status (Fortschritt, Meldung, Fehler) |
| `POST` | `SpecialsOrderGuard/Scan` | Scan starten (`{ apply, force, seriesIds }`) |
| `POST` | `SpecialsOrderGuard/Scan/Cancel` | laufenden Scan abbrechen |
| `GET` | `SpecialsOrderGuard/Report/Export?format=json\|csv` | Bericht exportieren |
| `GET` | `SpecialsOrderGuard/Libraries` | verfuegbare Serien-Bibliotheken |
| `GET` | `SpecialsOrderGuard/Series` | Serien der ausgewaehlten Bibliotheken |
| `GET` | `SpecialsOrderGuard/Snapshots` | Snapshot-Liste |
| `GET` | `SpecialsOrderGuard/Snapshots/{id}` | Snapshot-Diff |
| `DELETE` | `SpecialsOrderGuard/Snapshots/{id}` | Snapshot loeschen |
| `POST` | `SpecialsOrderGuard/Snapshots/{id}/Rollback?seriesId=` | Rollback |
| `POST` | `SpecialsOrderGuard/Test/Tvdb\|Tmdb\|Ai` | Verbindungstest |
| `POST` | `SpecialsOrderGuard/Cache/Clear` | Provider-Cache leeren |

Beispiel:

```bash
curl -H "Authorization: MediaBrowser Token=\"<API-TOKEN>\"" \
     http://jellyfin:8096/SpecialsOrderGuard/Report
```

---

## 8. Scheduled Task

`Specials pruefen & sortieren` (`SpecialsOrderGuardAnalyzeAndSort`), Kategorie
`SpecialsOrderGuard`, Standard-Trigger alle 12 Stunden. Der Task schreibt nur, wenn
`DryRun` deaktiviert **und** `AutoApply` aktiviert ist. Intervall und Startzeit lassen sich
im Jellyfin-Dashboard unter *Geplante Aufgaben* anpassen.

Zusaetzlich kann ein Library-Update-Hook aktiviert werden
(`AutoScanAfterLibraryUpdate`), der nach der konfigurierten Entprellzeit automatisch
einen Scan startet.

---

## 9. Tests

```bash
cd plugin
dotnet test SpecialsOrderGuard.sln
# oder ohne lokales SDK:
docker build --target test .
```

Abgedeckt sind unter anderem:

* `PlacementCalculatorTests` – AirsBefore/AirsAfter-Uebersetzung, Staffelende,
  Reihenfolge, deterministische Nummerierung.
* `IntegrityCheckerTests` – alle Statuspfade, Policies, Duplikate, Laufzeittoleranz,
  KI-Unsicherheit, Luecken, Dateien ohne Staffelzuordnung, integrierte Specials.
* `EpisodeNamingAnalyzerTests` – Special-Kennungen, `SxxEyy[.z]`, `Ep. NN`, freie Nummern,
  Staffelraten aus dem Ordnernamen.
* `ExtrasFilterTests`, `ProviderMatcherTests` (inkl. Levenshtein),
  `LocalContentAnalyzerTests` (Dateiname, NFO, Untertitel),
  `SnapshotServiceTests` (Round-Trip, Rotation, Diff),
  `PlaybackOrderAndCsvTests`, `PlannerAndParserTests` (Plan, KI-JSON, JSON-Helfer).

---

## 10. Sicherheitsgarantien

* **Kein Verschieben, Umbenennen oder Loeschen von Mediendateien** – zu keinem Zeitpunkt.
* Schreiben nur, wenn `DryRun = false` ist; die UI verlangt zusaetzlich eine explizite
  Bestaetigung.
* Vor jedem Schreiben wird ein Snapshot angelegt; Rollback ist jederzeit moeglich.
* Es werden ausschliesslich die Airs-Felder, `IndexNumber` und optional `SortName`
  geschrieben; alle uebrigen Metadaten bleiben unveraendert.
* Alle Endpunkte erfordern Administratorrechte.
* Regex-Muster laufen mit Timeout (Schutz vor katastrophalem Backtracking).

---

## 11. Projektstruktur

Repo-Root (alles, was die Release-Pipeline braucht):

```
.github/workflows/release.yml        # Build, ZIP, MD5, Release, manifest.json
manifest.json                        # Jellyfin-Repository (wird vom Workflow gepflegt)
logo.png                             # Plugin-Icon (wird vom Workflow erzeugt, fuer imageUrl)
```

Plugin-Projekt (inkl. der Vorlagen aus `plugin/assets/`):

```
plugin/
├── README.md
├── build.yaml                       # Manifest fuer Jellyfin-Packaging
├── build.sh / build.ps1             # Build-Skripte (Ordner + ZIP, Docker oder nativ)
├── Dockerfile                       # Multi-Stage: build / test / plugin / package / zip / artifacts
├── docker-compose.example.yml
├── SpecialsOrderGuard.sln
├── assets/
│   ├── meta.json.template           # einzige Quelle fuer meta.json (@VERSION@, @TARGET_ABI@, @OWNER@)
│   └── logo.png.b64                 # 256x256-PNG als base64 -> wird zu logo.png dekodiert
├── Jellyfin.Plugin.SpecialsOrderGuard/
│   ├── Jellyfin.Plugin.SpecialsOrderGuard.csproj
│   ├── Plugin.cs                    # BasePlugin, Datenordner, ConfigPage
│   ├── PluginServiceRegistrator.cs  # DI-Registrierung
│   ├── Api/                         # REST-Controller + DTOs
│   ├── Configuration/               # PluginConfiguration, SeriesOverride
│   ├── Core/                        # reine Logik (ohne Jellyfin-Abhaengigkeiten)
│   │   ├── Enums.cs, StatusTable.cs
│   │   ├── PlacementModels.cs, PlacementCalculator.cs
│   │   ├── PlacementPlanner.cs, IntegrityChecker.cs
│   │   ├── ProviderMatcher.cs, LocalContentAnalyzer.cs, EpisodeNamingAnalyzer.cs, ExtrasFilter.cs
│   │   ├── SnapshotService.cs, FileCacheStore.cs
│   │   ├── ReportModels.cs, ReportCsvExporter.cs, PlaybackOrderFormatter.cs
│   ├── Providers/                   # TvdbClient, TmdbClient, AiPlacementClient
│   ├── Services/                    # Scanner, Resolver, Engine, Applier, Rollback,
│   │                                # ScanCoordinator, NfoWriter, LibraryUpdateWatcher,
│   │                                # LockedFieldsAccessor, ServerSettingsAccessor
│   ├── Tasks/                       # AnalyzeAndSortSpecialsTask
│   ├── Util/JsonHelpers.cs
│   └── Web/configPage.html          # eingebettete dunkle Konfigurationsseite (3 Tabs)
└── Jellyfin.Plugin.SpecialsOrderGuard.Tests/
    └── …Tests.cs
```

`Core/` ist bewusst frei von Jellyfin-Abhaengigkeiten, damit die gesamte Platzierungs-,
Pruef- und Snapshot-Logik ohne Server lauffaehig getestet werden kann.

---

## 12. Technische Hinweise zur Jellyfin-API

Dieses Plugin wurde gegen die Jellyfin-12.4-Oberflaeche geschrieben. Da sich einzelne
Server-APIs zwischen Releases verschieben, sind hier die verwendeten Annahmen
dokumentiert – falls ein Build gegen eine andere Version fehlschlaegt, sind das die
ersten Stellen zum Nachziehen:

| Verwendet | Erwarteter Namespace / Signatur |
|---|---|
| `ILibraryManager.GetItemList(InternalItemsQuery)` | `MediaBrowser.Controller.Library` |
| `ILibraryManager.UpdateItemsAsync(items, parent, reason, ct)` | `MediaBrowser.Controller.Library` |
| `ItemUpdateType.MetadataEdit` | `Jellyfin.Data.Enums` |
| `BaseItemKind.Series` / `BaseItemKind.Episode` | `Jellyfin.Data.Enums` |
| `InternalItemsQuery.AncestorIds` / `IncludeItemTypes` / `IsVirtualItem` | `MediaBrowser.Controller.Entities` |
| `IServerConfigurationManager` / `SaveConfiguration()` | `MediaBrowser.Controller.Configuration` |
| `ServerConfiguration.DisplaySpecialsWithinSeasons` | `MediaBrowser.Model.Configuration` - Instanz ueber `Services/ServerSettingsAccessor.cs`, weil das parameterlose `GetConfiguration()` in Jellyfin 12 entfallen ist |
| `BaseItem.MediaSources` | in Jellyfin 12 entfallen - Dateigroesse kommt aus dem Dateisystem, Videostream aus der Dateiendung |
| `Episode.AirsBeforeSeasonNumber` / `AirsBeforeEpisodeNumber` / `AirsAfterSeasonNumber` (`int?`) | `MediaBrowser.Controller.Entities.TV` |
| `TaskTriggerInfoType.IntervalTrigger`, `TaskTriggerInfo.IntervalTicks` | `MediaBrowser.Model.Tasks` |
| `ILibraryManager.ItemAdded` / `ItemUpdated` mit `ItemChangeEventArgs` | `MediaBrowser.Controller.Library` |
| `IPluginServiceRegistrator.RegisterServices(IServiceCollection, IServerApplicationHost)` | `MediaBrowser.Controller.Plugins` / `MediaBrowser.Controller` |
| `[Authorize(Policy = "RequiresElevation")]` | Policy-Name des Servers |
| `BaseItem.LockedFields` | ueber Reflexion (`Services/LockedFieldsAccessor.cs`), da sich Typ und Ort zwischen Releases geaendert haben |

Drei bewusste Kompatibilitaetsentscheidungen:

1. **`LockedFields`** wird reflektionsbasiert ueber Feldnamen gelesen/geschrieben. Der
   Member ist zwischen Releases zwischen `Episode` und `BaseItem` gewandert und hat seinen
   deklarierten Typ gewechselt; der Zugriff bleibt dadurch unabhaengig davon.
2. **`CollectionType`** und **`MediaStreamType`** werden ueber ihren Namen verglichen,
   weil sich die Namespaces dieser Enums zwischen Releases geaendert haben. Aus demselben
   Grund wird ein Videostream anhand der Dateiendung erkannt: `BaseItem.MediaSources` gibt
   es in Jellyfin 12 nicht mehr, und eine unbekannte Endung gilt bewusst als Video, damit
   keine falschen Fehler gemeldet werden.
3. **Die Server-Konfiguration** holt `ServerSettingsAccessor`: erst ueber eine passende
   Eigenschaft, dann ueber ein parameterloses und zuletzt ueber ein schluesselbasiertes
   `GetConfiguration`. Jellyfin 12 hat die parameterlose Variante entfernt, so laeuft das
   Plugin gegen beide Formen. Ist die Einstellung nicht erreichbar, wird nur geloggt.

Die Konfigurationsseite wird als **eine** eingebettete HTML-Ressource ausgeliefert
(CSS und JS inline). Das umgeht die nicht dokumentierte Ressourcen-Namensauflösung fuer
Geschwisterdateien eingebetteter Dashboard-Seiten und funktioniert damit zuverlaessig.

Jellyfin besitzt **kein** Feldsperr-Flag fuer die Airs-Felder. `LockPlacedFields` sperrt
deshalb `SortName`, sobald dieser geschrieben wurde.

---

## 13. Lizenz

MIT.
