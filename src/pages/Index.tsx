import { useState } from "react";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
  Card,
  CardContent,
  CardDescription,
  CardHeader,
  CardTitle,
} from "@/components/ui/card";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import { PluginZipDownload } from "@/components/PluginZipDownload";
import {
  AlertTriangle,
  Boxes,
  CheckCircle2,
  ClipboardCopy,
  Container,
  Cpu,
  Database,
  FileCode2,
  GitBranch,
  Layers,
  RotateCcw,
  ShieldCheck,
  Terminal,
  Upload,
} from "lucide-react";
import { showError, showSuccess } from "@/utils/toast";

type Snippet = { label: string; code: string };

const REPO_MANIFEST_URL =
  "https://raw.githubusercontent.com/kev1n681/specials-order-guard/main/manifest.json";

const RELEASE_STEPS: Snippet[] = [
  {
    label: "Repository auf GitHub anlegen und hochladen",
    code:
      'git init\ngit add .\ngit commit -m "SpecialsOrderGuard"\ngit branch -M main\ngit remote add origin https://github.com/kev1n681/specials-order-guard.git\ngit push -u origin main',
  },
  {
    label: "Release-Workflow starten (Pflicht - sonst bleibt das Repository leer)",
    code:
      "# GitHub im Browser: Repository -> Reiter Actions -> Release -> Run workflow\n# Version eintragen (z. B. 1.0) -> Run workflow -> auf gruenen Haken warten\n#\n# oder automatisch per Tag:\ngit tag v1.0\ngit push origin v1.0\n\n# Danach enthaelt manifest.json einen versions-Eintrag mit\n# version, changelog, targetAbi, sourceUrl, checksum und timestamp.",
  },
  {
    label: "ZIP-Download nutzen ODER als Repository einbinden",
    code:
      "# 3a) Release-Seite -> SpecialsOrderGuard_v1.0.zip herunterladen\n#     Inhalt nach .../plugins/SpecialsOrderGuard/ entpacken, Jellyfin neu starten\n\n# 3b) Dashboard -> Plugins -> Repositorien -> +\nhttps://raw.githubusercontent.com/kev1n681/specials-order-guard/main/manifest.json",
  },
];

const PIPELINE_FACTS = [
  "Ausloeser: Push eines Tags v* oder manuell ueber Actions -> Release -> Run workflow.",
  "actions/setup-dotnet installiert SDK 10.0.x passend zu net10.0, Build im Release-Modus.",
  "Vor dem Packen wird logo.png als echtes PNG geprueft und die MD5-Checksumme berechnet.",
  "Der Workflow bricht ab, wenn das ZIP nicht genau 3 Eintraege hat.",
  "manifest.json wird automatisch mit version, changelog, targetAbi, sourceUrl, checksum und timestamp aktualisiert und auf main zurueck committet.",
];

const BUILD_SNIPPETS: Snippet[] = [
  {
    label: "Release ohne lokale Tools (GitHub Actions)",
    code:
      "# .github/workflows/release.yml\n\ngit tag v1.0\ngit push origin v1.0        # startet den Workflow automatisch\n\n# oder auf GitHub: Actions -> Release -> Run workflow\n#\n# Ergebnis:\n#   Release-ZIP  SpecialsOrderGuard_v1.0.zip  (DLL + meta.json + logo.png)\n#   manifest.json mit sourceUrl, checksum, timestamp",
  },
  {
    label: "Tests im Container",
    code: "cd plugin\ndocker build --target test .",
  },
  {
    label: "ZIP fuer /config/plugins (Docker)",
    code:
      "cd plugin\nDOCKER_BUILDKIT=1 docker build \\\n  --target zip \\\n  --output type=local,dest=./dist \\\n  --build-arg JELLYFIN_VERSION=12.4.0 \\\n  .\n\n# -> dist/SpecialsOrderGuard/           (Drop-in-Ordner)\n# -> dist/SpecialsOrderGuard_1.0.zip  (ZIP)",
  },
  {
    label: "Release-Ordner (Docker)",
    code:
      "cd plugin\nDOCKER_BUILDKIT=1 docker build \\\n  --target artifacts \\\n  --output type=local,dest=./dist \\\n  --build-arg JELLYFIN_VERSION=12.4.0 \\\n  .",
  },
  {
    label: "Build-Skript",
    code: "./build.sh              # Tests + Artefakt + ZIP\n./build.sh --skip-tests # nur Artefakt + ZIP\n./build.sh --native     # lokales .NET SDK\n\n# PowerShell:\n.\\build.ps1",
  },
  {
    label: "Mit dem .NET SDK",
    code:
      "cd plugin\ndotnet test SpecialsOrderGuard.sln -c Release\ndotnet publish Jellyfin.Plugin.SpecialsOrderGuard/Jellyfin.Plugin.SpecialsOrderGuard.csproj \\\n  -c Release -o ./dist/SpecialsOrderGuard",
  },
];

const FILE_TREE = `Repo-Root (Release-Pipeline)
├── .github/workflows/release.yml    # Build, ZIP (3 Dateien), MD5, Release, manifest.json
├── manifest.json                    # Jellyfin-Repository (wird vom Workflow gepflegt)
└── logo.png                         # Plugin-Icon im Root (vom Workflow erzeugt, imageUrl)

plugin/
├── build.yaml                       # Manifest fuer Jellyfin-Packaging
├── build.sh / build.ps1             # Build-Skripte (Ordner + ZIP)
├── Dockerfile                       # build / test / plugin / package / zip / artifacts
├── docker-compose.example.yml
├── SpecialsOrderGuard.sln
├── assets/
│   ├── meta.json.template           # einzige Quelle fuer meta.json (@VERSION@, @TARGET_ABI@, @OWNER@)
│   └── logo.png.b64                 # 256x256-PNG als base64 -> wird zu logo.png dekodiert
├── Jellyfin.Plugin.SpecialsOrderGuard/
│   ├── Plugin.cs                    # BasePlugin, Datenordner, ConfigPage
│   ├── PluginServiceRegistrator.cs  # DI-Registrierung
│   ├── Api/                         # REST-Controller + DTOs
│   ├── Configuration/               # PluginConfiguration, SeriesOverride
│   ├── Core/                        # reine Logik, Jellyfin-frei
│   │   ├── PlacementCalculator.cs   # AirsBefore/AirsAfter-Uebersetzung
│   │   ├── IntegrityChecker.cs      # Vollstaendigkeit & Integritaet
│   │   ├── PlacementPlanner.cs      # Schreibplan + IndexNumber/SortName
│   │   ├── SnapshotService.cs       # JSON-Snapshots + Rotation
│   │   ├── ProviderMatcher.cs       # Provider- <-> Datei-Zuordnung
│   │   ├── LocalContentAnalyzer.cs  # Dateiname, NFO, Untertitel
│   │   ├── EpisodeNamingAnalyzer.cs # Special vs. regulaere Folge
│   │   └── ReportModels.cs          # Bericht + CSV-Export
│   ├── Providers/                   # TvdbClient, TmdbClient, AiPlacementClient
│   ├── Services/                    # Scanner, Resolver, Engine, Applier,
│   │                                # Rollback, ScanCoordinator, NfoWriter,
│   │                                # LibraryUpdateWatcher
│   ├── Tasks/                       # AnalyzeAndSortSpecialsTask
│   └── Web/configPage.html          # eingebettete dunkle ConfigPage (3 Tabs)
└── Jellyfin.Plugin.SpecialsOrderGuard.Tests/
    └── …Tests.cs                    # xUnit`;

const INSTALL_STEPS = [
  "Empfohlen: Repository zu GitHub pushen und den Release-Workflow starten (Actions → Release → Run workflow). Ergebnis ist SpecialsOrderGuard_v1.0.zip mit genau drei Dateien: DLL, meta.json und logo.png.",
  "Variante A (ZIP): Release-ZIP herunterladen und nach <Jellyfin-Konfigurationsordner>/plugins/SpecialsOrderGuard/ entpacken.",
  "Variante B (Repository): Dashboard → Plugins → Repositorien → + und die Raw-URL der manifest.json eintragen – danach erscheint das Plugin im Katalog und laesst sich inklusive Updates installieren.",
  "Variante C (selbst bauen): Projekt-ZIP ueber den Button oben herunterladen – darin liegen Plugin-Quellen, Release-Workflow, manifest.json und Build-Skripte. ./build.sh (oder docker build --target zip --output type=local,dest=./dist .) erzeugt dist/SpecialsOrderGuard/ und ein Installations-ZIP.",
  "Im Docker-Container ohne ZIP: docker cp dist/SpecialsOrderGuard <container>:/config/plugins/ und docker restart <container>.",
  "Jellyfin neu starten und Dashboard → Plugins → SpecialsOrderGuard → Einstellungen oeffnen.",
];

const INSTALL_SNIPPETS: Snippet[] = [
  {
    label: "Release-ZIP (GitHub Actions)",
    code:
      "# Workflow starten: git tag v1.0 && git push origin v1.0\n# ZIP von der Release-Seite laden:\nunzip SpecialsOrderGuard_v1.0.zip -d /pfad/zu/jellyfin/config/plugins/SpecialsOrderGuard/\ndocker restart <container>",
  },
  {
    label: "Als Repository eintragen",
    code:
      "Dashboard -> Plugins -> Repositorien -> +\nhttps://raw.githubusercontent.com/kev1n681/specials-order-guard/main/manifest.json\n\n# danach: Katalog -> SpecialsOrderGuard -> Installieren\n# (erst moeglich, nachdem der Release-Workflow einmal gruen durchgelaufen ist)",
  },
  {
    label: "Lokales ZIP installieren",
    code:
      "cd plugin\nDOCKER_BUILDKIT=1 docker build --target zip --output type=local,dest=./dist .\nunzip dist/SpecialsOrderGuard_1.0.zip -d /pfad/zu/jellyfin/config/plugins/",
  },
  {
    label: "Direkt in den Container",
    code:
      "docker cp dist/SpecialsOrderGuard <container>:/config/plugins/\ndocker restart <container>",
  },
  {
    label: "Compose-Volume",
    code:
      "services:\n  jellyfin:\n    image: jellyfin/jellyfin:12.4\n    volumes:\n      - ./dist/SpecialsOrderGuard:/config/plugins/SpecialsOrderGuard:ro",
  },
];

const PHASES = [
  {
    icon: Database,
    title: "Phase 1 · Sammeln",
    body: "TVDB API v4 (airsBeforeSeason / airsBeforeEpisode / airsAfterSeason), TMDB (Season 00, Episodengruppen, Release-Dates), lokale Analyse (NFO-Tags, Dateiname SxxEyy.z, Untertitel) und optional ein OpenAI-kompatibler KI-Endpoint. Confidence 0,98 / 0,85 / 0,90 / Modellwert / 0,55.",
  },
  {
    icon: ShieldCheck,
    title: "Phase 2 · Pruefen",
    body: "Specials und regulaere Staffeln werden strikt getrennt: OVA/OAD/SP-Kennungen gelten als Special, SxxEyy/Ep.-NN-Namen als regulaere Folge. Geprueft werden fehlende Specials, bereits in Staffeln integrierte Specials, Dateien ohne Staffelzuordnung, Duplikate, Laufzeitabweichungen, unvollstaendige Metadaten, unlesbare Dateien, fehlender Video-Stream, KI-Unsicherheit und Episodenluecken. Ergebnis ist ein Ampel-Status pro Serie.",
  },
  {
    icon: Layers,
    title: "Phase 3 · Schreiben",
    body: "Snapshot der bisherigen Werte, dann ILibraryManager.UpdateItemsAsync mit ItemUpdateType.MetadataEdit. Gesetzt werden nur Airs-Felder, IndexNumber und optional SortName - alles andere bleibt unangetastet.",
  },
];

const API_ASSUMPTIONS = [
  ["ILibraryManager.GetItemList(InternalItemsQuery)", "MediaBrowser.Controller.Library"],
  ["ILibraryManager.UpdateItemsAsync(items, parent, reason, ct)", "MediaBrowser.Controller.Library"],
  ["ItemUpdateType.MetadataEdit", "Jellyfin.Data.Enums"],
  ["BaseItemKind.Series / .Episode", "Jellyfin.Data.Enums"],
  ["IServerConfigurationManager / SaveConfiguration()", "MediaBrowser.Controller.Configuration"],
  ["ServerConfiguration.DisplaySpecialsWithinSeasons", "MediaBrowser.Model.Configuration"],
  ["BaseItem.MediaSources", "in Jellyfin 12 entfallen - Dateigroesse/Endung statt MediaSources"],
  ["Episode.AirsBeforeSeasonNumber (int?)", "MediaBrowser.Controller.Entities.TV"],
  ["TaskTriggerInfoType.IntervalTrigger", "MediaBrowser.Model.Tasks"],
  ["IPluginServiceRegistrator.RegisterServices(IServiceCollection, IServerApplicationHost)", "MediaBrowser.Controller.Plugins"],
  ["BaseItem.LockedFields", "per Reflexion (Services/LockedFieldsAccessor.cs)"],
];

const ENDPOINTS = [
  ["GET", "SpecialsOrderGuard/Report", "letzter Pruefbericht"],
  ["GET", "SpecialsOrderGuard/Status", "Scan-Status (Fortschritt, Fehler)"],
  ["POST", "SpecialsOrderGuard/Scan", "{ apply, force, seriesIds }"],
  ["POST", "SpecialsOrderGuard/Scan/Cancel", "laufenden Scan abbrechen"],
  ["GET", "SpecialsOrderGuard/Report/Export", "format=json|csv"],
  ["GET", "SpecialsOrderGuard/Libraries", "Serien-Bibliotheken"],
  ["GET", "SpecialsOrderGuard/Series", "Serien der Auswahl"],
  ["GET", "SpecialsOrderGuard/Snapshots", "Snapshot-Liste"],
  ["GET", "SpecialsOrderGuard/Snapshots/{id}", "Diff eines Snapshots"],
  ["POST", "SpecialsOrderGuard/Snapshots/{id}/Rollback", "Rollback (?seriesId=)"],
  ["DELETE", "SpecialsOrderGuard/Snapshots/{id}", "Snapshot loeschen"],
  ["POST", "SpecialsOrderGuard/Test/Tvdb|Tmdb|Ai", "Verbindungstest"],
  ["POST", "SpecialsOrderGuard/Cache/Clear", "Provider-Cache leeren"],
];

function CodeBlock({ code }: { code: string }) {
  const [copied, setCopied] = useState(false);

  const copy = async () => {
    try {
      await navigator.clipboard.writeText(code);
      setCopied(true);
      showSuccess("In die Zwischenablage kopiert");
      window.setTimeout(() => setCopied(false), 1600);
    } catch {
      showError("Kopieren nicht moeglich");
    }
  };

  return (
    <div className="relative rounded-xl border border-white/10 bg-[#15151c] p-4">
      <pre className="overflow-x-auto font-mono text-[12.5px] leading-relaxed text-[#d8d5e4]">
        {code}
      </pre>
      <Button
        type="button"
        variant="ghost"
        size="sm"
        onClick={copy}
        className="absolute right-2 top-2 h-8 gap-1.5 text-[#a9a6b8] hover:bg-white/5 hover:text-white"
      >
        {copied ? (
          <CheckCircle2 className="h-3.5 w-3.5 text-emerald-400" />
        ) : (
          <ClipboardCopy className="h-3.5 w-3.5" />
        )}
        {copied ? "Kopiert" : "Kopieren"}
      </Button>
    </div>
  );
}

const Index = () => {
  return (
    <div className="min-h-screen bg-[#1b1b22] text-[#eceaf3]">
      <div
        className="pointer-events-none fixed inset-0"
        style={{
          backgroundImage:
            "radial-gradient(1100px 560px at 6% -10%, rgba(170,92,195,0.22), transparent 62%)," +
            "radial-gradient(900px 500px at 104% 2%, rgba(0,164,220,0.16), transparent 60%)," +
            "radial-gradient(900px 700px at 50% 118%, rgba(170,92,195,0.10), transparent 65%)",
        }}
      />

      <div className="relative mx-auto max-w-6xl px-5 py-10 sm:px-8 sm:py-14">
        <header className="flex flex-col gap-6 rounded-2xl border border-white/10 border-l-2 border-l-[#aa5cc3] bg-[#23232c] p-6 sm:flex-row sm:items-center sm:p-7">
          <svg
            width="64"
            height="64"
            viewBox="0 0 48 48"
            fill="none"
            aria-hidden="true"
            className="shrink-0"
          >
            <path
              d="M24 3.5 41 9.5v13.2c0 10.4-6.9 19.6-17 22.8-10.1-3.2-17-12.4-17-22.8V9.5L24 3.5Z"
              stroke="#AA5CC3"
              strokeWidth="2"
              strokeLinejoin="round"
            />
            <rect x="18" y="14" width="12" height="3.6" rx="1.4" fill="#5b5b6e" />
            <rect x="18" y="21.2" width="12" height="3.6" rx="1.4" fill="#AA5CC3" />
            <rect x="18" y="28.4" width="12" height="3.6" rx="1.4" fill="#5b5b6e" />
            <path d="M12 38h24" stroke="#00A4DC" strokeWidth="2" strokeLinecap="round" />
          </svg>

          <div className="flex-1">
            <div className="flex flex-wrap items-center gap-2">
              <h1 className="text-2xl font-semibold tracking-tight sm:text-3xl">
                SpecialsOrderGuard
              </h1>
              <Badge className="border-[#aa5cc3]/50 bg-[#aa5cc3]/15 text-[#d9a9e8] hover:bg-[#aa5cc3]/20">
                Jellyfin 12.4
              </Badge>
              <Badge className="border-white/15 bg-white/5 text-[#a9a6b8] hover:bg-white/10">
                net10.0
              </Badge>
              <Badge className="border-[#00a4dc]/50 bg-[#00a4dc]/15 text-[#9fdcf5] hover:bg-[#00a4dc]/20">
                v1.0
              </Badge>
            </div>
            <p className="mt-2 max-w-3xl text-sm leading-relaxed text-[#a9a6b8]">
              Natives Jellyfin-Server-Plugin: analysiert Specials (Season 00 / OVAs /
              Bonusfolgen) auf Vollstaendigkeit und Integritaet und sortiert sie
              vollautomatisch ueber AirsBeforeSeason/Episode bzw. AirsAfterSeason an die
              richtige Stelle der Wiedergabereihenfolge. Mit DryRun, JSON-Snapshots,
              1-Klick-Rollback und eingebetteter dunkler Konfigurationsseite.
            </p>
          </div>
        </header>

        <div className="mt-4">
          <PluginZipDownload />
        </div>

        <div className="mt-4 rounded-xl border border-amber-500/30 border-l-2 border-l-amber-400 bg-amber-500/10 p-4">
          <div className="flex items-start gap-3">
            <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0 text-amber-300" />
            <p className="text-[13px] leading-relaxed text-amber-100/90">
              <span className="font-semibold">Sicherheit:</span> Es werden niemals
              Mediendateien verschoben, umbenannt oder geloescht. Geschrieben werden
              ausschliesslich die Airs-Felder, <span className="font-mono">IndexNumber</span>{" "}
              und optional <span className="font-mono">SortName</span> – und nur, wenn{" "}
              <span className="font-mono">DryRun</span> deaktiviert ist. Vor jedem
              Schreibvorgang entsteht ein Snapshot.
            </p>
          </div>
        </div>

        <section className="mt-8">
          <div className="rounded-2xl border border-white/10 border-l-2 border-l-[#00a4dc] bg-[#23232c] p-5 sm:p-6">
            <div className="flex flex-wrap items-center gap-2.5">
              <span className="flex h-8 w-8 items-center justify-center rounded-lg bg-[#00a4dc]/15">
                <Upload className="h-4 w-4 text-[#9fdcf5]" />
              </span>
              <h2 className="text-lg font-semibold">
                Ohne lokales .NET SDK, ohne eigenes Docker-Kompilieren
              </h2>
            </div>
            <p className="mt-2 max-w-3xl text-[13px] leading-relaxed text-[#a9a6b8]">
              Eine .NET-Assembly kann nicht im Browser entstehen – der komplette Build laeuft
              deshalb in{" "}
              <span className="font-mono text-[#d8d5e4]">
                .github/workflows/release.yml
              </span>{" "}
              auf einem GitHub-Runner. Ergebnis sind ein fertiges Release-ZIP
              (<span className="font-mono text-[#d8d5e4]">SpecialsOrderGuard_v&lt;Version&gt;.zip</span>
              ) und ein echtes Jellyfin-Plugin-Repository samt{" "}
              <span className="font-mono text-[#d8d5e4]">manifest.json</span>.
            </p>

            <ol className="mt-5 space-y-4">
              {RELEASE_STEPS.map((step, index) => (
                <li key={step.label} className="flex flex-col gap-2 sm:flex-row sm:gap-4">
                  <span className="flex h-7 w-7 shrink-0 items-center justify-center rounded-full bg-[#00a4dc]/20 text-[13px] font-semibold text-[#9fdcf5]">
                    {index + 1}
                  </span>
                  <div className="min-w-0 flex-1">
                    <div className="text-[13.5px] font-semibold text-[#eceaf3]">
                      {step.label}
                    </div>
                    <div className="mt-2">
                      <CodeBlock code={step.code} />
                    </div>
                  </div>
                </li>
              ))}
            </ol>

            <div className="mt-5 grid gap-3 sm:grid-cols-2">
              <div className="rounded-xl border border-white/10 bg-[#1d1d25] p-4">
                <div className="text-[12px] font-semibold uppercase tracking-wider text-[#7d7a8c]">
                  Inhalt des Release-ZIP
                </div>
                <ul className="mt-2 space-y-1 font-mono text-[12.5px] text-[#d8d5e4]">
                  <li>Jellyfin.Plugin.SpecialsOrderGuard.dll</li>
                  <li>meta.json</li>
                  <li>logo.png</li>
                </ul>
                <p className="mt-2 text-[12px] leading-relaxed text-[#7d7a8c]">
                  Genau drei Dateien: keine Quelldateien, keine Server-Assemblies, keine
                  PDB-Dateien.
                </p>
              </div>
              <div className="rounded-xl border border-white/10 bg-[#1d1d25] p-4">
                <div className="text-[12px] font-semibold uppercase tracking-wider text-[#7d7a8c]">
                  Repository-URL fuer Jellyfin
                </div>
                <p className="mt-2 break-all font-mono text-[12px] leading-relaxed text-[#9fdcf5]">
                  {REPO_MANIFEST_URL}
                </p>
                <p className="mt-2 text-[12px] leading-relaxed text-[#7d7a8c]">
                  Dashboard → Plugins → Repositorien →{" "}
                  <span className="font-mono text-[#d8d5e4]">+</span>
                </p>
              </div>
            </div>

            <ul className="mt-4 space-y-1.5">
              {PIPELINE_FACTS.map((fact) => (
                <li key={fact} className="flex gap-2 text-[12.5px] leading-relaxed text-[#a9a6b8]">
                  <CheckCircle2 className="mt-0.5 h-3.5 w-3.5 shrink-0 text-emerald-400" />
                  <span>{fact}</span>
                </li>
              ))}
            </ul>
          </div>
        </section>

        <section className="mt-10">
          <h2 className="flex items-center gap-2 text-lg font-semibold">
            <GitBranch className="h-4 w-4 text-[#aa5cc3]" />
            3-Phasen-Workflow
          </h2>
          <div className="mt-4 grid gap-4 md:grid-cols-3">
            {PHASES.map(({ icon: Icon, title, body }) => (
              <Card
                key={title}
                className="border-white/10 bg-[#23232c] transition-colors hover:border-[#aa5cc3]/40"
              >
                <CardHeader className="pb-3">
                  <div className="flex items-center gap-2">
                    <span className="flex h-8 w-8 items-center justify-center rounded-lg bg-[#aa5cc3]/15">
                      <Icon className="h-4 w-4 text-[#d9a9e8]" />
                    </span>
                    <CardTitle className="text-[15px] font-semibold text-[#eceaf3]">
                      {title}
                    </CardTitle>
                  </div>
                </CardHeader>
                <CardContent>
                  <p className="text-[13px] leading-relaxed text-[#a9a6b8]">{body}</p>
                </CardContent>
              </Card>
            ))}
          </div>
        </section>

        <section className="mt-10">
          <Tabs defaultValue="build" className="w-full">
            <TabsList className="flex h-auto w-full flex-wrap justify-start gap-1 rounded-xl border border-white/10 bg-[#23232c] p-1.5">
              <TabsTrigger
                value="build"
                className="gap-1.5 text-[13px] data-[state=active]:bg-[#aa5cc3]/15 data-[state=active]:text-white"
              >
                <Terminal className="h-3.5 w-3.5" /> Build
              </TabsTrigger>
              <TabsTrigger
                value="install"
                className="gap-1.5 text-[13px] data-[state=active]:bg-[#aa5cc3]/15 data-[state=active]:text-white"
              >
                <Container className="h-3.5 w-3.5" /> Installation
              </TabsTrigger>
              <TabsTrigger
                value="api"
                className="gap-1.5 text-[13px] data-[state=active]:bg-[#aa5cc3]/15 data-[state=active]:text-white"
              >
                <Cpu className="h-3.5 w-3.5" /> REST-API
              </TabsTrigger>
              <TabsTrigger
                value="files"
                className="gap-1.5 text-[13px] data-[state=active]:bg-[#aa5cc3]/15 data-[state=active]:text-white"
              >
                <FileCode2 className="h-3.5 w-3.5" /> Projektstruktur
              </TabsTrigger>
              <TabsTrigger
                value="assumptions"
                className="gap-1.5 text-[13px] data-[state=active]:bg-[#aa5cc3]/15 data-[state=active]:text-white"
              >
                <Boxes className="h-3.5 w-3.5" /> API-Annahmen
              </TabsTrigger>
            </TabsList>

            <TabsContent value="build" className="mt-5 space-y-4">
              {BUILD_SNIPPETS.map((snippet) => (
                <div key={snippet.label}>
                  <div className="mb-2 text-[12px] font-semibold uppercase tracking-wider text-[#7d7a8c]">
                    {snippet.label}
                  </div>
                  <CodeBlock code={snippet.code} />
                </div>
              ))}
            </TabsContent>

            <TabsContent value="install" className="mt-5 space-y-4">
              <ol className="space-y-3">
                {INSTALL_STEPS.map((step, index) => (
                  <li key={step} className="flex items-start gap-3">
                    <span className="mt-0.5 flex h-6 w-6 shrink-0 items-center justify-center rounded-full bg-[#aa5cc3]/15 text-[12px] font-semibold text-[#d9a9e8]">
                      {index + 1}
                    </span>
                    <span className="text-[13.5px] leading-relaxed text-[#d8d5e4]">
                      {step}
                    </span>
                  </li>
                ))}
              </ol>

              <div className="rounded-xl border border-white/10 bg-[#23232c] p-4">
                <div className="mb-2 text-[12px] font-semibold uppercase tracking-wider text-[#7d7a8c]">
                  Zielpfade
                </div>
                <ul className="space-y-1.5 font-mono text-[12.5px] text-[#a9a6b8]">
                  <li>Linux (Docker): /config/plugins/SpecialsOrderGuard/</li>
                  <li>Linux (nativ): ~/.local/share/jellyfin/plugins/SpecialsOrderGuard/</li>
                  <li>Windows: %LOCALAPPDATA%\jellyfin\plugins\SpecialsOrderGuard\</li>
                  <li>macOS: ~/.local/share/jellyfin/plugins/SpecialsOrderGuard/</li>
                </ul>
                <p className="mt-3 text-[12.5px] leading-relaxed text-[#7d7a8c]">
                  In den Plugin-Ordner gehoert ausschliesslich{" "}
                  <span className="font-mono">
                    Jellyfin.Plugin.SpecialsOrderGuard.dll
                  </span>{" "}
                  (plus meta.json und logo.png). Mitgelieferte Server-Assemblies fuehren zu
                  Versionskonflikten – Build-Skript und Workflow kopieren deshalb gezielt nur
                  die Plugin-DLL.
                </p>
              </div>

              <div className="space-y-4">
                {INSTALL_SNIPPETS.map((snippet) => (
                  <div key={snippet.label}>
                    <div className="mb-2 text-[12px] font-semibold uppercase tracking-wider text-[#7d7a8c]">
                      {snippet.label}
                    </div>
                    <CodeBlock code={snippet.code} />
                  </div>
                ))}
              </div>
            </TabsContent>

            <TabsContent value="api" className="mt-5">
              <div className="overflow-hidden rounded-xl border border-white/10 bg-[#23232c]">
                <table className="w-full text-left text-[13px]">
                  <thead>
                    <tr className="border-b border-white/10 bg-[#2a2a35] text-[11px] uppercase tracking-wider text-[#7d7a8c]">
                      <th className="px-4 py-2.5">Methode</th>
                      <th className="px-4 py-2.5">Route</th>
                      <th className="px-4 py-2.5">Zweck</th>
                    </tr>
                  </thead>
                  <tbody>
                    {ENDPOINTS.map(([method, route, purpose]) => (
                      <tr
                        key={`${method}-${route}`}
                        className="border-b border-white/5 last:border-0 hover:bg-[#aa5cc3]/5"
                      >
                        <td className="whitespace-nowrap px-4 py-2.5 font-mono text-[12px] text-[#d9a9e8]">
                          {method}
                        </td>
                        <td className="px-4 py-2.5 font-mono text-[12px] text-[#9fdcf5]">
                          {route}
                        </td>
                        <td className="px-4 py-2.5 text-[#a9a6b8]">{purpose}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <p className="mt-3 text-[12.5px] text-[#7d7a8c]">
                Alle Endpunkte erfordern Administratorrechte (Policy{" "}
                <span className="font-mono">RequiresElevation</span>).
              </p>
            </TabsContent>

            <TabsContent value="files" className="mt-5">
              <div className="rounded-xl border border-white/10 bg-[#15151c] p-4">
                <pre className="overflow-x-auto font-mono text-[12px] leading-relaxed text-[#d8d5e4]">
                  {FILE_TREE}
                </pre>
              </div>
            </TabsContent>

            <TabsContent value="assumptions" className="mt-5">
              <div className="overflow-hidden rounded-xl border border-white/10 bg-[#23232c]">
                <table className="w-full text-left text-[13px]">
                  <thead>
                    <tr className="border-b border-white/10 bg-[#2a2a35] text-[11px] uppercase tracking-wider text-[#7d7a8c]">
                      <th className="px-4 py-2.5">Verwendete API</th>
                      <th className="px-4 py-2.5">Erwarteter Namespace</th>
                    </tr>
                  </thead>
                  <tbody>
                    {API_ASSUMPTIONS.map(([api, ns]) => (
                      <tr
                        key={api}
                        className="border-b border-white/5 last:border-0 hover:bg-[#00a4dc]/5"
                      >
                        <td className="px-4 py-2.5 font-mono text-[12px] text-[#d8d5e4]">
                          {api}
                        </td>
                        <td className="px-4 py-2.5 font-mono text-[12px] text-[#a9a6b8]">
                          {ns}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <p className="mt-3 text-[12.5px] leading-relaxed text-[#7d7a8c]">
                Verschieben sich diese Member in einer anderen Jellyfin-Version, sind das die
                ersten Stellen zum Nachziehen. Die Konfigurationsseite wird als eine
                eingebettete HTML-Ressource ausgeliefert (CSS/JS inline), damit die
                Ressourcen-Namensauflösung fuer Geschwisterdateien nicht umgangen werden muss.
              </p>
            </TabsContent>
          </Tabs>
        </section>

        <section className="mt-10 grid gap-4 md:grid-cols-2">
          <Card className="border-white/10 bg-[#23232c]">
            <CardHeader className="pb-3">
              <div className="flex items-center gap-2">
                <RotateCcw className="h-4 w-4 text-[#9fdcf5]" />
                <CardTitle className="text-[15px] font-semibold text-[#eceaf3]">
                  Snapshots &amp; Rollback
                </CardTitle>
              </div>
              <CardDescription className="text-[12.5px] text-[#7d7a8c]">
                <span className="font-mono">
                  plugins/SpecialsOrderGuard/snapshots/&lt;id&gt;.json
                </span>
              </CardDescription>
            </CardHeader>
            <CardContent className="space-y-2 text-[13px] leading-relaxed text-[#a9a6b8]">
              <p>
                Vor jedem Schreibvorgang werden Vorher- und Nachher-Werte von
                Airs-Feldern, IndexNumber, SortName und Feldsperren gespeichert. Die Anzahl
                wird auf <span className="font-mono">MaxSnapshotCount</span> begrenzt.
              </p>
              <p>
                Ein Rollback stellt einen Snapshot komplett oder nur fuer eine einzelne
                Serie wieder her – und legt dabei selbst wieder einen Undo-Snapshot an.
              </p>
            </CardContent>
          </Card>

          <Card className="border-white/10 bg-[#23232c]">
            <CardHeader className="pb-3">
              <div className="flex items-center gap-2">
                <ShieldCheck className="h-4 w-4 text-emerald-400" />
                <CardTitle className="text-[15px] font-semibold text-[#eceaf3]">
                  Tests
                </CardTitle>
              </div>
              <CardDescription className="text-[12.5px] text-[#7d7a8c]">
                xUnit, net10.0
              </CardDescription>
            </CardHeader>
            <CardContent className="space-y-2 text-[13px] leading-relaxed text-[#a9a6b8]">
              <p>
                Die komplette Platzierungs-, Pruef- und Snapshot-Logik liegt in{" "}
                <span className="font-mono">Core/</span> und ist frei von
                Jellyfin-Abhaengigkeiten – dadurch ohne Server testbar.
              </p>
              <p>
                Abgedeckt: AirsBefore/AirsAfter-Uebersetzung, Staffelende, deterministische
                Reihenfolge, alle Statuspfade der Integritaetspruefung, Provider-Matching
                inkl. Levenshtein, Namensanalyse (Special vs. regulaere Folge),
                Dateiname/NFO/Untertitel-Analyse, Snapshot-Round-Trip und Rotation,
                Plan-Erzeugung, KI-JSON-Parsing und CSV-Export.
              </p>
            </CardContent>
          </Card>
        </section>

        <footer className="mt-10 border-t border-white/10 pt-6 text-[12.5px] text-[#7d7a8c]">
          Diese Seite dokumentiert das Plugin-Projekt im Ordner{" "}
          <span className="font-mono text-[#a9a6b8]">plugin/</span>. Der eigentliche
          Jellyfin-Client ist die eingebettete Konfigurationsseite unter{" "}
          <span className="font-mono text-[#a9a6b8]">
            plugin/Jellyfin.Plugin.SpecialsOrderGuard/Web/configPage.html
          </span>
          .
        </footer>
      </div>
    </div>
  );
};

export default Index;
