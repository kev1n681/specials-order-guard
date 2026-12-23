using System;
using System.Collections.Generic;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Core;

/// <summary>
/// Gesamtreport eines Analyse-Durchlaufs.
/// </summary>
public sealed class ScanReport
{
    /// <summary>Gets or sets die Scan-ID.</summary>
    public string ScanId { get; set; } = string.Empty;

    /// <summary>Gets or sets der Zeitpunkt der Erzeugung.</summary>
    public DateTimeOffset GeneratedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Gets or sets a value indicating whether der Scan im DryRun lief.</summary>
    public bool DryRun { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether der Scan Schreibzugriffe ausgefuehrt hat.</summary>
    public bool Applied { get; set; }

    /// <summary>Gets or sets die Dauer in Sekunden.</summary>
    public double DurationSeconds { get; set; }

    /// <summary>Gets or sets die Zusammenfassung.</summary>
    public ScanSummary Summary { get; set; } = new();

    /// <summary>Gets die Serienreports.</summary>
    public List<SeriesReport> Series { get; set; } = new();

    /// <summary>Gets die globalen Warnungen.</summary>
    public List<string> Warnings { get; set; } = new();

    /// <summary>Gets die ID des beim Anwenden erzeugten Snapshots.</summary>
    public string? SnapshotId { get; set; }
}

/// <summary>
/// Zusammenfassung eines Scans.
/// </summary>
public sealed class ScanSummary
{
    /// <summary>Gets or sets die Anzahl analysierter Serien.</summary>
    public int SeriesTotal { get; set; }

    /// <summary>Gets or sets die Anzahl vollstaendig sortierter Serien.</summary>
    public int SeriesSorted { get; set; }

    /// <summary>Gets or sets die Anzahl vollstaendiger, Dry-Run-bereiter Serien.</summary>
    public int SeriesDryRunReady { get; set; }

    /// <summary>Gets or sets die Anzahl zurueckgehaltener Serien.</summary>
    public int SeriesHold { get; set; }

    /// <summary>Gets or sets die Anzahl Serien mit Laufzeitwarnung.</summary>
    public int SeriesWarning { get; set; }

    /// <summary>Gets or sets die Anzahl der Konflikte.</summary>
    public int SeriesConflict { get; set; }

    /// <summary>Gets or sets die Anzahl Serien ohne Specials.</summary>
    public int SeriesNoSpecials { get; set; }

    /// <summary>Gets or sets die Anzahl fehlerhaft analysierter Serien.</summary>
    public int SeriesError { get; set; }

    /// <summary>Gets or sets die Anzahl uebersprungener Serien.</summary>
    public int SeriesSkipped { get; set; }

    /// <summary>Gets or sets die Anzahl geplanter Specials.</summary>
    public int SpecialsPlanned { get; set; }

    /// <summary>Gets or sets die Anzahl tatsaechlich angewendeter Specials.</summary>
    public int SpecialsApplied { get; set; }

    /// <summary>Gets or sets die Anzahl fehlender Specials.</summary>
    public int SpecialsMissing { get; set; }

    /// <summary>Gets or sets die Gesamtzahl der Befunde.</summary>
    public int IssueCount { get; set; }
}

/// <summary>
/// Report einer einzelnen Serie.
/// </summary>
public sealed class SeriesReport
{
    /// <summary>Gets or sets die Serien-ID.</summary>
    public string SeriesId { get; set; } = string.Empty;

    /// <summary>Gets or sets der Serienname.</summary>
    public string SeriesName { get; set; } = string.Empty;

    /// <summary>Gets or sets der Serienpfad.</summary>
    public string? SeriesPath { get; set; }

    /// <summary>Gets or sets die Bibliotheks-ID.</summary>
    public string? LibraryId { get; set; }

    /// <summary>Gets or sets der Bibliotheksname.</summary>
    public string? LibraryName { get; set; }

    /// <summary>Gets or sets der Statusname.</summary>
    public string Status { get; set; } = nameof(SeriesStatus.NotAnalyzed);

    /// <summary>Gets or sets das Anzeigelabel des Status.</summary>
    public string StatusLabel { get; set; } = string.Empty;

    /// <summary>Gets or sets der Ampel-Ton (ok, info, warn, error).</summary>
    public string StatusTone { get; set; } = "info";

    /// <summary>Gets or sets die Policy.</summary>
    public string Policy { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether DryRun aktiv war.</summary>
    public bool DryRun { get; set; }

    /// <summary>Gets or sets a value indicating whether ein Serien-Override aktiv war.</summary>
    public bool HasOverride { get; set; }

    /// <summary>Gets or sets die Anzahl regulaerer Episoden.</summary>
    public int RegularEpisodeCount { get; set; }

    /// <summary>Gets or sets die Anzahl lokal vorhandener Specials.</summary>
    public int LocalSpecialCount { get; set; }

    /// <summary>Gets or sets die Anzahl erwarteter Specials.</summary>
    public int ExpectedSpecialCount { get; set; }

    /// <summary>Gets or sets die Anzahl erwarteter Specials, die bereits in einer Staffel stecken.</summary>
    public int IntegratedSpecialCount { get; set; }

    /// <summary>Gets or sets die Anzahl der Dateien ohne Staffel-/Episodenzuordnung.</summary>
    public int UnassignedEpisodeCount { get; set; }

    /// <summary>Gets or sets die Anzahl zu schreibender Aenderungen.</summary>
    public int PlannedChangeCount { get; set; }

    /// <summary>Gets die Dateien ohne Staffel-/Episodenzuordnung (keine Specials).</summary>
    public List<UnassignedEpisodeEntry> UnassignedEpisodes { get; set; } = new();

    /// <summary>Gets die erwarteten Specials, die bereits in einer regulaeren Staffel stecken.</summary>
    public List<IntegratedSpecialEntry> IntegratedSpecials { get; set; } = new();

    /// <summary>Gets or sets die geplante Abspielreihenfolge.</summary>
    public string PlaybackOrder { get; set; } = string.Empty;

    /// <summary>Gets die Specials.</summary>
    public List<SpecialReportEntry> Specials { get; set; } = new();

    /// <summary>Gets die Befunde.</summary>
    public List<IssueReportEntry> Issues { get; set; } = new();

    /// <summary>Gets die Hinweise.</summary>
    public List<string> Notes { get; set; } = new();
}

/// <summary>
/// Report eines einzelnen Specials.
/// </summary>
public sealed class SpecialReportEntry
{
    /// <summary>Gets or sets die Item-ID.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets der Titel.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets die aktuelle SxxExx-Bezeichnung.</summary>
    public string? SeasonEpisode { get; set; }

    /// <summary>Gets or sets der Dateipfad.</summary>
    public string? Path { get; set; }

    /// <summary>Gets or sets die geplante IndexNumber.</summary>
    public int? PlannedIndexNumber { get; set; }

    /// <summary>Gets or sets der geplante SortName.</summary>
    public string? PlannedSortName { get; set; }

    /// <summary>Gets or sets die geplante Position als Text.</summary>
    public string? Position { get; set; }

    /// <summary>Gets or sets der geplante AirsBeforeSeasonNumber.</summary>
    public int? AirsBeforeSeasonNumber { get; set; }

    /// <summary>Gets or sets der geplante AirsBeforeEpisodeNumber.</summary>
    public int? AirsBeforeEpisodeNumber { get; set; }

    /// <summary>Gets or sets der geplante AirsAfterSeasonNumber.</summary>
    public int? AirsAfterSeasonNumber { get; set; }

    /// <summary>Gets or sets die Quelle.</summary>
    public string Source { get; set; } = nameof(PlacementOrigin.None);

    /// <summary>Gets or sets das Anzeigelabel der Quelle.</summary>
    public string SourceLabel { get; set; } = string.Empty;

    /// <summary>Gets or sets die Confidence.</summary>
    public double? Confidence { get; set; }

    /// <summary>Gets or sets die Begruendung.</summary>
    public string? Reasoning { get; set; }

    /// <summary>Gets or sets die Aktion (planned, applied, skipped, held, unchanged).</summary>
    public string Action { get; set; } = "planned";

    /// <summary>Gets or sets a value indicating whether beim Anwenden tatsaechlich Felder geschrieben werden.</summary>
    public bool WillChange { get; set; }

    /// <summary>Gets or sets die tatsaechliche Laufzeit in Minuten.</summary>
    public double? RuntimeMinutes { get; set; }

    /// <summary>Gets or sets die erwartete Laufzeit in Minuten.</summary>
    public double? ExpectedRuntimeMinutes { get; set; }

    /// <summary>Gets or sets die Dateigroesse in MB.</summary>
    public double? FileSizeMb { get; set; }
}

/// <summary>
/// Report eines einzelnen Befunds.
/// </summary>
public sealed class IssueReportEntry
{
    /// <summary>Gets or sets der Befund-Code.</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Gets or sets der Schweregrad.</summary>
    public string Severity { get; set; } = nameof(IssueSeverity.Warning);

    /// <summary>Gets or sets a value indicating whether der Befund blockiert.</summary>
    public bool IsBlocking { get; set; }

    /// <summary>Gets or sets die Meldung.</summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>Gets or sets die Item-ID.</summary>
    public string? ItemId { get; set; }

    /// <summary>Gets or sets der Item-Titel.</summary>
    public string? ItemTitle { get; set; }
}

/// <summary>
/// Eine Datei, die keine Special-Datei ist, aber auch keiner regulaeren
/// Staffel/Episode zugeordnet werden konnte.
/// </summary>
public sealed class UnassignedEpisodeEntry
{
    /// <summary>Gets or sets der Titel.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets der Dateipfad.</summary>
    public string? Path { get; set; }

    /// <summary>Gets or sets die vermutete Position.</summary>
    public string? Guess { get; set; }

    /// <summary>Gets or sets die Begruendung.</summary>
    public string? Reason { get; set; }
}

/// <summary>
/// Ein erwarteter Special, der bereits als regulaere Folge in einer Staffel steckt.
/// </summary>
public sealed class IntegratedSpecialEntry
{
    /// <summary>Gets or sets der Titel.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets die Staffel/Episode, in der der Special steckt.</summary>
    public string? SeasonEpisode { get; set; }

    /// <summary>Gets or sets die Begruendung.</summary>
    public string? Reason { get; set; }
}

/// <summary>
/// Ergebnis eines Anwendungs-Laufs.
/// </summary>
public sealed class ApplyResult
{
    /// <summary>Gets or sets the number of updated items.</summary>
    public int UpdatedItems { get; set; }

    /// <summary>Gets or sets the number of skipped series.</summary>
    public int SkippedSeries { get; set; }

    /// <summary>Gets or sets the number of applied series.</summary>
    public int AppliedSeries { get; set; }

    /// <summary>Gets or sets the snapshot id.</summary>
    public string? SnapshotId { get; set; }

    /// <summary>Gets or sets a value indicating whether the run was a dry run.</summary>
    public bool DryRun { get; set; }

    /// <summary>Gets or sets the messages.</summary>
    public List<string> Messages { get; set; } = new();
}
