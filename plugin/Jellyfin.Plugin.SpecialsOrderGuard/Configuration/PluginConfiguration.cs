using System;
using System.Collections.Generic;
using Jellyfin.Plugin.SpecialsOrderGuard.Core;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Configuration;

/// <summary>
/// Persistente Plugin-Konfiguration (wird von Jellyfin als XML gespeichert).
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    // ---------------------------------------------------------------------
    // Steuerung / Sicherheit
    // ---------------------------------------------------------------------

    /// <summary>
    /// Gets or sets a value indicating whether Aenderungen nur geplant, aber nicht geschrieben werden.
    /// </summary>
    public bool DryRun { get; set; } = true;

    /// <summary>
    /// Gets or sets die Steuerungs-Policy (global).
    /// </summary>
    public PlacementPolicy Policy { get; set; } = PlacementPolicy.StrictAllComplete;

    /// <summary>
    /// Gets or sets a value indicating whether bei einem Library-Update automatisch analysiert wird.
    /// </summary>
    public bool AutoScanAfterLibraryUpdate { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether ein automatischer Scan auch schreiben darf (nur ohne DryRun wirksam).
    /// </summary>
    public bool AutoApply { get; set; }

    /// <summary>
    /// Gets or sets die Wartezeit in Minuten, die nach der letzten Library-Aenderung verstreicht,
    /// bevor der automatische Scan startet (Sammlung von Massen-Updates).
    /// </summary>
    public int AutoScanDebounceMinutes { get; set; } = 10;

    // ---------------------------------------------------------------------
    // Schreibverhalten
    // ---------------------------------------------------------------------

    /// <summary>
    /// Gets or sets a value indicating whether bereits gesetzte Airs-Werte ueberschrieben werden.
    /// </summary>
    public bool OverwriteExistingPlacements { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether gesetzte Felder gegen Metadaten-Refreshes gesperrt werden.
    /// </summary>
    public bool LockPlacedFields { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether SortName der Specials mitnormalisiert wird.
    /// </summary>
    public bool NormalizeSpecialSortNames { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether vorhandene .nfo-Dateien mitgeschrieben werden.
    /// </summary>
    public bool WriteNfoFiles { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether <c>DisplaySpecialsWithinSeasons</c> serverseitig erzwungen wird.
    /// </summary>
    public bool EnsureDisplaySpecialsWithinSeasons { get; set; } = true;

    // ---------------------------------------------------------------------
    // Bibliotheken
    // ---------------------------------------------------------------------

    /// <summary>
    /// Gets or sets die ausgewaehlten Bibliotheks-IDs (VirtualFolder ItemId). Leer = alle Serien-Bibliotheken.
    /// </summary>
    public string[] SelectedLibraryIds { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Gets or sets Serien-IDs, die grundsaetzlich ausgeschlossen sind.
    /// </summary>
    public string[] ExcludedSeriesIds { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Gets or sets Serien-IDs einer Allowlist. Ist die Liste gefuellt, werden ausschliesslich diese Serien bearbeitet.
    /// </summary>
    public string[] AllowedSeriesIds { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Gets or sets Serien-Namen (Teiltreffer, case-insensitive), die ausgeschlossen sind.
    /// </summary>
    public string[] ExcludedSeriesNames { get; set; } = Array.Empty<string>();

    // ---------------------------------------------------------------------
    // Provider
    // ---------------------------------------------------------------------

    /// <summary>
    /// Gets or sets a value indicating whether TVDB genutzt wird.
    /// </summary>
    public bool UseTvdb { get; set; } = true;

    /// <summary>
    /// Gets or sets der TVDB-v4-API-Key.
    /// </summary>
    public string TvdbApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether TMDB genutzt wird.
    /// </summary>
    public bool UseTmdb { get; set; } = true;

    /// <summary>
    /// Gets or sets der TMDB-API-Key oder Read-Access-Token.
    /// </summary>
    public string TmdbApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets a value indicating whether der TMDB-Wert als Bearer-Token gesendet wird.
    /// </summary>
    public bool TmdbUseBearerToken { get; set; }

    /// <summary>
    /// Gets or sets die Sprache fuer Provider-Abfragen (z. B. de-DE).
    /// </summary>
    public string MetadataLanguage { get; set; } = "de-DE";

    // ---------------------------------------------------------------------
    // KI
    // ---------------------------------------------------------------------

    /// <summary>
    /// Gets or sets a value indicating whether der KI-Abgleich aktiv ist.
    /// </summary>
    public bool UseAiPlacement { get; set; }

    /// <summary>
    /// Gets or sets die Basis-URL eines OpenAI-kompatiblen Endpoints (ohne /chat/completions).
    /// </summary>
    public string AiBaseUrl { get; set; } = "http://host.docker.internal:11434/v1";

    /// <summary>
    /// Gets or sets der API-Key des KI-Endpoints (leer bei lokalen Endpoints).
    /// </summary>
    public string AiApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets der Modellname.
    /// </summary>
    public string AiModel { get; set; } = "llama3.1";

    /// <summary>
    /// Gets or sets der Confidence-Schwellenwert, ab dem KI-Vorschlaege uebernommen werden.
    /// </summary>
    public double AiConfidenceThreshold { get; set; } = 0.80;

    /// <summary>
    /// Gets or sets der Timeout in Sekunden.
    /// </summary>
    public int AiTimeoutSeconds { get; set; } = 120;

    // ---------------------------------------------------------------------
    // Toleranzen / Filter
    // ---------------------------------------------------------------------

    /// <summary>
    /// Gets or sets die Mindestdateigroesse in Bytes.
    /// </summary>
    public long MinimumFileSizeBytes { get; set; } = 10L * 1024 * 1024;

    /// <summary>
    /// Gets or sets die erlaubte Laufzeitabweichung in Prozent.
    /// </summary>
    public double RuntimeTolerancePercent { get; set; } = 25d;

    /// <summary>
    /// Gets or sets a value indicating whether ein Overview Pflicht ist.
    /// </summary>
    public bool RequireOverview { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether ein PremiereDate Pflicht ist.
    /// </summary>
    public bool RequirePremiereDate { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether Trailer/Teaser/Recap bei der Vollstaendigkeitspruefung ignoriert werden.
    /// </summary>
    public bool IgnoreExtras { get; set; } = true;

    /// <summary>
    /// Gets or sets das Regex-Muster fuer Extras.
    /// </summary>
    public string ExtrasIgnoreRegex { get; set; } =
        @"\b(trailer|teaser|recap|behind[\s\-_]?the[\s\-_]?scenes|interview|deleted[\s\-_]?scenes?|promo|bloopers|featurette|making[\s\-_]?of|opening|ending|creditless)\b";

    // ---------------------------------------------------------------------
    // Cache / Snapshots
    // ---------------------------------------------------------------------

    /// <summary>
    /// Gets or sets die Cache-TTL in Stunden.
    /// </summary>
    public int CacheTtlHours { get; set; } = 72;

    /// <summary>
    /// Gets or sets die maximale Anzahl vorgehaltener Snapshots.
    /// </summary>
    public int MaxSnapshotCount { get; set; } = 20;

    /// <summary>
    /// Gets or sets das Mindestintervall zwischen zwei Aufrufen an denselben Host in Millisekunden.
    /// </summary>
    public int ApiMinRequestIntervalMs { get; set; } = 350;

    // ---------------------------------------------------------------------
    // Serien-Overrides
    // ---------------------------------------------------------------------

    /// <summary>
    /// Gets die serienspezifischen Overrides.
    /// </summary>
    public List<SeriesOverride> SeriesOverrides { get; set; } = new();

    /// <summary>
    /// Liefert den Override fuer eine Serie, falls vorhanden.
    /// </summary>
    /// <param name="seriesId">Serien-ID.</param>
    /// <returns>Der Override oder <c>null</c>.</returns>
    public SeriesOverride? GetOverride(string seriesId)
    {
        foreach (var entry in SeriesOverrides)
        {
            if (string.Equals(entry.SeriesId, seriesId, StringComparison.OrdinalIgnoreCase))
            {
                return entry;
            }
        }

        return null;
    }
}
