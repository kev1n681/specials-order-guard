using System;
using System.Collections.Generic;
using System.Linq;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Core;

/// <summary>
/// Ein Special, das fuer die Reihenfolgeberechnung sortierbar gemacht wurde.
/// </summary>
public sealed class SortableSpecial
{
    /// <summary>Gets or sets die Item-ID.</summary>
    public required string Id { get; set; }

    /// <summary>Gets or sets die aufgeloeste Position.</summary>
    public required ResolvedPlacement Placement { get; set; }

    /// <summary>Gets or sets das PremiereDate.</summary>
    public DateTime? PremiereDate { get; set; }

    /// <summary>Gets or sets der Provider-Episodenindex.</summary>
    public int? ProviderEpisodeIndex { get; set; }

    /// <summary>Gets or sets der Titel.</summary>
    public string Title { get; set; } = string.Empty;
}

/// <summary>
/// Reine Rechenlogik fuer die Uebersetzung von Zielpositionen in die nativen
/// Jellyfin-Felder. Frei von Jellyfin-Abhaengigkeiten, damit sie isoliert testbar ist.
/// </summary>
public static class PlacementCalculator
{
    /// <summary>
    /// Uebersetzt eine gewuenschte Zielposition in die nativen Jellyfin-Airs-Felder.
    /// </summary>
    /// <param name="target">Die gewuenschte Position.</param>
    /// <param name="regularEpisodes">Alle regulaer vorhandenen Episoden (Season &gt;= 1).</param>
    /// <returns>Die aufgeloeste Position.</returns>
    public static ResolvedPlacement Resolve(PlacementTarget? target, IReadOnlySet<EpisodeSlot> regularEpisodes)
    {
        ArgumentNullException.ThrowIfNull(regularEpisodes);

        if (target is null || target.Season is not int season || season <= 0)
        {
            return new ResolvedPlacement();
        }

        switch (target.Type)
        {
            case SpecialTargetType.BeforeEpisode:
            {
                var episode = target.Episode.GetValueOrDefault(1);
                return Before(season, episode <= 0 ? 1 : episode);
            }

            case SpecialTargetType.AfterSeason:
                return AfterSeason(season);

            case SpecialTargetType.AfterEpisode:
            {
                var after = target.Episode.GetValueOrDefault(0);
                if (after <= 0)
                {
                    return AfterSeason(season);
                }

                var next = after + 1;
                return regularEpisodes.Contains(new EpisodeSlot(season, next))
                    ? Before(season, next)
                    : AfterSeason(season);
            }

            default:
                return new ResolvedPlacement();
        }
    }

    /// <summary>
    /// Erzeugt die Position "vor S{season}E{episode}".
    /// </summary>
    /// <param name="season">Staffel.</param>
    /// <param name="episode">Episode.</param>
    /// <returns>Die Position.</returns>
    public static ResolvedPlacement Before(int season, int episode) => new()
    {
        AirsBeforeSeasonNumber = season,
        AirsBeforeEpisodeNumber = episode,
        AirsAfterSeasonNumber = null
    };

    /// <summary>
    /// Erzeugt die Position "nach Staffel {season}".
    /// </summary>
    /// <param name="season">Staffel.</param>
    /// <returns>Die Position.</returns>
    public static ResolvedPlacement AfterSeason(int season) => new()
    {
        AirsBeforeSeasonNumber = null,
        AirsBeforeEpisodeNumber = null,
        AirsAfterSeasonNumber = season
    };

    /// <summary>
    /// Liefert den Sortierschluessel der Abspielreihenfolge.
    /// </summary>
    /// <param name="placement">Die Position.</param>
    /// <returns>Tupel aus Staffel, Episode und Tiebreaker.</returns>
    public static (int Season, int Episode, int Tie) GetOrderKey(ResolvedPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(placement);

        if (placement.AirsBeforeSeasonNumber is int bs && placement.AirsBeforeEpisodeNumber is int be)
        {
            return (bs, be, 0);
        }

        if (placement.AirsAfterSeasonNumber is int after)
        {
            return (after, int.MaxValue, 0);
        }

        return (int.MaxValue, int.MaxValue, int.MaxValue);
    }

    /// <summary>
    /// Sortiert mehrere Specials deterministisch nach ihrer tatsaechlichen Abspielreihenfolge.
    /// </summary>
    /// <param name="specials">Die zu sortierenden Specials.</param>
    /// <returns>Die sortierte Liste.</returns>
    public static List<SortableSpecial> OrderForPlayback(IEnumerable<SortableSpecial> specials)
    {
        ArgumentNullException.ThrowIfNull(specials);

        return specials
            .OrderBy(s => GetOrderKey(s.Placement).Season)
            .ThenBy(s => GetOrderKey(s.Placement).Episode)
            .ThenBy(s => GetOrderKey(s.Placement).Tie)
            .ThenBy(s => s.PremiereDate ?? DateTime.MaxValue)
            .ThenBy(s => s.ProviderEpisodeIndex ?? int.MaxValue)
            .ThenBy(s => s.Title, StringComparer.OrdinalIgnoreCase)
            .ThenBy(s => s.Id, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Vergibt fortlaufende IndexNumbers fuer die Specials in Abspielreihenfolge.
    /// </summary>
    /// <param name="ordered">Bereits sortierte Specials.</param>
    /// <param name="start">Startwert der Nummerierung.</param>
    /// <returns>Zuordnung Item-ID zu IndexNumber.</returns>
    public static IReadOnlyDictionary<string, int> AssignIndexNumbers(
        IReadOnlyList<SortableSpecial> ordered,
        int start = 1)
    {
        ArgumentNullException.ThrowIfNull(ordered);

        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        var next = start;

        foreach (var special in ordered)
        {
            if (!result.ContainsKey(special.Id))
            {
                result[special.Id] = next++;
            }
        }

        return result;
    }

    /// <summary>
    /// Baut den SortName fuer ein Special.
    /// </summary>
    /// <param name="index">IndexNumber.</param>
    /// <param name="title">Titel.</param>
    /// <returns>Der SortName.</returns>
    public static string BuildSortName(int index, string? title)
    {
        var cleanTitle = string.IsNullOrWhiteSpace(title) ? "Special" : title.Trim();
        return $"{index:D3} - {cleanTitle}";
    }
}
