using System;
using System.Collections.Generic;
using Jellyfin.Plugin.SpecialsOrderGuard.Configuration;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Core;

/// <summary>
/// Adressiert eine Episode innerhalb einer Staffel.
/// </summary>
/// <param name="Season">Staffelnummer.</param>
/// <param name="Episode">Episodennummer.</param>
public readonly record struct EpisodeSlot(int Season, int Episode)
{
    /// <inheritdoc />
    public override string ToString() => $"S{Season:D2}E{Episode:D2}";
}

/// <summary>
/// Zielposition, wie sie aus Provider-, lokalen oder KI-Daten gelesen wurde.
/// </summary>
public sealed class PlacementTarget
{
    /// <summary>
    /// Gets or sets die Art der Zielposition.
    /// </summary>
    public SpecialTargetType Type { get; set; } = SpecialTargetType.Unknown;

    /// <summary>
    /// Gets or sets die Staffel der Zielposition.
    /// </summary>
    public int? Season { get; set; }

    /// <summary>
    /// Gets or sets die Episode der Zielposition.
    /// </summary>
    public int? Episode { get; set; }

    /// <summary>
    /// Gets a value indicating whether eine verwertbare Position beschrieben ist.
    /// </summary>
    public bool IsUsable => Type != SpecialTargetType.Unknown && Season is > 0;

    /// <summary>
    /// Erzeugt eine "nach Episode"-Position.
    /// </summary>
    /// <param name="season">Staffel.</param>
    /// <param name="episode">Episode.</param>
    /// <returns>Die Position.</returns>
    public static PlacementTarget AfterEpisode(int season, int episode) =>
        new() { Type = SpecialTargetType.AfterEpisode, Season = season, Episode = episode };

    /// <summary>
    /// Erzeugt eine "vor Episode"-Position.
    /// </summary>
    /// <param name="season">Staffel.</param>
    /// <param name="episode">Episode.</param>
    /// <returns>Die Position.</returns>
    public static PlacementTarget BeforeEpisode(int season, int episode) =>
        new() { Type = SpecialTargetType.BeforeEpisode, Season = season, Episode = episode };

    /// <summary>
    /// Erzeugt eine "nach Staffelende"-Position.
    /// </summary>
    /// <param name="season">Staffel.</param>
    /// <returns>Die Position.</returns>
    public static PlacementTarget AfterSeason(int season) =>
        new() { Type = SpecialTargetType.AfterSeason, Season = season };

    /// <inheritdoc />
    public override string ToString() => Type switch
    {
        SpecialTargetType.AfterEpisode => $"nach S{Season:D2}E{Episode:D2}",
        SpecialTargetType.BeforeEpisode => $"vor S{Season:D2}E{Episode:D2}",
        SpecialTargetType.AfterSeason => $"nach Staffel {Season}",
        _ => "unbekannt"
    };
}

/// <summary>
/// Fertige Jellyfin-Positionierung eines Specials.
/// </summary>
public sealed class ResolvedPlacement
{
    /// <summary>
    /// Gets or sets der Wert fuer <c>AirsBeforeSeasonNumber</c>.
    /// </summary>
    public int? AirsBeforeSeasonNumber { get; set; }

    /// <summary>
    /// Gets or sets der Wert fuer <c>AirsBeforeEpisodeNumber</c>.
    /// </summary>
    public int? AirsBeforeEpisodeNumber { get; set; }

    /// <summary>
    /// Gets or sets der Wert fuer <c>AirsAfterSeasonNumber</c>.
    /// </summary>
    public int? AirsAfterSeasonNumber { get; set; }

    /// <summary>
    /// Gets a value indicating whether keine Position gesetzt ist.
    /// </summary>
    public bool IsEmpty =>
        AirsBeforeSeasonNumber is null && AirsBeforeEpisodeNumber is null && AirsAfterSeasonNumber is null;

    /// <summary>
    /// Vergleicht zwei Positionen feldweise.
    /// </summary>
    /// <param name="other">Die andere Position.</param>
    /// <returns><c>true</c>, wenn alle drei Felder identisch sind.</returns>
    public bool Matches(ResolvedPlacement? other)
    {
        return other is not null
               && AirsBeforeSeasonNumber == other.AirsBeforeSeasonNumber
               && AirsBeforeEpisodeNumber == other.AirsBeforeEpisodeNumber
               && AirsAfterSeasonNumber == other.AirsAfterSeasonNumber;
    }

    /// <summary>
    /// Erzeugt eine lesbare Darstellung.
    /// </summary>
    /// <returns>Beschreibung der Position.</returns>
    public string Describe()
    {
        if (AirsBeforeEpisodeNumber is int be && AirsBeforeSeasonNumber is int bs)
        {
            return $"vor S{bs:D2}E{be:D2}";
        }

        if (AirsAfterSeasonNumber is int after)
        {
            return $"nach Staffel {after:D2}";
        }

        return "keine Position";
    }
}

/// <summary>
/// Effektive, ggf. durch Serien-Override angepasste Optionen.
/// </summary>
public sealed class EffectiveSeriesOptions
{
    /// <summary>
    /// Gets or sets die Policy.
    /// </summary>
    public PlacementPolicy Policy { get; set; } = PlacementPolicy.StrictAllComplete;

    /// <summary>
    /// Gets or sets a value indicating whether nur geplant wird.
    /// </summary>
    public bool DryRun { get; set; } = true;

    /// <summary>
    /// Gets or sets die Mindestdateigroesse.
    /// </summary>
    public long MinimumFileSizeBytes { get; set; } = 10L * 1024 * 1024;

    /// <summary>
    /// Gets or sets die Laufzeit-Toleranz.
    /// </summary>
    public double RuntimeTolerancePercent { get; set; } = 25d;

    /// <summary>
    /// Gets or sets a value indicating whether existierende Airs-Werte ueberschrieben werden.
    /// </summary>
    public bool OverwriteExistingPlacements { get; set; }

    /// <summary>
    /// Gets or sets der KI-Schwellenwert.
    /// </summary>
    public double AiConfidenceThreshold { get; set; } = 0.8d;

    /// <summary>
    /// Gets or sets a value indicating whether KI genutzt wird.
    /// </summary>
    public bool UseAiPlacement { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether ein Serien-Override aktiv war.
    /// </summary>
    public bool HasOverride { get; set; }

    /// <summary>
    /// Erzeugt die effektiven Optionen aus der globalen Konfiguration und einem Override.
    /// </summary>
    /// <param name="configuration">Globale Konfiguration.</param>
    /// <param name="seriesId">Serien-ID.</param>
    /// <returns>Die effektiven Optionen.</returns>
    public static EffectiveSeriesOptions From(PluginConfiguration configuration, string seriesId)
    {
        var options = new EffectiveSeriesOptions
        {
            Policy = configuration.Policy,
            DryRun = configuration.DryRun,
            MinimumFileSizeBytes = configuration.MinimumFileSizeBytes,
            RuntimeTolerancePercent = configuration.RuntimeTolerancePercent,
            OverwriteExistingPlacements = configuration.OverwriteExistingPlacements,
            AiConfidenceThreshold = configuration.AiConfidenceThreshold,
            UseAiPlacement = configuration.UseAiPlacement,
            HasOverride = false
        };

        configuration.GetOverride(seriesId)?.ApplyTo(options);
        return options;
    }
}

/// <summary>
/// Ein lokal vorhandenes Special mit allen Analyseergebnissen.
/// </summary>
public sealed class SpecialCandidate
{
    /// <summary>Gets or sets die Jellyfin-Item-ID.</summary>
    public required string Id { get; set; }

    /// <summary>Gets or sets der Titel.</summary>
    public required string Title { get; set; }

    /// <summary>Gets or sets das Overview.</summary>
    public string? Overview { get; set; }

    /// <summary>Gets or sets der Dateipfad.</summary>
    public string? Path { get; set; }

    /// <summary>Gets or sets das PremiereDate.</summary>
    public DateTime? PremiereDate { get; set; }

    /// <summary>Gets or sets die aktuelle Staffelnummer.</summary>
    public int? SeasonNumber { get; init; }

    /// <summary>Gets or sets die aktuelle Episodennummer.</summary>
    public int? EpisodeNumber { get; init; }

    /// <summary>Gets or sets die aktuelle Jellyfin-Episodennummer (IndexNumber).</summary>
    public int? ExistingIndexNumber { get; init; }

    /// <summary>Gets or sets der aktuelle SortName.</summary>
    public string? ExistingSortName { get; init; }

    /// <summary>Gets or sets der aktuell gesetzte AirsBeforeSeasonNumber.</summary>
    public int? ExistingAirsBeforeSeasonNumber { get; init; }

    /// <summary>Gets or sets der aktuell gesetzte AirsBeforeEpisodeNumber.</summary>
    public int? ExistingAirsBeforeEpisodeNumber { get; init; }

    /// <summary>Gets or sets der aktuell gesetzte AirsAfterSeasonNumber.</summary>
    public int? ExistingAirsAfterSeasonNumber { get; init; }

    /// <summary>Gets or sets die aktuell gesetzten LockedFields.</summary>
    public IReadOnlyList<string> ExistingLockedFields { get; init; } = Array.Empty<string>();

    /// <summary>Gets or sets die tatsaechliche Laufzeit in Ticks.</summary>
    public long? ActualRuntimeTicks { get; init; }

    /// <summary>Gets or sets die Dateigroesse in Bytes.</summary>
    public long? FileSizeBytes { get; init; }

    /// <summary>Gets or sets a value indicating whether ein Video-Stream existiert.</summary>
    public bool HasVideoStream { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether die Datei lesbar ist.</summary>
    public bool IsReadable { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether es sich um ein virtuelles Item handelt.</summary>
    public bool IsVirtual { get; init; }

    /// <summary>Gets or sets die Provider-IDs des Items.</summary>
    public Dictionary<string, string> ProviderIds { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets or sets die aus Provider-Daten gelesene Position.</summary>
    public PlacementTarget? ProviderPlacement { get; set; }

    /// <summary>Gets or sets die Quelle der Provider-Position (TVDB/TMDB).</summary>
    public string? ProviderSource { get; set; }

    /// <summary>Gets or sets der Provider-Episodenindex (Season-00-Nummer).</summary>
    public int? ProviderEpisodeIndex { get; set; }

    /// <summary>Gets or sets die Soll-Laufzeit in Ticks.</summary>
    public long? ExpectedRuntimeTicks { get; set; }

    /// <summary>Gets or sets das Soll-Overview.</summary>
    public string? ExpectedOverview { get; set; }

    /// <summary>Gets or sets die aus lokaler Analyse gelesene Position.</summary>
    public PlacementTarget? LocalPlacement { get; set; }

    /// <summary>Gets or sets die Quelle der lokalen Position.</summary>
    public string? LocalSource { get; set; }

    /// <summary>Gets or sets a value indicating whether die lokale Position stark belastbar ist.</summary>
    public bool LocalPlacementIsStrong { get; set; }

    /// <summary>Gets or sets die aus dem Dateinamen gelesene absolute Episodennummer.</summary>
    public int? LocalAbsoluteEpisodeNumber { get; set; }

    /// <summary>Gets or sets die von der KI vorgeschlagene Position.</summary>
    public PlacementTarget? AiPlacement { get; set; }

    /// <summary>Gets or sets die KI-Confidence.</summary>
    public double AiConfidence { get; set; }

    /// <summary>Gets or sets die KI-Begruendung.</summary>
    public string? AiReasoning { get; set; }

    /// <summary>Gets or sets a value indicating whether die KI eine Position geliefert hat,
    /// die wegen zu geringer Confidence verworfen wurde.</summary>
    public bool AiRejectedLowConfidence { get; set; }

    /// <summary>Gets or sets die final aufgeloeste Position.</summary>
    public ResolvedPlacement ResolvedPlacement { get; set; } = new();

    /// <summary>Gets or sets die finale Herkunft.</summary>
    public PlacementOrigin Origin { get; set; } = PlacementOrigin.None;

    /// <summary>Gets or sets die finale Confidence.</summary>
    public double ResolvedConfidence { get; set; }

    /// <summary>Gets or sets der Kurzauszug der Untertitel.</summary>
    public string? SubtitleSnippet { get; set; }

    /// <summary>Gets or sets die gefundene NFO-Datei.</summary>
    public string? NfoFile { get; set; }

    /// <summary>Gets or sets a value indicating whether das Special einer erwarteten Provider-Episode zugeordnet wurde.</summary>
    public bool MatchedToExpected { get; set; }

    /// <summary>Gets or sets a value indicating whether der Titel als Extra (Trailer etc.) erkannt wurde.</summary>
    public bool IsExtra { get; set; }

    /// <summary>Gets or sets a value indicating whether das Item uebersprungen wird.</summary>
    public bool IsIgnored { get; set; }

    /// <summary>Gets a value indicating whether eine Zielposition vorhanden ist.</summary>
    public bool HasPlacement => !ResolvedPlacement.IsEmpty;
}

/// <summary>
/// Ein laut Provider zu erwartendes Special.
/// </summary>
public sealed class ExpectedSpecial
{
    /// <summary>Gets or sets die Provider-Episoden-ID.</summary>
    public string? ProviderEpisodeId { get; set; }

    /// <summary>Gets or sets der Index innerhalb von Season 00.</summary>
    public int? ProviderEpisodeIndex { get; set; }

    /// <summary>Gets or sets der Titel.</summary>
    public required string Title { get; set; }

    /// <summary>Gets or sets das Overview.</summary>
    public string? Overview { get; set; }

    /// <summary>Gets or sets das Ausstrahlungsdatum.</summary>
    public DateTime? Aired { get; set; }

    /// <summary>Gets or sets die Laufzeit in Minuten.</summary>
    public int? RuntimeMinutes { get; set; }

    /// <summary>Gets or sets die Soll-Position laut Provider.</summary>
    public PlacementTarget? Placement { get; set; }

    /// <summary>Gets or sets die Quelle (TVDB/TMDB).</summary>
    public string Source { get; set; } = "TVDB";

    /// <summary>Gets or sets a value indicating whether die Episode als Extra gilt.</summary>
    public bool IsExtra { get; set; }

    /// <summary>Gets or sets die zugeordnete lokale Item-ID.</summary>
    public string? MatchedSpecialId { get; set; }

    /// <summary>Gets or sets die regulaere Episode, in der dieser Special bereits steckt.</summary>
    public EpisodeSlot? IntegratedSlot { get; set; }

    /// <summary>Gets or sets die Begruendung der Integration.</summary>
    public string? IntegratedReason { get; set; }
}

/// <summary>
/// Ein Item, das weder eine zuordenbare regulaere Episode noch ein Special ist.
/// Typischerweise eine regulaere Folge, deren Staffel/Episode Jellyfin nicht lesen
/// konnte - sie landet dann ohne Staffelnummer (und damit faktisch in Season 00).
/// </summary>
public sealed class UnassignedEpisode
{
    /// <summary>Gets or sets die Item-ID.</summary>
    public required string Id { get; set; }

    /// <summary>Gets or sets der Titel.</summary>
    public required string Title { get; set; }

    /// <summary>Gets or sets der Dateipfad.</summary>
    public string? Path { get; set; }

    /// <summary>Gets or sets die von Jellyfin gelesene Staffelnummer (meist <c>null</c>).</summary>
    public int? SeasonNumber { get; init; }

    /// <summary>Gets or sets die von Jellyfin gelesene Episodennummer (meist <c>null</c>).</summary>
    public int? EpisodeNumber { get; init; }

    /// <summary>Gets or sets die aus dem Dateinamen gelesene Staffelnummer.</summary>
    public int? GuessedSeason { get; set; }

    /// <summary>Gets or sets die aus dem Dateinamen gelesene Episodennummer.</summary>
    public int? GuessedEpisode { get; set; }

    /// <summary>Gets or sets die Begruendung, warum das Item kein Special ist.</summary>
    public string? Reason { get; set; }

    /// <summary>
    /// Gets eine lesbare Kurzbeschreibung der vermuteten Position.
    /// </summary>
    /// <returns>Die Beschreibung.</returns>
    public string DescribeGuess()
    {
        if (GuessedSeason is int season && GuessedEpisode is int episode)
        {
            return $"vermutlich S{season:D2}E{episode:D2}";
        }

        if (GuessedEpisode is int onlyEpisode)
        {
            return $"vermutlich Episode {onlyEpisode:D2} (Staffel unklar)";
        }

        if (GuessedSeason is int onlySeason)
        {
            return $"vermutlich Staffel {onlySeason:D2}";
        }

        return "Staffel/Episode unklar";
    }
}

/// <summary>
/// Ergebnis der Analyse einer Serie.
/// </summary>
public sealed class SeriesAnalysis
{
    /// <summary>Gets or sets die Serien-ID.</summary>
    public required string SeriesId { get; set; }

    /// <summary>Gets or sets der Serienname.</summary>
    public required string SeriesName { get; set; }

    /// <summary>Gets or sets der Serienpfad.</summary>
    public string? SeriesPath { get; set; }

    /// <summary>Gets or sets die Bibliotheks-ID.</summary>
    public string? LibraryId { get; set; }

    /// <summary>Gets or sets der Bibliotheksname.</summary>
    public string? LibraryName { get; set; }

    /// <summary>Gets or sets das Produktionsjahr.</summary>
    public int? ProductionYear { get; set; }

    /// <summary>Gets or sets die TVDB-ID.</summary>
    public string? TvdbId { get; set; }

    /// <summary>Gets or sets die TMDB-ID.</summary>
    public string? TmdbId { get; set; }

    /// <summary>Gets or sets die IMDb-ID.</summary>
    public string? ImdbId { get; set; }

    /// <summary>Gets die regulaeren Episoden der Serie.</summary>
    public HashSet<EpisodeSlot> RegularEpisodes { get; } = new();

    /// <summary>Gets die Ausstrahlungsdaten der regulaeren Episoden.</summary>
    public Dictionary<EpisodeSlot, DateTime?> EpisodeAirDates { get; } = new();

    /// <summary>Gets die Titel der regulaeren Episoden (fuer den Abgleich integrierter Specials).</summary>
    public Dictionary<EpisodeSlot, string> RegularEpisodeTitles { get; } = new();

    /// <summary>Gets die lokal vorhandenen Specials.</summary>
    public List<SpecialCandidate> Specials { get; } = new();

    /// <summary>Gets die Dateien, die weder Special noch zuordenbare regulaere Episode sind.</summary>
    public List<UnassignedEpisode> UnassignedEpisodes { get; } = new();

    /// <summary>Gets die erwarteten Specials (Provider).</summary>
    public List<ExpectedSpecial> ExpectedSpecials { get; } = new();

    /// <summary>Gets die Befunde.</summary>
    public List<IntegrityIssue> Issues { get; } = new();

    /// <summary>Gets die Hinweise zur Analyse.</summary>
    public List<string> Notes { get; } = new();

    /// <summary>Gets or sets a value indicating whether Provider-Daten vorliegen.</summary>
    public bool ProviderDataAvailable { get; set; }

    /// <summary>Gets or sets a value indicating whether ein Provider-Aufruf fehlgeschlagen ist.</summary>
    public bool ProviderFailed { get; set; }

    /// <summary>Gets or sets der Status.</summary>
    public SeriesStatus Status { get; set; } = SeriesStatus.NotAnalyzed;

    /// <summary>Gets or sets a value indicating whether Aenderungen angewendet werden duerfen.</summary>
    public bool EligibleForApply { get; set; }

    /// <summary>Gets or sets der Plan.</summary>
    public SeriesPlan? Plan { get; set; }

    /// <summary>Gets or sets die effektiven Optionen.</summary>
    public EffectiveSeriesOptions Options { get; set; } = new();
}

/// <summary>
/// Ein einzelner Befund der Vollstaendigkeits- und Integritaetspruefung.
/// </summary>
public sealed class IntegrityIssue
{
    /// <summary>Gets or sets der Befund-Code.</summary>
    public required string Code { get; set; }

    /// <summary>Gets or sets der Schweregrad.</summary>
    public IssueSeverity Severity { get; set; } = IssueSeverity.Warning;

    /// <summary>Gets or sets die Meldung.</summary>
    public required string Message { get; set; }

    /// <summary>Gets or sets die betroffene Item-ID.</summary>
    public string? ItemId { get; set; }

    /// <summary>Gets or sets der betroffene Titel.</summary>
    public string? ItemTitle { get; set; }

    /// <summary>Gets or sets a value indicating whether der Befund die Anwendung blockiert.</summary>
    public bool IsBlocking { get; set; }
}
