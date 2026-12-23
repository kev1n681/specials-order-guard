using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Jellyfin.Plugin.SpecialsOrderGuard.Core;

/// <summary>
/// Formatiert die geplante Abspielreihenfolge als lesbare Kette
/// (z. B. <c>S01E01 → S01E02 → [S00E01|TVDB] → S01E03</c>).
/// </summary>
public static class PlaybackOrderFormatter
{
    /// <summary>
    /// Erzeugt die Reihenfolgekette.
    /// </summary>
    /// <param name="regularEpisodes">Alle regulaeren Episoden.</param>
    /// <param name="specials">Geplante Specials (IndexNumber + Position).</param>
    /// <param name="maxTokens">Maximale Anzahl Tokens in der Ausgabe.</param>
    /// <returns>Die formatierte Kette.</returns>
    public static string Format(
        IEnumerable<EpisodeSlot> regularEpisodes,
        IEnumerable<PlannedSpecial> specials,
        int maxTokens = 30)
    {
        ArgumentNullException.ThrowIfNull(regularEpisodes);
        ArgumentNullException.ThrowIfNull(specials);

        var tokens = BuildTokens(regularEpisodes, specials);

        if (tokens.Count == 0)
        {
            return string.Empty;
        }

        if (tokens.Count <= maxTokens)
        {
            return string.Join(" \u2192 ", tokens);
        }

        var half = maxTokens / 2;
        var head = tokens.Take(half).ToList();
        var tailCount = maxTokens - half - 1;
        var tail = tokens.Skip(tokens.Count - tailCount).ToList();

        return string.Join(" \u2192 ", head.Append("\u2026").Concat(tail));
    }

    /// <summary>
    /// Erzeugt die Token-Liste der Abspielreihenfolge.
    /// </summary>
    /// <param name="regularEpisodes">Alle regulaeren Episoden.</param>
    /// <param name="specials">Geplante Specials.</param>
    /// <returns>Liste der Token.</returns>
    public static List<string> BuildTokens(
        IEnumerable<EpisodeSlot> regularEpisodes,
        IEnumerable<PlannedSpecial> specials)
    {
        ArgumentNullException.ThrowIfNull(regularEpisodes);
        ArgumentNullException.ThrowIfNull(specials);

        var episodes = regularEpisodes
            .Distinct()
            .OrderBy(e => e.Season)
            .ThenBy(e => e.Episode)
            .ToList();

        var specialList = specials.ToList();

        var tokens = new List<string>();
        var emitted = new HashSet<string>(StringComparer.Ordinal);

        foreach (var season in episodes.Select(e => e.Season).Distinct().OrderBy(s => s))
        {
            foreach (var episode in episodes.Where(e => e.Season == season).OrderBy(e => e.Episode))
            {
                foreach (var special in specialList
                             .Where(s => s.Placement.AirsBeforeSeasonNumber == episode.Season
                                         && s.Placement.AirsBeforeEpisodeNumber == episode.Episode)
                             .OrderBy(s => s.IndexNumber))
                {
                    if (emitted.Add(special.Id))
                    {
                        tokens.Add(FormatSpecial(special));
                    }
                }

                tokens.Add(string.Format(CultureInfo.InvariantCulture, "S{0:D2}E{1:D2}", episode.Season, episode.Episode));
            }

            foreach (var special in specialList
                         .Where(s => s.Placement.AirsAfterSeasonNumber == season)
                         .OrderBy(s => s.IndexNumber))
            {
                if (emitted.Add(special.Id))
                {
                    tokens.Add(FormatSpecial(special));
                }
            }
        }

        foreach (var special in specialList.Where(s => !emitted.Contains(s.Id)).OrderBy(s => s.IndexNumber))
        {
            tokens.Add(FormatSpecial(special));
        }

        return tokens;
    }

    /// <summary>
    /// Formatiert ein einzelnes Special als Token.
    /// </summary>
    /// <param name="special">Das Special.</param>
    /// <returns>Der Token.</returns>
    public static string FormatSpecial(PlannedSpecial special)
    {
        ArgumentNullException.ThrowIfNull(special);

        var marker = special.Origin switch
        {
            PlacementOrigin.Ai => "KI",
            PlacementOrigin.Tvdb => "TVDB",
            PlacementOrigin.Tmdb => "TMDB",
            PlacementOrigin.AirDate => "DAT",
            PlacementOrigin.Existing => "IST",
            PlacementOrigin.Local => "LOK",
            _ => "?"
        };

        return string.Format(
            CultureInfo.InvariantCulture,
            "[S00E{0:D2}|{1}]",
            special.IndexNumber,
            marker);
    }
}
