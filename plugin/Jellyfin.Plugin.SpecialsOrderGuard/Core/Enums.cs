namespace Jellyfin.Plugin.SpecialsOrderGuard.Core;

/// <summary>
/// Steuerung, wann eine Serie automatisch sortiert werden darf.
/// </summary>
public enum PlacementPolicy
{
    /// <summary>
    /// Sortiert erst, wenn alle erwarteten relevanten Specials vollstaendig und fehlerfrei vorhanden sind.
    /// </summary>
    StrictAllComplete = 0,

    /// <summary>
    /// Sortiert alle eindeutig verifizierten Specials ein und meldet den Rest als Warnung.
    /// </summary>
    VerifiedOnly = 1
}

/// <summary>
/// Art der Zielposition eines Specials.
/// </summary>
public enum SpecialTargetType
{
    /// <summary>Keine Position bekannt.</summary>
    Unknown = 0,

    /// <summary>Vor der angegebenen Episode.</summary>
    BeforeEpisode = 1,

    /// <summary>Nach der angegebenen Episode.</summary>
    AfterEpisode = 2,

    /// <summary>Nach dem Ende der angegebenen Staffel.</summary>
    AfterSeason = 3
}

/// <summary>
/// Herkunft einer aufgeloesten Position.
/// </summary>
public enum PlacementOrigin
{
    /// <summary>Keine Quelle.</summary>
    None = 0,

    /// <summary>Bereits vorher gesetzte Airs-Werte am Item.</summary>
    Existing = 1,

    /// <summary>Lokale Datei-/Inhaltsanalyse (NFO, Dateiname, Untertitel).</summary>
    Local = 2,

    /// <summary>TVDB API v4.</summary>
    Tvdb = 3,

    /// <summary>TMDB API.</summary>
    Tmdb = 4,

    /// <summary>OpenAI-kompatibler KI-Endpoint.</summary>
    Ai = 5,

    /// <summary>Abgleich ueber Ausstrahlungsdatum.</summary>
    AirDate = 6
}

/// <summary>
/// Ampel-Status einer Serie im Pruefbericht.
/// </summary>
public enum SeriesStatus
{
    /// <summary>Noch nicht analysiert.</summary>
    NotAnalyzed = 0,

    /// <summary>Vollstaendig und bereits sortiert.</summary>
    CompleteSorted = 1,

    /// <summary>Vollstaendig (Dry-Run bereit).</summary>
    CompleteDryRunReady = 2,

    /// <summary>Unvollstaendig - zurueckgehalten.</summary>
    HoldIncomplete = 3,

    /// <summary>Warnung / Laufzeitabweichung.</summary>
    WarningRuntimeMismatch = 4,

    /// <summary>Konflikt / KI unsicher.</summary>
    ConflictAiUncertain = 5,

    /// <summary>Keine Specials vorhanden.</summary>
    NoSpecials = 6,

    /// <summary>Serie ausgeschlossen.</summary>
    Skipped = 7,

    /// <summary>Fehler bei der Analyse.</summary>
    Error = 8
}

/// <summary>
/// Schweregrad eines Befunds.
/// </summary>
public enum IssueSeverity
{
    /// <summary>Nur Information.</summary>
    Info = 0,

    /// <summary>Warnung.</summary>
    Warning = 1,

    /// <summary>Fehler / blockierend.</summary>
    Error = 2
}

/// <summary>
/// Technische Befund-Codes.
/// </summary>
public static class IssueCodes
{
    /// <summary>Erwarteter Special fehlt lokal.</summary>
    public const string MissingSpecial = "MISSING_SPECIAL";

    /// <summary>Lokale Datei ohne eindeutigen Treffer.</summary>
    public const string UnmatchedLocal = "UNMATCHED_LOCAL";

    /// <summary>Mehrere lokale Dateien auf dieselbe Provider-Episode gemappt.</summary>
    public const string DuplicateMapping = "DUPLICATE_MAPPING";

    /// <summary>Laufzeit weicht stark von der Soll-Laufzeit ab.</summary>
    public const string RuntimeMismatch = "RUNTIME_MISMATCH";

    /// <summary>Metadaten unvollstaendig.</summary>
    public const string MetadataIncomplete = "METADATA_INCOMPLETE";

    /// <summary>Datei nicht lesbar.</summary>
    public const string UnreadableFile = "UNREADABLE_FILE";

    /// <summary>Datei kleiner als die Mindestgroesse.</summary>
    public const string FileTooSmall = "FILE_TOO_SMALL";

    /// <summary>Kein Video-Stream vorhanden.</summary>
    public const string NoVideoStream = "NO_VIDEO_STREAM";

    /// <summary>Datei ist keine Special-Datei, sondern eine regulaere Folge ohne
    /// Staffel-/Episodenzuordnung (Jellyfin legt sie deshalb in Season 00 ab).</summary>
    public const string UnassignedEpisode = "UNASSIGNED_EPISODE";

    /// <summary>Erwarteter Special steckt bereits als regulaere Folge in einer Staffel.</summary>
    public const string IntegratedSpecial = "INTEGRATED_SPECIAL";

    /// <summary>KI-Vorschlag unterhalb des Schwellenwerts.</summary>
    public const string AiUncertain = "AI_UNCERTAIN";

    /// <summary>Provider nicht erreichbar oder kein Treffer.</summary>
    public const string ProviderUnavailable = "PROVIDER_UNAVAILABLE";

    /// <summary>Position konnte nicht ermittelt werden.</summary>
    public const string PositionUnknown = "POSITION_UNKNOWN";

    /// <summary>Regulaere Episode fehlt in der Staffel (Luecke).</summary>
    public const string EpisodeGap = "EPISODE_GAP";
}
