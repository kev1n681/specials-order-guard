# SpecialsOrderGuard

Natives **Jellyfin-Server-Plugin** (C# / .NET 10, Ziel: Jellyfin 12.4) plus eine kleine
Dokumentationsseite.

Das Plugin analysiert Specials (Season 00 / OVAs / Bonusfolgen) auf Vollstaendigkeit und
Integritaet und sortiert sie vollautomatisch ueber Jellyfins native
`AirsBeforeSeasonNumber` / `AirsBeforeEpisodeNumber` / `AirsAfterSeasonNumber`-Felder an
die richtige Stelle der Wiedergabereihenfolge - mit DryRun-Modus, JSON-Snapshots und
1-Klick-Rollback. **Mediendateien werden nie verschoben oder geloescht.**

| Bereich | Datei / Ordner |
|---|---|
| Plugin-Projekt (C#, Tests, Doku) | [`plugin/`](plugin/README.md) |
| Release-Pipeline (Build + ZIP + Manifest) | [`.github/workflows/release.yml`](.github/workflows/release.yml) |
| Jellyfin-Repository (Dashboard -> Plugins -> Repositorien) | [`manifest.json`](manifest.json) |
| Plugin-Logo (256x256 PNG) | `plugin/assets/logo.png.b64`, `logo.png` |
| Dokumentationsseite (Vite + React + Tailwind) | `src/` |

Die vollstaendige technische Doku steht in **[`plugin/README.md`](plugin/README.md)**
(Funktionsweise, Konfiguration, REST-API, Snapshots/Rollback, API-Annahmen).

---

## Release in 3 Schritten - ohne lokales .NET SDK, ohne Docker

Eine .NET-Assembly kann nicht im Browser entstehen. Der komplette Build laeuft deshalb in
**GitHub Actions**. Ergebnis sind ein fertiges Release-ZIP und ein echtes
Jellyfin-Plugin-Repository.

### 1. Repository auf GitHub anlegen und hochladen

```bash
git init
git add .
git commit -m "SpecialsOrderGuard"
git branch -M main
git remote add origin https://github.com/<DEIN-NAME>/<DEIN-REPO>.git
git push -u origin main
```

### 2. Release-Workflow starten (Pflicht - sonst bleibt das Repository leer)

Solange der Workflow nicht gelaufen ist, steht in `manifest.json` noch `versions: []`.
Jellyfin kann die Repository-URL dann zwar speichern, aber im Plugin-Katalog erscheint
nichts.

**Automatisch bei jedem Push auf `main`:** Der Workflow startet seit dem Auto-Trigger
selbst - ein `git push` bzw. ein Sync aus der IDE genuegt. Die Version wird dann
automatisch als naechste Patch-Version aus `manifest.json` gesetzt (`1.0.1` -> `1.0.2`),
damit Jellyfin das Update als neuer erkennt. Nur wenn du eine **bestimmte** Version
willst (z. B. `1.1`), nutze den manuellen Lauf oder einen Tag.

Auf GitHub im Browser, ohne Kommandozeile:

1. Repository oeffnen -> Reiter **Actions**.
2. Links in der Liste den Workflow **Release** anklicken.
3. Rechts **Run workflow** -> Version eintragen (z. B. `1.0`) -> **Run workflow**.
4. Warten, bis der Lauf einen **gruenen Haken** hat (ca. 2-4 Minuten).
5. Danach die Seite neu laden: `manifest.json` enthaelt jetzt einen `versions`-Eintrag
   mit `sourceUrl`, `checksum` und `timestamp`, und `logo.png` liegt im Root.

Alternativ per Tag - dann startet der Workflow automatisch:

```bash
git tag v1.0
git push origin v1.0
```

**Wenn der Lauf rot wird:** im Lauf den fehlgeschlagenen Schritt aufklappen. Der Schritt
*Zielversion auf nuget.org pruefen* bricht mit einer klaren Meldung ab, wenn die unter
`JELLYFIN_VERSION` eingetragene Jellyfin-Version nicht existiert - in dem Fall dort (und im
`TargetFramework` der `.csproj`) die eigene Serverversion eintragen und erneut starten.

Der Workflow richtet das .NET SDK ein, baut im Release-Modus, packt **genau drei Dateien**
(`Jellyfin.Plugin.SpecialsOrderGuard.dll`, `meta.json`, `logo.png`) in
`SpecialsOrderGuard_v1.0.zip`, berechnet die **MD5-Checksumme**, legt das GitHub-Release
an und traegt `sourceUrl`, `checksum` und `timestamp` in `manifest.json` ein (Commit zurueck
auf `main`).

### 3. Ergebnis nutzen - ZIP oder Repository

**3a - Fertiges ZIP herunterladen:** Auf der Release-Seite `SpecialsOrderGuard_v1.0.zip`
laden, Inhalt nach `<Jellyfin-Konfigurationsordner>/plugins/SpecialsOrderGuard/` entpacken
und Jellyfin neu starten.

**3b - Als Jellyfin-Repository:** Dashboard -> **Plugins** -> **Repositorien** -> `+` und
diese URL eintragen:

```text
https://raw.githubusercontent.com/<DEIN-NAME>/<DEIN-REPO>/main/manifest.json
```

Danach erscheint **SpecialsOrderGuard** im Plugin-Katalog und laesst sich inklusive Updates
direkt installieren.

Zwei Hinweise: Die `manifest.json` ist vor dem ersten Release-Lauf leer (`versions: []`) -
die URL also erst nach Schritt 2 eintragen. Und die Raw-URL funktioniert nur bei einem
**oeffentlichen** Repository; bei einem privaten Repository ist der ZIP-Weg (3a) der
richtige.

### 4. Update nach einer Code-Aenderung

Ein Sync auf GitHub laedt **nur den Quellcode** hoch - die DLL entsteht erst im
Workflow. Also: Sync -> Actions-Lauf abwarten -> neues Release (`v1.0.2`, `v1.0.3`, ...)
- danach entweder

* **Repository-Weg (3b):** Dashboard -> Plugins -> Katalog -> *SpecialsOrderGuard*
  aktualisieren -> Jellyfin neu starten,
* **ZIP-Weg (3a):** ZIP des neuen Releases laden, Inhalt nach
  `<config>/plugins/SpecialsOrderGuard/` entpacken (ueberschreiben) -> Jellyfin neu
  starten.

Fuer eine Docker-Instanz gibt es dafuer [`scripts/deploy.sh`](scripts/deploy.sh): das
Skript holt das neueste Release-ZIP, kopiert den Inhalt in den laufenden Container
(`/config/plugins/SpecialsOrderGuard/`) und startet ihn neu.

```bash
scripts/deploy.sh                              # Container wird automatisch gesucht
JELLYFIN_CONTAINER=jellyfin scripts/deploy.sh  # oder explizit
```

Danach im Browser **Strg+F5**, damit die Konfigurationsseite nicht aus dem Cache kommt.
Im Seitenkopf steht dann die Build-Kennung der GUI (z. B. `GUI b3`) - fehlt sie, laeuft
noch die alte Seite.

---

## Selbst bauen (optional)

Nur noetig, wenn du den Code lokal aendern willst. Beides ist moeglich - Docker oder ein
lokales .NET SDK:

```bash
cd plugin
./build.sh              # Tests + Release-Build + ZIP (Docker)
./build.sh --native     # dasselbe mit lokalem .NET SDK
./build.sh --skip-tests # nur Artefakt + ZIP
```

Ergebnis: `dist/SpecialsOrderGuard/` (DLL + `meta.json` + `logo.png`) und
`dist/SpecialsOrderGuard_1.0.zip`. Details siehe
[`plugin/README.md`](plugin/README.md#2-bauen).

## Dokumentationsseite

```bash
npm install
npm run dev
```

Die Seite fasst Funktionsweise, Build-/Installationswege, REST-Endpunkte und die
verwendeten Jellyfin-APIs zusammen.
