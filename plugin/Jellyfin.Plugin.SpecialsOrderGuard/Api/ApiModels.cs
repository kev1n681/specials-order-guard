using System;
using System.Collections.Generic;
using Jellyfin.Plugin.SpecialsOrderGuard.Core;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Api;

/// <summary>
/// Anfrage zum Starten eines Scans.
/// </summary>
public sealed class StartScanRequest
{
    /// <summary>Gets or sets a value indicating whether die Aenderungen direkt geschrieben werden.</summary>
    public bool Apply { get; set; }

    /// <summary>Gets or sets a value indicating whether das Schreiben trotz aktivem DryRun erzwungen wird.</summary>
    public bool Force { get; set; }

    /// <summary>Gets or sets eine optionale Einschraenkung auf bestimmte Serien-IDs.</summary>
    public List<string>? SeriesIds { get; set; }
}

/// <summary>
/// Antwort auf den Start eines Scans.
/// </summary>
public sealed class StartScanResponse
{
    /// <summary>Gets or sets a value indicating whether der Scan gestartet wurde.</summary>
    public bool Started { get; set; }

    /// <summary>Gets or sets die Fehlermeldung.</summary>
    public string? Error { get; set; }
}

/// <summary>
/// Statusantwort der Statusabfrage.
/// </summary>
public sealed class ScanStatusResponse
{
    /// <summary>Gets or sets a value indicating whether ein Scan laeuft.</summary>
    public bool IsRunning { get; set; }

    /// <summary>Gets or sets der Fortschritt in Prozent.</summary>
    public double Progress { get; set; }

    /// <summary>Gets or sets der aktuelle Schritt.</summary>
    public string? Step { get; set; }

    /// <summary>Gets or sets der Startzeitpunkt.</summary>
    public DateTimeOffset? StartedAt { get; set; }

    /// <summary>Gets or sets der Endzeitpunkt.</summary>
    public DateTimeOffset? FinishedAt { get; set; }

    /// <summary>Gets or sets die Fehlermeldung.</summary>
    public string? Error { get; set; }

    /// <summary>Gets or sets die letzte Statusmeldung.</summary>
    public string? Message { get; set; }

    /// <summary>Gets or sets a value indicating whether der letzte Scan Aenderungen geschrieben hat.</summary>
    public bool LastScanApplied { get; set; }

    /// <summary>Gets or sets der Zeitpunkt des letzten Berichts.</summary>
    public DateTimeOffset? ReportGeneratedAt { get; set; }

    /// <summary>Gets or sets a value indicating whether DryRun aktiv ist.</summary>
    public bool DryRun { get; set; }
}

/// <summary>
/// Eine auswaehlbare Bibliothek.
/// </summary>
public sealed class LibraryOption
{
    /// <summary>Gets or sets die ID.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets der Name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets die Ordnerpfade.</summary>
    public List<string> Locations { get; set; } = new();
}

/// <summary>
/// Eine Serie fuer die Auswahl im Einstellungs-Tab.
/// </summary>
public sealed class SeriesOption
{
    /// <summary>Gets or sets die Serien-ID.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets der Serienname.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets der Bibliotheksname.</summary>
    public string? LibraryName { get; set; }

    /// <summary>Gets or sets das Produktionsjahr.</summary>
    public int? ProductionYear { get; set; }
}

/// <summary>
/// Ergebnis eines Verbindungstests.
/// </summary>
public sealed class ConnectionTestResult
{
    /// <summary>Gets or sets a value indicating whether der Test erfolgreich war.</summary>
    public bool Success { get; set; }

    /// <summary>Gets or sets die Meldung.</summary>
    public string Message { get; set; } = string.Empty;
}

/// <summary>
/// Uebersicht eines Snapshots fuer die Listenansicht.
/// </summary>
public sealed class SnapshotSummary
{
    /// <summary>Gets or sets die Snapshot-ID.</summary>
    public string SnapshotId { get; set; } = string.Empty;

    /// <summary>Gets or sets der Erstellungszeitpunkt.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Gets or sets die Art.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether der Snapshot aus einem DryRun stammt.</summary>
    public bool DryRun { get; set; }

    /// <summary>Gets or sets die Plugin-Version.</summary>
    public string PluginVersion { get; set; } = string.Empty;

    /// <summary>Gets or sets die Anzahl der Eintraege.</summary>
    public int EntryCount { get; set; }

    /// <summary>Gets or sets die betroffenen Serien.</summary>
    public List<SnapshotSeriesInfo> Series { get; set; } = new();
}

/// <summary>
/// Eine von einem Snapshot betroffene Serie.
/// </summary>
public sealed class SnapshotSeriesInfo
{
    /// <summary>Gets or sets die Serien-ID.</summary>
    public string SeriesId { get; set; } = string.Empty;

    /// <summary>Gets or sets der Serienname.</summary>
    public string? SeriesName { get; set; }

    /// <summary>Gets or sets die Anzahl der Eintraege.</summary>
    public int EntryCount { get; set; }
}

/// <summary>
/// Ein einzelner Diff-Eintrag eines Snapshots.
/// </summary>
public sealed class SnapshotDiffEntry
{
    /// <summary>Gets or sets die Item-ID.</summary>
    public string ItemId { get; set; } = string.Empty;

    /// <summary>Gets or sets der Item-Titel.</summary>
    public string? ItemName { get; set; }

    /// <summary>Gets or sets die Serien-ID.</summary>
    public string SeriesId { get; set; } = string.Empty;

    /// <summary>Gets or sets der Serienname.</summary>
    public string? SeriesName { get; set; }

    /// <summary>Gets or sets die Staffelnummer.</summary>
    public int? SeasonNumber { get; set; }

    /// <summary>Gets or sets die Episodennummer.</summary>
    public int? EpisodeNumber { get; set; }

    /// <summary>Gets or sets die Werte vorher.</summary>
    public SnapshotFieldValues Before { get; set; } = new();

    /// <summary>Gets or sets die Werte nachher.</summary>
    public SnapshotFieldValues After { get; set; } = new();
}

/// <summary>
/// Detailansicht eines Snapshots.
/// </summary>
public sealed class SnapshotDetail
{
    /// <summary>Gets or sets die Snapshot-ID.</summary>
    public string SnapshotId { get; set; } = string.Empty;

    /// <summary>Gets or sets der Erstellungszeitpunkt.</summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Gets or sets die Art.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether der Snapshot aus einem DryRun stammt.</summary>
    public bool DryRun { get; set; }

    /// <summary>Gets or sets die Plugin-Version.</summary>
    public string PluginVersion { get; set; } = string.Empty;

    /// <summary>Gets or sets die Anzahl der Eintraege.</summary>
    public int EntryCount { get; set; }

    /// <summary>Gets or sets die betroffenen Serien.</summary>
    public List<SnapshotSeriesInfo> Series { get; set; } = new();

    /// <summary>Gets or sets die Diff-Eintraege.</summary>
    public List<SnapshotDiffEntry> Entries { get; set; } = new();
}

/// <summary>
/// Antwort eines Rollbacks.
/// </summary>
public sealed class RollbackResponse
{
    /// <summary>Gets or sets die Anzahl zurueckgesetzter Items.</summary>
    public int UpdatedItems { get; set; }

    /// <summary>Gets or sets die Anzahl betroffener Serien.</summary>
    public int AppliedSeries { get; set; }

    /// <summary>Gets or sets die ID des Undo-Snapshots.</summary>
    public string? UndoSnapshotId { get; set; }

    /// <summary>Gets or sets die Meldungen.</summary>
    public List<string> Messages { get; set; } = new();
}
