using System;
using System.Collections.Generic;
using System.Linq;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Core;

/// <summary>
/// Ein einzelner geplanter Schreibvorgang fuer ein Special.
/// </summary>
public sealed class PlannedSpecial
{
    /// <summary>Gets or sets die Item-ID.</summary>
    public required string Id { get; set; }

    /// <summary>Gets or sets der Titel.</summary>
    public required string Title { get; set; }

    /// <summary>Gets or sets die geplante Position.</summary>
    public required ResolvedPlacement Placement { get; set; }

    /// <summary>Gets or sets die geplante IndexNumber.</summary>
    public int IndexNumber { get; set; }

    /// <summary>Gets or sets der geplante SortName.</summary>
    public string? SortName { get; set; }

    /// <summary>Gets or sets die Herkunft der Position.</summary>
    public PlacementOrigin Origin { get; set; }

    /// <summary>Gets or sets die Confidence.</summary>
    public double Confidence { get; set; }

    /// <summary>Gets or sets die KI-Begruendung.</summary>
    public string? Reasoning { get; set; }

    /// <summary>Gets or sets die bisherigen Werte.</summary>
    public required ExistingValues Previous { get; set; }

    /// <summary>Gets or sets a value indicating whether tatsaechlich etwas geaendert wird.</summary>
    public bool ChangesSomething { get; set; }
}

/// <summary>
/// Die bisherigen Jellyfin-Werte eines Items (fuer Snapshot und Diff).
/// </summary>
public sealed class ExistingValues
{
    /// <summary>Gets or sets die IndexNumber.</summary>
    public int? IndexNumber { get; set; }

    /// <summary>Gets or sets der SortName.</summary>
    public string? SortName { get; set; }

    /// <summary>Gets or sets AirsBeforeSeasonNumber.</summary>
    public int? AirsBeforeSeasonNumber { get; set; }

    /// <summary>Gets or sets AirsBeforeEpisodeNumber.</summary>
    public int? AirsBeforeEpisodeNumber { get; set; }

    /// <summary>Gets or sets AirsAfterSeasonNumber.</summary>
    public int? AirsAfterSeasonNumber { get; set; }

    /// <summary>Gets or sets die bisher gesetzten LockedFields.</summary>
    public List<string> LockedFields { get; set; } = new();

    /// <summary>
    /// Erzeugt eine tiefe Kopie.
    /// </summary>
    /// <returns>Die Kopie.</returns>
    public ExistingValues Clone() => new()
    {
        IndexNumber = IndexNumber,
        SortName = SortName,
        AirsBeforeSeasonNumber = AirsBeforeSeasonNumber,
        AirsBeforeEpisodeNumber = AirsBeforeEpisodeNumber,
        AirsAfterSeasonNumber = AirsAfterSeasonNumber,
        LockedFields = new List<string>(LockedFields)
    };
}

/// <summary>
/// Der komplette Sortierplan einer Serie.
/// </summary>
public sealed class SeriesPlan
{
    /// <summary>Gets die geplanten Specials in Abspielreihenfolge.</summary>
    public List<PlannedSpecial> Specials { get; } = new();

    /// <summary>Gets or sets a value indicating whether mindestens ein Schreibvorgang noetig ist.</summary>
    public bool HasChanges { get; set; }

    /// <summary>Gets or sets die Anzahl tatsaechlich zu schreibender Items.</summary>
    public int ChangeCount { get; set; }
}

/// <summary>
/// Phase 3 (Planungsteil): erzeugt aus der Serienanalyse den konkreten Schreibplan.
/// </summary>
public static class PlacementPlanner
{
    /// <summary>
    /// Baut den Plan fuer eine Serie.
    /// </summary>
    /// <param name="analysis">Die analysierte Serie.</param>
    /// <param name="normalizeSortNames">Ob SortName mitnormalisiert wird.</param>
    /// <param name="blockedSpecialIds">Specials, die nicht angewendet werden duerfen.</param>
    /// <returns>Der Plan.</returns>
    public static SeriesPlan BuildPlan(
        SeriesAnalysis analysis,
        bool normalizeSortNames,
        IReadOnlySet<string>? blockedSpecialIds = null)
    {
        ArgumentNullException.ThrowIfNull(analysis);

        var plan = new SeriesPlan();

        var placeable = analysis.Specials
            .Where(s => !s.IsIgnored && s.HasPlacement)
            .Where(s => blockedSpecialIds is null || !blockedSpecialIds.Contains(s.Id))
            .ToList();

        if (placeable.Count == 0)
        {
            return plan;
        }

        var sortable = placeable
            .Select(s => new SortableSpecial
            {
                Id = s.Id,
                Placement = s.ResolvedPlacement,
                PremiereDate = s.PremiereDate,
                ProviderEpisodeIndex = s.ProviderEpisodeIndex,
                Title = s.Title
            })
            .ToList();

        var ordered = PlacementCalculator.OrderForPlayback(sortable);
        var indexes = PlacementCalculator.AssignIndexNumbers(ordered);
        var byId = placeable.ToDictionary(s => s.Id, StringComparer.Ordinal);

        foreach (var entry in ordered)
        {
            var candidate = byId[entry.Id];
            var index = indexes[entry.Id];

            var planned = new PlannedSpecial
            {
                Id = candidate.Id,
                Title = candidate.Title,
                Placement = candidate.ResolvedPlacement,
                IndexNumber = index,
                SortName = normalizeSortNames
                    ? PlacementCalculator.BuildSortName(index, candidate.Title)
                    : candidate.ExistingSortName,
                Origin = candidate.Origin,
                Confidence = candidate.ResolvedConfidence,
                Reasoning = candidate.AiReasoning,
                Previous = new ExistingValues
                {
                    IndexNumber = candidate.ExistingIndexNumber,
                    SortName = candidate.ExistingSortName,
                    AirsBeforeSeasonNumber = candidate.ExistingAirsBeforeSeasonNumber,
                    AirsBeforeEpisodeNumber = candidate.ExistingAirsBeforeEpisodeNumber,
                    AirsAfterSeasonNumber = candidate.ExistingAirsAfterSeasonNumber,
                    LockedFields = candidate.ExistingLockedFields.ToList()
                }
            };

            var sortNameChanged = normalizeSortNames
                                  && !string.Equals(candidate.ExistingSortName, planned.SortName, StringComparison.Ordinal);

            planned.ChangesSomething =
                candidate.ExistingAirsBeforeSeasonNumber != planned.Placement.AirsBeforeSeasonNumber
                || candidate.ExistingAirsBeforeEpisodeNumber != planned.Placement.AirsBeforeEpisodeNumber
                || candidate.ExistingAirsAfterSeasonNumber != planned.Placement.AirsAfterSeasonNumber
                || candidate.ExistingIndexNumber != planned.IndexNumber
                || sortNameChanged;

            if (planned.ChangesSomething)
            {
                plan.ChangeCount++;
            }

            plan.Specials.Add(planned);
        }

        plan.HasChanges = plan.ChangeCount > 0;
        return plan;
    }
}
