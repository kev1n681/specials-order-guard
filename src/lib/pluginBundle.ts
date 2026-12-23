import JSZip from "jszip";

/**
 * Alle Dateien des Projekts werden zur Build-Zeit als Rohtext eingebettet,
 * damit das ZIP im Browser erzeugt werden kann - ohne Server und ohne zusaetzliche
 * Anfragen an den Entwicklungsserver.
 *
 * Enthalten sind das Plugin-Projekt (plugin/) und die Dateien der Release-Pipeline
 * (.github/workflows/release.yml, manifest.json, README.md) - das Archiv ist damit
 * direkt nach GitHub pushbar.
 */
const rawModules = import.meta.glob(
  [
    "/plugin/**/*",
    "/plugin/.dockerignore",
    "/.github/workflows/release.yml",
    "/manifest.json",
    "/README.md",
  ],
  {
    query: "?raw",
    import: "default",
    eager: true,
  },
) as Record<string, string>;

/** Build-Ausgaben gehoeren nicht ins Quell-Archiv. */
const IGNORED = /(^|\/)(dist|bin|obj|node_modules|\.git)\//;

export const PLUGIN_VERSION = "1.0.0";
export const PLUGIN_ZIP_NAME = `SpecialsOrderGuard-${PLUGIN_VERSION}-src.zip`;
export const PLUGIN_ZIP_ROOT = `SpecialsOrderGuard-${PLUGIN_VERSION}`;

export type BundleFile = { path: string; content: string; bytes: number };

const encoder = new TextEncoder();

export function collectPluginFiles(): BundleFile[] {
  return Object.entries(rawModules)
    .map(([absolute, content]) => ({
      // Pfad relativ zum Projekt-Root: "plugin/..." bleibt "plugin/...", damit das
      // Archiv dieselbe Struktur hat wie das Repository.
      path: absolute.replace(/^\//, ""),
      content,
      bytes: encoder.encode(content as string).length,
    }))
    .filter((file) => !IGNORED.test(file.path))
    .sort((a, b) => a.path.localeCompare(b.path));
}

export function bundleStats(files: BundleFile[]): { count: number; bytes: number } {
  return {
    count: files.length,
    bytes: files.reduce((sum, file) => sum + file.bytes, 0),
  };
}

export function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${Math.round(bytes / 1024)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

export async function createPluginZip(files: BundleFile[]): Promise<Blob> {
  const zip = new JSZip();
  const root = zip.folder(PLUGIN_ZIP_ROOT);

  if (!root) {
    throw new Error("ZIP-Ordner konnte nicht angelegt werden");
  }

  for (const file of files) {
    root.file(file.path, file.content);
  }

  return zip.generateAsync({
    type: "blob",
    compression: "DEFLATE",
    compressionOptions: { level: 9 },
  });
}

export function triggerDownload(blob: Blob, filename: string): void {
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = filename;
  link.rel = "noopener";
  document.body.appendChild(link);
  link.click();
  link.remove();
  window.setTimeout(() => URL.revokeObjectURL(url), 10_000);
}

export async function downloadPluginZip(): Promise<{
  filename: string;
  count: number;
  bytes: number;
}> {
  const files = collectPluginFiles();
  const blob = await createPluginZip(files);
  triggerDownload(blob, PLUGIN_ZIP_NAME);

  return {
    filename: PLUGIN_ZIP_NAME,
    count: files.length,
    bytes: blob.size,
  };
}
