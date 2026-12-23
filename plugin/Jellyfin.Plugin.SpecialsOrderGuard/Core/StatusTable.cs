using System;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Core;

/// <summary>
/// Uebersetzt Status- und Quellwerte in Anzeigelabel und Ampelfarbe. Wird serverseitig
/// berechnet, damit die Konfigurationsseite keine Enum-Tabellen doppelt pflegen muss.
/// </summary>
public static class StatusTable
{
    /// <summary>
    /// Liefert das deutsche Label eines Serienstatus.
    /// </summary>
    /// <param name="status">Der Status.</param>
    /// <returns>Das Label.</returns>
    public static string Label(SeriesStatus status) => status switch
    {
        SeriesStatus.CompleteSorted => "Vollstaendig & sortiert",
        SeriesStatus.CompleteDryRunReady => "Vollstaendig (Dry-Run bereit)",
        SeriesStatus.HoldIncomplete => "Unvollstaendig - zurueckgehalten",
        SeriesStatus.WarningRuntimeMismatch => "Warnung / Laufzeitabweichung",
        SeriesStatus.ConflictAiUncertain => "Konflikt / KI unsicher",
        SeriesStatus.NoSpecials => "Keine Specials",
        SeriesStatus.Skipped => "Uebersprungen",
        SeriesStatus.Error => "Fehler",
        _ => "Nicht analysiert"
    };

    /// <summary>
    /// Liefert den Ampel-Ton eines Serienstatus (ok, info, warn, error).
    /// </summary>
    /// <param name="status">Der Status.</param>
    /// <returns>Der Ton.</returns>
    public static string Tone(SeriesStatus status) => status switch
    {
        SeriesStatus.CompleteSorted => "ok",
        SeriesStatus.CompleteDryRunReady => "info",
        SeriesStatus.HoldIncomplete => "warn",
        SeriesStatus.WarningRuntimeMismatch => "warn",
        SeriesStatus.ConflictAiUncertain => "error",
        SeriesStatus.Error => "error",
        SeriesStatus.Skipped => "muted",
        _ => "muted"
    };

    /// <summary>
    /// Liefert das Anzeigelabel einer Platzierungsquelle.
    /// </summary>
    /// <param name="origin">Die Quelle.</param>
    /// <returns>Das Label.</returns>
    public static string SourceLabel(PlacementOrigin origin) => origin switch
    {
        PlacementOrigin.Tvdb => "TVDB",
        PlacementOrigin.Tmdb => "TMDB",
        PlacementOrigin.Ai => "KI",
        PlacementOrigin.Local => "Lokal",
        PlacementOrigin.AirDate => "Air-Date",
        PlacementOrigin.Existing => "Bestand",
        _ => "Keine"
    };

    /// <summary>
    /// Liefert das Anzeigelabel eines Schweregrads.
    /// </summary>
    /// <param name="severity">Der Schweregrad.</param>
    /// <returns>Das Label.</returns>
    public static string SeverityLabel(IssueSeverity severity) => severity switch
    {
        IssueSeverity.Error => "Fehler",
        IssueSeverity.Warning => "Warnung",
        _ => "Hinweis"
    };

    /// <summary>
    /// Liefert den Ton eines Schweregrads.
    /// </summary>
    /// <param name="severity">Der Schweregrad.</param>
    /// <returns>Der Ton.</returns>
    public static string SeverityTone(IssueSeverity severity) => severity switch
    {
        IssueSeverity.Error => "error",
        IssueSeverity.Warning => "warn",
        _ => "info"
    };

    /// <summary>
    /// Liefert das Label einer Policy.
    /// </summary>
    /// <param name="policy">Die Policy.</param>
    /// <returns>Das Label.</returns>
    public static string PolicyLabel(PlacementPolicy policy) => policy switch
    {
        PlacementPolicy.VerifiedOnly => "VerifiedOnly - nur verifizierte Specials",
        _ => "StrictAllComplete - erst wenn alles vollstaendig ist"
    };

    /// <summary>
    /// Formatiert eine Ticks-Laufzeit als Minutenangabe.
    /// </summary>
    /// <param name="ticks">Die Ticks.</param>
    /// <returns>Die Minuten als Zahl.</returns>
    public static double? ToMinutes(long? ticks) =>
        ticks is long value && value > 0 ? TimeSpan.FromTicks(value).TotalMinutes : null;
}
