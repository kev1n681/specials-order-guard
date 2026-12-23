using Jellyfin.Plugin.SpecialsOrderGuard.Core;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Configuration;

/// <summary>
/// Serienspezifische Ueberschreibung der globalen Einstellungen.
/// </summary>
public class SeriesOverride
{
    /// <summary>
    /// Gets or sets die Serien-ID.
    /// </summary>
    public string SeriesId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets der Serienname (nur fuer die Anzeige).
    /// </summary>
    public string SeriesName { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets die abweichende Policy.
    /// </summary>
    public PlacementPolicy? Policy { get; set; }

    /// <summary>
    /// Gets or sets die abweichende DryRun-Einstellung.
    /// </summary>
    public bool? DryRun { get; set; }

    /// <summary>
    /// Gets or sets die abweichende Mindestdateigroesse.
    /// </summary>
    public long? MinimumFileSizeBytes { get; set; }

    /// <summary>
    /// Gets or sets die abweichende Laufzeit-Toleranz in Prozent.
    /// </summary>
    public double? RuntimeTolerancePercent { get; set; }

    /// <summary>
    /// Gets or sets die abweichende Ueberschreib-Einstellung fuer existierende Airs-Werte.
    /// </summary>
    public bool? OverwriteExistingPlacements { get; set; }

    /// <summary>
    /// Gets or sets den abweichenden KI-Schwellenwert.
    /// </summary>
    public double? AiConfidenceThreshold { get; set; }

    /// <summary>
    /// Gets or sets den abweichenden KI-Modus.
    /// </summary>
    public bool? UseAiPlacement { get; set; }

    /// <summary>
    /// Gets or sets eine freie Notiz.
    /// </summary>
    public string Notes { get; set; } = string.Empty;

    /// <summary>
    /// Wendet den Override auf einen Satz effektiver Optionen an.
    /// </summary>
    /// <param name="options">Die zu aendernden Optionen.</param>
    public void ApplyTo(EffectiveSeriesOptions options)
    {
        options.Policy = Policy ?? options.Policy;
        options.DryRun = DryRun ?? options.DryRun;
        options.MinimumFileSizeBytes = MinimumFileSizeBytes ?? options.MinimumFileSizeBytes;
        options.RuntimeTolerancePercent = RuntimeTolerancePercent ?? options.RuntimeTolerancePercent;
        options.OverwriteExistingPlacements = OverwriteExistingPlacements ?? options.OverwriteExistingPlacements;
        options.AiConfidenceThreshold = AiConfidenceThreshold ?? options.AiConfidenceThreshold;
        options.UseAiPlacement = UseAiPlacement ?? options.UseAiPlacement;
        options.HasOverride = true;
    }
}
