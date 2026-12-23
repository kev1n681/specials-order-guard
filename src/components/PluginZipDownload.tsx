import { useMemo, useState } from "react";
import { AlertCircle, CheckCircle2, FileArchive, Loader2, Package } from "lucide-react";
import {
  PLUGIN_VERSION,
  PLUGIN_ZIP_NAME,
  bundleStats,
  collectPluginFiles,
  downloadPluginZip,
  formatBytes,
} from "@/lib/pluginBundle";
import { showError, showSuccess } from "@/utils/toast";

type Status = "idle" | "working" | "done" | "error";

export function PluginZipDownload() {
  const [status, setStatus] = useState<Status>("idle");
  const [result, setResult] = useState<{ count: number; bytes: number } | null>(null);

  const stats = useMemo(() => bundleStats(collectPluginFiles()), []);

  const start = async () => {
    setStatus("working");
    try {
      const info = await downloadPluginZip();
      setResult({ count: info.count, bytes: info.bytes });
      setStatus("done");
      showSuccess(`${PLUGIN_ZIP_NAME} heruntergeladen`);
    } catch {
      setStatus("error");
      showError("ZIP konnte nicht erstellt werden");
    }
  };

  const label =
    status === "working"
      ? "ZIP wird erstellt …"
      : status === "done"
        ? "Erneut herunterladen"
        : "Projekt-ZIP herunterladen";

  return (
    <div className="rounded-2xl border border-white/10 border-l-2 border-l-[#aa5cc3] bg-[#23232c] p-5 sm:p-6">
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div className="flex items-start gap-3">
          <span className="flex h-10 w-10 shrink-0 items-center justify-center rounded-xl bg-[#aa5cc3]/15">
            <FileArchive className="h-5 w-5 text-[#d9a9e8]" />
          </span>
          <div>
            <h2 className="text-[15px] font-semibold tracking-tight">
              SpecialsOrderGuard {PLUGIN_VERSION} · Projekt-ZIP
            </h2>
            <p className="mt-1 max-w-xl text-[13px] leading-relaxed text-[#a9a6b8]">
              Komplettes Projekt als Archiv: C#-Quellen, Konfigurationsseite, Tests,
              Dockerfile, Build-Skripte, README, Release-Workflow{" "}
              (<span className="font-mono">.github/</span>),{" "}
              <span className="font-mono">manifest.json</span> und Logo. Das Archiv ist
              direkt nach GitHub pushbar – danach erzeugt der Workflow das kompilierte
              Release-ZIP.
            </p>
          </div>
        </div>

        <button
          type="button"
          onClick={start}
          disabled={status === "working"}
          className="group inline-flex h-11 shrink-0 items-center gap-2.5 rounded-xl bg-[#aa5cc3] px-5 text-[14px] font-semibold text-white transition-all hover:bg-[#b96fd0] hover:shadow-[0_10px_30px_-12px_rgba(170,92,195,0.9)] focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-[#d9a9e8]/70 focus-visible:ring-offset-2 focus-visible:ring-offset-[#23232c] disabled:cursor-progress disabled:opacity-70"
        >
          {status === "working" ? (
            <Loader2 className="h-4 w-4 animate-spin" />
          ) : (
            <Package className="h-4 w-4 transition-transform group-hover:-translate-y-0.5" />
          )}
          {label}
        </button>
      </div>

      <div className="mt-5 flex flex-wrap items-center gap-x-2 gap-y-1.5 border-t border-white/10 pt-4 text-[12.5px]">
        <span className="text-[#a9a6b8]">
          <span className="font-mono text-[#d9a9e8]">{PLUGIN_ZIP_NAME}</span>
        </span>
        <span className="text-[#5b5b6e]">·</span>
        <span className="text-[#a9a6b8]">{stats.count} Dateien</span>
        <span className="text-[#5b5b6e]">·</span>
        <span className="text-[#a9a6b8]">{formatBytes(stats.bytes)} Quellcode</span>
      </div>

      <p className="mt-3 text-[12.5px] leading-relaxed text-[#7d7a8c]">
        Die kompilierte <span className="font-mono">Jellyfin.Plugin.SpecialsOrderGuard.dll</span>{" "}
        entsteht im enthaltenen Docker-Build (<span className="font-mono">./build.sh</span>{" "}
        bzw. <span className="font-mono">docker build --target zip .</span>) - eine
        .NET-Assembly laesst sich nicht im Browser erzeugen. Der Ordner{" "}
        <span className="font-mono">dist/SpecialsOrderGuard/</span> ist danach direkt
        einsetzbar. Wer weder Docker noch ein .NET SDK installieren will, nutzt stattdessen
        die mitgelieferte GitHub-Actions-Pipeline{" "}
        (<span className="font-mono">.github/workflows/release.yml</span>): sie liefert das
        kompilierte Release-ZIP und pflegt das Jellyfin-Repository automatisch.
      </p>

      <div aria-live="polite" className="mt-3 min-h-[20px]">
        {status === "done" && result && (
          <>
            <p className="flex items-center gap-2 text-[12.5px] text-emerald-300">
              <CheckCircle2 className="h-3.5 w-3.5" />
              Archiv erstellt: {result.count} Dateien, {formatBytes(result.bytes)} –
              Download an den Browser uebergeben.
            </p>
            <p className="mt-1.5 text-[12px] leading-relaxed text-[#7d7a8c]">
              Erscheint keine Datei im Download-Ordner, blockiert die eingebettete
              Vorschau den Download. Dann die Vorschau in einem eigenen Browser-Tab
              oeffnen und den Button dort erneut nutzen.
            </p>
          </>
        )}
        {status === "error" && (
          <p className="flex items-center gap-2 text-[12.5px] text-rose-300">
            <AlertCircle className="h-3.5 w-3.5" />
            Das ZIP konnte nicht erstellt werden. Bitte die Seite neu laden und erneut
            versuchen.
          </p>
        )}
      </div>
    </div>
  );
}

export default PluginZipDownload;
